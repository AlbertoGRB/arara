using System.IO.Pipes;
using System.Media;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static Arara.Strings;
using Forms = System.Windows.Forms;

namespace Arara.App;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Paths.Dev = Paths.Dev || args.Contains("--dev");
        // Before the single-instance check: the installer must run while the installed copy does.
        if (!Paths.Dev)
        {
            if (args.Contains("--uninstall")) return SetupWindow.Run(SetupWindow.Mode.Uninstall);
            switch (SetupPlan.Decide(false, Environment.ProcessPath ?? "", Install.Exe, Install.InstalledVersion(), Controller.Version))
            {
                case SetupPlan.Step.Install: return SetupWindow.Run(SetupWindow.Mode.Install);
                case SetupPlan.Step.Upgrade: return SetupWindow.Run(SetupWindow.Mode.Upgrade);
                case SetupPlan.Step.Open: Native.LetOthersTakeForeground(); Install.Launch("--opened"); return 0;
            }
        }
        // One Arara per user: a second launch just opens the records of the running one.
        using var single = new Mutex(true, Paths.Dev ? "arara.copiloto.dev" : Install.Mutex, out bool first);
        if (!first) { Native.LetOthersTakeForeground(); DebugServer.Send(args.Contains("--opened") ? "setup opened" : "show records"); return 0; }
        Controller.Arrived = args.FirstOrDefault(a => a is "--installed" or "--updated" or "--opened");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Palette.Register(app.Resources);
        // WPF's own Windows 11 (Fluent) look for the stock controls: menus, combo boxes, text boxes,
        // check boxes and scroll bars, in the theme's shade (Controller.ApplyTheme, spec 020); Arara
        // draws its own surfaces on top.
        app.DispatcherUnhandledException += (_, e) => { Log.Debug($"ui: unhandled {e.Exception.GetType().Name}: {e.Exception.Message}"); e.Handled = true; };
        var controller = new Controller(app) { Background = args.Contains("--background") };
        app.Startup += (_, _) => controller.Launch();
        return app.Run();
    }
}

/// Wires the engines to the windows, as AppModel does on the Mac. Engine events arrive on worker
/// threads; everything here that touches UI runs on the dispatcher.
sealed class Controller
{
    readonly Application application;
    public readonly AppSettings Settings = AppSettings.Load();
    /// The key of the AI service in use (one file per service).
    public readonly AIKey Key;
    public readonly LingClient Ling;
    /// Fork (spec 006): the services by function, each with its reserve.
    public readonly AIServices Services;
    public readonly SessionStore Store = new();
    public readonly NotesEngine Notes;
    public readonly Translator Translator;
    public readonly ListenEngine Listen;
    public readonly SpeakEngine Speak;
    /// Fork (spec 002): the suggested answers.
    public readonly SuggestEngine Suggest;
    /// Fork (spec 012): names the other side's voices from their introductions.
    public readonly SpeakerNamer Namer;
    /// Fork (spec 008): the Obsidian vault the answers also come from.
    public readonly VaultBase Vault;
    public readonly WindowsVoice WindowsVoice = new();
    public readonly Vocabulary Vocabulary;
    public readonly LiveFixes Fixes;
    /// 存到文件夹 (设置 › 隐私与启动): settled meetings written as Markdown into a folder.
    public readonly FolderExporter FolderExport;
    /// Spec 023: where the user answers the questions without base ("Respostas", beside the
    /// meetings' notes); null while no export folder is chosen.
    public string? AnswersFolder => Settings.ExportFolder.Length > 0 ? Path.Combine(Settings.ExportFolder, Study.Folder) : null;
    /// Spec 025: where a training's note goes ("Treino", beside the meetings' notes, which the base
    /// never reads); null while no export folder is chosen.
    public string? TrainingFolder => Settings.ExportFolder.Length > 0 ? Path.Combine(Settings.ExportFolder, "Treino") : null;
    /// 我自己的声音: the recording Ming clones the user's voice from, sealed like the keys.
    public readonly VoiceReference OwnVoice = new(new DpapiProtector());
    /// Dev (`silentlisten`): the language `heard` lines are in.
    public string? SilentLang;
    /// Started with Windows (--background): stay in the tray. Opened by hand, the main window shows.
    public bool Background { get; init; }
    Onboarding? onboarding;
    public static string Version => typeof(Controller).Assembly.GetName().Version?.ToString(3) ?? "0";
    /// How the installer started this copy: --installed, --updated or --opened (it was already installed).
    public static string? Arrived;
    PushToTalk? talk;
    SpeakBar? speakBar;
    /// The press's microphone: through echo cancellation, or the plain one when that won't open.
    EchoMic? echoMic;
    bool echoLogged;
    DeviceRecorder? mic;
    /// Dev builds: a WAV that stands in for the microphone (the VM has none).
    string? fakeMic;
    long pressAt;
    /// Dev builds: the input the talk key reads instead of the microphone (`talkmic CABLE Output`).
    string? talkMic;
    /// Spec 019: my mic passed into the cable while another program reads CABLE Output (CableRoute).
    MicRelay? relay;
    DateTime relayRetry;
    /// The programs reading CABLE Output at the last look (RelayTick), by process id.
    List<int> cableHeardBy = [];
    readonly Forms.NotifyIcon tray = new();
    System.Drawing.Icon? idleIcon, liveIcon;
    /// Something only the user can fix (AICheck.Blocking), said beyond the panel: the tray's orange
    /// dot and tooltip, and once a meeting a notification while the notes panel is put away.
    public string? Problem { get; private set; }
    bool problemNotified;
    Action? balloonClicked;
    Hotkey? hotkey;
    /// Fork (spec 002): F9 asks for a suggestion; null when F9 is the talk key.
    Hotkey? suggestKey;
    DispatcherTimer? suggestTick;
    public bool SuggestKeyReady => suggestKey?.Registered ?? false;
    TrayFlyout? flyout;
    Window? menuHost;
    /// Fork (spec 015): the call window, and the subtitle bar shown along with it when chosen.
    NotesWindow? notesWindow, subtitleBar;
    MainWindow? mainWindow;
    Dispatcher Dispatch => application.Dispatcher;
    // 结束会议 (MeetingEnd.cs): `Ending` while a meeting is about to end by itself, `AutoEnded` after
    // one did (the tray says so, and the next call starts a new meeting).
    MeetingEndWatch? endWatch;
    public MeetingEndWatch.Pending? Ending { get; private set; }
    public bool AutoEnded { get; private set; }
    /// 结束这场会议？ is showing in the notes window or subtitle bar (AppModel.requestStop).
    public bool ConfirmingEnd { get; private set; }
    /// Dev: meeting apps pretending to be in a call, and (silence, countdown, grace) in seconds.
    public Dictionary<string, string>? FakeCalls;
    public (double Silence, double Countdown, double Grace)? EndTimes;
    bool readingCalls;
    /// Fork (spec 013): the meeting app's captions and participants, read every 2 s while listening;
    /// one count of votes per call.
    CaptionVotes captionVotes = new();
    bool readingMeeting;
    (string? App, int People, bool Captions) meetingSeen;
    /// Dev: a meeting window showing these participants and caption lines instead of the real ones.
    public List<string>? FakePeople, FakeCaptions;
    static double Clock() => Environment.TickCount64 / 1000.0;
    /// Fork (spec 014): the interview prepared for while it is on, and what the suggestion knows of
    /// it (read on the suggestion's thread).
    public InterviewPrep? ActivePrep { get; private set; }
    volatile string activeJob = "";
    /// Dev: the last preparation the pipe asked for: what it is doing, why it failed, which it made.
    string? devPrepStep, devPrepProblem, devPrepLast;

    public Controller(Application application)
    {
        this.application = application;
        var ui = Settings.UiLanguage == "system" ? null : Settings.UiLanguage;
        Strings.Load(Bundled.Strings, ui);
        Key = new AIKey(new DpapiProtector(), service: () => Settings.AiProvider);
        Ling = new LingClient(Key, config: Settings.AIConfig) { ProxyHint = () => ProxyProbe.Hint(WinProxy.SystemOn) };
        Ling.Changed += Changed;
        Services = new AIServices(Ling, Settings, id => new LingClient(new AIKey(new DpapiProtector(), service: () => id), config: () => AIConfig.For(Settings, id))
            { ProxyHint = () => ProxyProbe.Hint(WinProxy.SystemOn) });
        Services.Changed += Changed;
        SpeakerLabels.Voices = Settings.SpeakerVoices;
        Notes = new NotesEngine(Ling, Store);
        Translator = new Translator(Ling) { GoogleOff = Settings.GoogleOff, HearRoute = Services.Hear };
        Translator.Changed += Changed;
        Listen = new ListenEngine(Ling, Translator, Store, Notes, Settings);
        Speak = new SpeakEngine(Ling, Translator, Store, Settings, () => Listen.Reply ?? Listen.Spoken,
            () => Listen.Listening && Listen.SessionId is { } id && Store.Get(id) is { } s ? (id, s.StartedAt) : null, WindowsVoice);
        // Fork: my voice answers in the other side's last real line's language (ReplyLanguage).
        Listen.Mine = () => Speak.MyLanguage;
        Speak.Changed += () => Dispatch.BeginInvoke(() => { speakBar ??= new SpeakBar(this); speakBar.Refresh(); });
        // Spec 019: the mic is back in the cable as soon as the sentence is done (or dropped).
        Speak.Changed += () => { if (relay is { } r) r.Open = CableRoute.Open(Speak.State); };
        Speak.Reference = OwnVoice;
        Speak.Cloner = () => Services.Cloner;
        Speak.VoiceReserve = () => Services.VoiceReserve;
        Speak.Eleven = () => Services.For(AIProvider.ElevenLabs.Id);
        Listen.Voiceprint = new WinVoiceprint();
        // No voices on the room side: its numbers would collide with the PC's.
        // The talk key's echo check: the meeting playing through a press is sent back otherwise.
        var loudness = new LoudnessLog();
        Listen.Loudness = loudness;
        Speak.Echo = loudness;
        // 改正听错的词: the word list beside the records, and the fixes both sides' lines take.
        Vocabulary = new Vocabulary(Vocabulary.DefaultPath);
        Fixes = new LiveFixes(Store, Vocabulary, Settings);
        Fixes.Changed += Changed;
        Vocabulary.Changed += Changed;
        Listen.Fixes = Fixes;
        RoomListen = new ListenEngine(Ling, Translator, Store, Notes, Settings, roomSide: true) { Fixes = Fixes };
        RoomListen.Changed += Changed;
        Listen.Changed += Changed;
        // Spec 020: a theme change during a call waits for it to end.
        Listen.Changed += () => { if (themeWaiting && !Listen.Listening) Dispatch.BeginInvoke(ApplyTheme); };
        Notes.Changed += Changed;
        Store.Changed += _ => Changed();
        Store.Words += id => Dispatch.BeginInvoke(() => HeardWords(id));
        // Fork (spec 002): every line recorded or grown goes to the suggestion engine, both sides
        // (the PC's and the room's engines write to the same store). Text goes to the suggestions'
        // service (spec 006), its reserve when it fails. The request gives up half a second before
        // the engine does, so a principal that is too slow counts as failed and the next
        // suggestion goes straight to the reserve. Fork (speed): one not back in SuggestEngine.Hedge
        // seconds is asked of the reserve too, and the first good one wins.
        // Spec 008: the pieces of the vault that talk about the question go with it; the meetings
        // the app exports into the vault are never read back.
        Vault = new VaultBase(() => Settings.VaultOn && VaultBase.Root(Settings.VaultFolder, Settings.ExportFolder) is { } root
            ? new VaultSource(root, [.. Settings.VaultFolders], [.. Settings.VaultSkip], Settings.ExportFolder, AnswersFolder) : null);
        Suggest = new SuggestEngine(
            (prefix, conversation, cancel) => Services.Suggest.Race(async c => (Json: await c.Chat(prefix, conversation, Priority.Translate, json: true, maxTokens: SuggestEngine.Tokens, timeout: SuggestEngine.Timeout - 0.5, cancel: cancel, step: "sugestões"), By: (string?)c.Provider.Id),
                _ => SuggestEngine.Hedge, r => SuggestPrompt.Parse(r.Json, 0) is not null, cancel),
            () => File.Exists(SuggestEngine.ProfileFile) ? File.ReadAllText(SuggestEngine.ProfileFile) : null,
            notes: Vault.Notes);
        _ = Task.Run(() => { try { Vault.Size(); } catch (Exception e) { Log.Debug($"vault: not read {e.GetType().Name}"); } });
        // Spec 009: each answer stays with the meeting it was asked in, so its file in the vault has it.
        Suggest.CallId = () => Listen.Listening ? Listen.SessionId : null;
        // Spec 027: the answer's length and language, and continuous interpretation, as Configurações has them.
        Suggest.Style = () => new AnswerStyle(Settings.AnswerLength, Settings.AnswerLanguage);
        Suggest.Continuous = () => Settings.Continuous;
        Suggest.Recorded += Store.AddSuggestion;
        Suggest.Changed += () => Dispatch.BeginInvoke(() => notesWindow?.Refresh());
        Services.Suggest.Changed += () => Dispatch.BeginInvoke(() => notesWindow?.Refresh());
        // Spec 012: a voice named (or renamed) after the question still says who asked.
        Store.Changed += _ => Dispatch.BeginInvoke(() => notesWindow?.Refresh());
        Store.Words += id => { if (Store.Get(id)?.Lines is { Count: > 0 } lines) Suggest.Heard(lines[^1]); };
        // Spec 012: the suggestion sees who said each line by name, and a line where someone says
        // their name ("I'm Maria") names their voice for the call. Only those lines go out again,
        // to the suggestions' service. Spec 013: a name read from the meeting's window doesn't.
        Suggest.Who = () => Listen.SessionId is { } sid
            ? Store.Read(sid, s => SpeakerNames.Lines(s.Lines, SpeakerNames.Of(s, ai: true), SpeakerLabels.Voices)) ?? new Dictionary<string, string>()
            : new Dictionary<string, string>();
        // Spec 014: the interview prepared for, as it was left.
        UsePrep(PrepStore.Load(Settings.PrepActive), save: false);
        Suggest.Job = () => activeJob;
        // Spec 013: a name heard in an introduction is written as the meeting lists it ("Maria" →
        // "Maria Silva").
        Namer = new SpeakerNamer(
            (rules, line, cancel) => Services.Suggest.Race(c => c.Chat(rules, line, Priority.Notes, json: true, maxTokens: SpeakerNamer.Tokens, timeout: SpeakerNamer.Timeout - 0.5, cancel: cancel, step: "nomes"),
                _ => SpeakerNamer.Timeout / 2, json => json.Contains('{'), cancel),
            (call, voice, name, line) => Store.GuessVoice(call, voice, MeetingPeople.Match(name, Store.Read(call, s => s.Participants?.ToList()) ?? []) ?? name, line, said: name));
        Store.Words += id =>
        {
            if (!Settings.SpeakerVoices) return;
            var heard = Store.Read(id, s => s.Lines.Count == 0 ? null : new
            {
                Line = s.Lines[^1].Copy(),
                Named = s.Lines[^1].Voice is { } v && SpeakerNames.Named(s, v),
                ByUser = s.Lines[^1].Voice is { } u && SpeakerNames.ByUser(s, u),
                People = s.Participants?.ToList() ?? [],
            });
            if (heard is null) return;
            // Spec 013: the meeting's captions name a voice before an introduction does, and over
            // the AI's guess, never over the user's own name.
            if (id == Listen.SessionId && captionVotes.Heard(heard.Line, Clock(), heard.People) is { } fromCaptions && !heard.ByUser && heard.Line.Voice is { } voice)
            {
                Store.GuessVoice(id, voice, fromCaptions, heard.Line.Id, meeting: true);
                Log.Debug($"names: voice {voice} named by the meeting app");
                return;
            }
            Namer.Heard(id, heard.Line, heard.Named);
        };
        // 存到文件夹: written once a record is settled, rewritten when it changes. Its state is the
        // dispatcher's, as the Mac's is the main actor's.
        FolderExport = new FolderExporter(Store, Settings)
        {
            Post = a => Dispatch.BeginInvoke(a),
            LiveId = () => Listen.Listening ? Listen.SessionId : null,
            Settling = Notes.Settling,
            NotifyDenied = NotifyFolderDenied,
        };
        FolderExport.Changed += () => { Changed(); Dispatch.BeginInvoke(() => OpenSettings?.ExportChanged()); };
        Store.Saved += id => Dispatch.BeginInvoke(() => FolderExport.Saved(id));
        Notes.FinalDone += id => Dispatch.BeginInvoke(() => FolderExport.Settled(id));
        // Spec 024: a meeting is counted from when it is heard until its final notes are written.
        UsageMeter.Shared = Meter;
        Notes.FinalDone += id => { if (Meter.Close(id) is { } u) Store.SetUsage(id, u); };
    }

    public readonly UsageMeter Meter = new();

    /// Who hears and who suggests first: a call another service answered was the reserve's.
    Dictionary<string, string> Principals()
    {
        var p = new Dictionary<string, string>();
        if (Services.Hear.Chain() is [var hear, ..]) p["ouvir"] = hear.Provider.Id;
        if (Services.Suggest.Chain() is [var suggest, ..]) p["sugestões"] = suggest.Provider.Id;
        return p;
    }

    public void Launch()
    {
        // Process loopback and capture exclusion both arrived in Windows 10 2004 (build 19041).
        if (Environment.OSVersion.Version.Build < 19041)
        {
            MessageBox.Show(L("Arara需要 Windows 10 2004 或更新的版本。"), L("Arara"));
            application.Shutdown();
            return;
        }
        Log.Debug($"app: launch {(Paths.Dev ? "dev" : "release")} {Environment.OSVersion.Version}");
        ApplyTheme();
        // Spec 020: Windows' light or dark switched (by hand, or on a schedule): "Igual ao Windows" follows.
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) => { if (e.Category == Microsoft.Win32.UserPreferenceCategory.General) Dispatch.BeginInvoke(ApplyTheme); };
        SetUpTray();
        // 保存会议录音: Windows' AAC encoder; a recording the last run didn't close is finished now.
        Store.Audio = new MediaFoundationAudio();
        Store.FinishLeftovers();
        hotkey = new Hotkey(() => Dispatch.BeginInvoke(() => _ = ToggleListening()));
        // Fork (spec 002). F9 can't be both: the talk key wins and the window says why F9 is idle.
        if (Settings.TalkKey != "f9") suggestKey = new Hotkey(() => Dispatch.BeginInvoke(Suggest.SuggestNow), id: 0xC1CB, modifiers: 0, vk: Hotkey.F9, label: "F9");
        suggestTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        suggestTick.Tick += (_, _) =>
        {
            Suggest.Tick();
            // Spec 015: the call line (011) sits in the call window now.
            if (Listen.Listening) notesWindow?.ShowLine(LiveLine());
        };
        suggestTick.Start();
        PushToTalk.Current = TalkKey.Named(Settings.TalkKey);
        talk = new PushToTalk(() => Settings.Speak);
        talk.Pressed += () => Dispatch.BeginInvoke(PressBegan);
        talk.Released += () => Dispatch.BeginInvoke(PressEnded);
        talk.Interrupted += () => Dispatch.BeginInvoke(PressInterrupted);
        Log.Debug($"audio: speakers {Endpoints.Default(Endpoints.Flow.Render)?.Name ?? "none"}, mic {Endpoints.Microphone()?.Name ?? "none"}, cable {(Endpoints.Cable() is null ? "absent" : "present")}");
        DebugServer.Start(this);
        WatchNetwork();
        // 存到文件夹: what is still waiting, now and whenever Arara comes forward (a folder fixed
        // in Windows 安全中心 meanwhile).
        FolderExport.Retry();
        application.Activated += (_, _) => FolderExport.Retry();
        var watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        watch.Tick += (_, _) => { _ = WatchEnd(); _ = ReadMeeting(); RelayTick(); };
        watch.Start();
        if (AutoStart.Enabled) AutoStart.Refresh();
        // The Mac shows its main window when opened by hand; a Windows user who double-clicks the
        // exe expects a window too, not just a tray icon. Not set up yet: the onboarding on top.
        if (!Background || !Settings.Onboarded) ShowMain();
        if (!Settings.Onboarded)
        {
            var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            later.Tick += (_, _) => { later.Stop(); ShowOnboarding(); };
            later.Start();
        }
        else
        {
            if (Ling.HasKey) _ = Ling.Check();
            CheckFunctionServices();
            NotifyCableSpeaker();
            if (Arrived == "--updated") Toast(LF("Arara已更新到 %@", Version), L("会议记录、设置和 Ling key 都在。"));
            else if (Arrived is not null) FromInstaller();
        }
    }

    /// VB-Cable holds the speaker (installed before Arara gave it back, or outside Arara): the user
    /// hears nothing and may blame Arara. Said once (CableDefaults.ShouldNotify); a click gives a
    /// real speaker back.
    public void NotifyCableSpeaker()
    {
        var onCable = Endpoints.SpeakerIsCable();
        if (CableDefaults.ShouldNotify(onCable, Settings.CableSpeakerNotified))
        {
            Toast(L("听不到电脑声音了？"), L("Windows 把输出改成了 CABLE Input，点此恢复"), () =>
            {
                if (!Endpoints.RestoreSpeaker()) Toast(L("自动恢复失败"), L("请去 Windows 声音设置，把输出设备改回你的耳机或扬声器"), () => Open("ms-settings:sound"));
            });
            Log.Debug("cable: speaker notified");
        }
        if (Settings.CableSpeakerNotified == onCable) return;
        Settings.CableSpeakerNotified = onCable;
        Settings.Save();
    }

    /// The installer ran again with this version (or an older one) already here: bring the main window.
    public void FromInstaller()
    {
        ShowMain();
        Toast(L("Arara已经装好了"), L("下载的安装包可以删掉。"), () => ShowMain());
    }

    void Changed() => Dispatch.BeginInvoke(() =>
    {
        WatchProxy();
        SyncSubtitleBar();
        notesWindow?.Refresh();
        subtitleBar?.Refresh();
        mainWindow?.Refresh();
        if (flyout?.IsVisible == true) flyout.Refresh();
        UpdateTray();
    });

    // MARK: Tray (the Mac's menu bar panel)

    void SetUpTray()
    {
        idleIcon = LoadIcon();
        liveIcon = WithDot(idleIcon, System.Drawing.Color.FromArgb(0xE8, 0x55, 0x2B));
        tray.Icon = idleIcon;
        tray.Text = L("Arara");
        tray.Visible = true;
        // Left click: the panel, a shortcut (015, parte C); while listening it covers the call window
        // until it loses focus, and brings it back with "Mostrar a janela da chamada". Right click:
        // the menu, any time.
        tray.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) Dispatch.BeginInvoke(ShowFlyout);
            else if (e.Button == Forms.MouseButtons.Right) Dispatch.BeginInvoke(ShowMenu);
        };
        // Cleared before the run: a click may show the next notification, with its own action.
        tray.BalloonTipClicked += (_, _) => Dispatch.BeginInvoke(() => { var c = balloonClicked; balloonClicked = null; c?.Invoke(); });
        UpdateTray();
    }

    static System.Drawing.Icon LoadIcon()
    {
        try
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/arara.ico"));
            return new System.Drawing.Icon(info!.Stream, 32, 32);
        }
        catch { return System.Drawing.SystemIcons.Application; }
    }

    /// The logo with a dot on its corner: orange while listening or something needs fixing.
    static System.Drawing.Icon WithDot(System.Drawing.Icon icon, System.Drawing.Color colour)
    {
        using var bmp = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawIcon(icon, new System.Drawing.Rectangle(0, 0, 32, 32));
            using var ring = new System.Drawing.SolidBrush(System.Drawing.Color.White);
            using var dot = new System.Drawing.SolidBrush(colour);
            g.FillEllipse(ring, 16, 16, 16, 16);
            g.FillEllipse(dot, 19, 19, 10, 10);
        }
        return System.Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    void UpdateTray()
    {
        CheckProblem();
        // Orange says 正在听 or something to fix (the Mac's problem badge); the tooltip names the
        // problem first.
        tray.Icon = Listen.Listening || Problem is not null ? liveIcon : idleIcon;
        var text = Problem is { } p ? L("Arara") + " · " + p
            : Listen.Listening ? L("Arara") + " · " + L("正在听") : L("Arara");
        // NotifyIcon.Text throws past 127 characters (a long model id in the title).
        tray.Text = text.Length > 127 ? text[..126] + "…" : text;
    }

    /// On every change: the tray's problem, and its one notification a meeting. Only while
    /// listening, and only when the call window isn't up (its banner says so; the subtitle bar has
    /// none). Never a dialog: it would take the focus from the meeting app.
    void CheckProblem()
    {
        var p = Ling.HasKey && Ling.Health.Blocking ? AIProblem()?.Title : null;
        if (p != Problem)
        {
            Problem = p;
            Log.Debug($"tray: problem {(p is null ? "-" : Ling.Health.Failure?.Why.ToString())}");
        }
        if (p is null || problemNotified || !Listen.Listening || NotesVisible) return;
        problemNotified = true;
        Toast(p, LF("%@。点按去设置", AIProblem()?.Detail ?? ""), ShowAISettings);
        Log.Debug($"tray: notified problem {Ling.Health.Failure?.Why}");
    }

    public void ShowFlyout()
    {
        flyout ??= new TrayFlyout(this);
        flyout.Toggle();
    }

    /// The right-click menu needs a window of ours in front, or it won't close on an outside click.
    public void ShowMenu()
    {
        menuHost ??= new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, ShowInTaskbar = false, Width = 1, Height = 1, Left = -10000, Top = -10000, Topmost = true };
        menuHost.Show();
        menuHost.Activate();
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint, FontFamily = Palette.Font, MinWidth = 260 };
        MenuItem Item(string label, Action act, string? keys = null, System.Windows.Media.Brush? ink = null)
        {
            var item = new MenuItem { Header = label, InputGestureText = keys ?? "" };
            if (ink is not null) item.Foreground = ink;
            item.Click += (_, _) => act();
            return item;
        }
        // The Mac's status menu: what the AI service needs from the user, where it stands, then what
        // to do, then the windows, then 退出.
        if (AIProblem() is { } ai)
        {
            var (problem, detail) = ai;
            var first = new MenuItem { Header = Ui.Stack(1, Ui.Text(problem, 13, Palette.AccentText, Palette.Strong, wrap: false), Ui.Text(detail + " · " + L("打开设置"), 12, Palette.Secondary, wrap: false)) };
            first.Click += (_, _) => ShowAISettings();
            menu.Items.Add(first);
            menu.Items.Add(new Separator());
        }
        if (Listen.Listening && Listen.SessionId is { } sid && Store.Get(sid) is { } live)
        {
            var head = new MenuItem { Header = Ui.Row(8, Ui.Dot(Palette.Live, 6), Ui.Text($"{L("正在听")} · {Languages.Clock((DateTimeOffset.Now - live.StartedAt).TotalSeconds)}", 13, Palette.Secondary, wrap: false)), IsEnabled = false };
            menu.Items.Add(head);
            menu.Items.Add(Item(L("结束"), RequestStop, Hotkey.Label.Replace('+', ' '), Palette.AccentText));
            menu.Items.Add(NotesVisible ? Item("Esconder a janela da chamada", ToggleNotes) : Item("Mostrar a janela da chamada", ShowNotes));
        }
        else menu.Items.Add(Item(L("开始听"), () => _ = ToggleListening(), Hotkey.Label.Replace('+', ' ')));
        // 麦克风: one checkable item for what 听哪里's three were.
        var micItem = Item(L("麦克风"), () => SetMic(!MicOn));
        micItem.IsCheckable = true; micItem.IsChecked = MicOn;
        menu.Items.Add(micItem);
        // A setting, shown as one (the bar only shows while listening): checked when it is on.
        var barItem = Item("Barra de legendas ao ouvir", () => SetView(Settings.View == "subtitles" ? "notes" : "subtitles"));
        barItem.IsCheckable = true; barItem.IsChecked = Settings.View == "subtitles";
        menu.Items.Add(barItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(L("会议记录"), () => ShowRecords()));
        menu.Items.Add(Item(L("设置"), ShowSettings));
        menu.Items.Add(Item(MainWindow.ManualLabel, OpenManual));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(L("退出Arara"), () => _ = QuitAsking()));
        menu.Closed += (_, _) => menuHost.Hide();
        menu.IsOpen = true;
    }

    /// 存到文件夹 couldn't write after a meeting (not inside a folder controlled folder access
    /// protects: Windows says that itself). Once until a write works again.
    void NotifyFolderDenied()
    {
        if (FolderExport.Folder is not { } folder) return;
        Toast(L("纪要没存到文件夹"), LF("Arara没有权限写入 %@。点按去设置", FolderExportUi.ShortPath(folder)), ShowFolderSettings);
    }

    /// 设置 › 隐私与启动, where 会后存一份 says what is wrong.
    public void ShowFolderSettings()
    {
        ShowSettings();
        SettingsPage("privacy");
    }

    /// A Windows notification from the tray icon; a click on it runs `clicked`.
    public void Toast(string title, string body, Action? clicked = null)
    {
        balloonClicked = clicked;
        tray.ShowBalloonTip(6000, title, body, Forms.ToolTipIcon.None);
        Log.Debug("toast: shown");
    }

    // MARK: Listening

    public async Task ToggleListening()
    {
        if (Listen.Listening) RequestStop();
        else await StartChecked(NewSource);
    }

    /// What 听哪里 says to listen to: the PC's audio, or the room through a microphone.
    public IAudioSource NewSource() => Settings.ListensToRoom ? RoomSource() : new SystemAudioTap();

    /// The room mic, muted while you hold the talk key. Dev: a WAV stands in (the VM has no mic).
    GatedSource RoomSource()
    {
        if (fakeRoom is { } wav) return new GatedSource(new FileAudioSource(wav)) { Name = "fake" };
        return new GatedSource(new MicSource(Endpoints.RoomMic)) { Muted = Speak.State == SpeakEngine.Phase.Recording };
    }

    /// The room mic listening hears right now, if any (muted while you speak).
    readonly List<GatedSource> roomSources = [];

    /// Dev builds: a WAV the room mic hears instead of a microphone.
    string? fakeRoom;
    public void SetFakeRoom(string? path) { fakeRoom = path; Log.Debug($"room: fake mic {(path is null ? "off" : "on")}"); }
    /// Dev builds: what the echo measurement says, instead of measuring (the VM has no speakers).
    bool? fakeEcho;
    public void SetFakeEcho(bool? on) { fakeEcho = on; if (Listen.Echo is { } e) e.Gate.Forced = on; Log.Debug($"room: echo sim {on?.ToString() ?? "real"}"); }

    /// 打开麦克风 / 关闭麦克风 (AppModel.setMic on the Mac): the PC's audio is always heard; the mic
    /// adds the people in the room to the same meeting. Not kept for the next launch: listening
    /// never starts with the microphone open. Turning it on while nothing is heard starts listening.
    public bool MicOn => Settings.HearsBoth;

    public void SetMic(bool on)
    {
        var value = on ? ListenSource.Both : ListenSource.System;
        if (value == Settings.Listens)
        {
            if (on && !Listen.Listening) _ = StartChecked(NewSource);
            return;
        }
        Settings.ListenSourceValue = value;
        Log.Debug($"mic {(on ? "on" : "off")}");
        if (Listen.Listening)
        {
            if (on) StartRoomSide(); else _ = StopRoomSide();
        }
        else if (on) _ = StartChecked(NewSource);
        Changed();
    }

    // MARK: 电脑和会议室

    /// The room side of 电脑和会议室: its own engine on the room mic, adding to the same meeting.
    public readonly ListenEngine RoomListen;
    /// 电脑和会议室 but Windows won't give Arara the microphone: the PC's side keeps recording.
    public bool HybridMicDenied { get; private set; }


    void StartRoomSide()
    {
        if (RoomListen.Listening || !Listen.Listening || Listen.SessionId is not { } id || Store.Get(id) is not { } session) return;
        var echo = new EchoFilter(new EchoGate());
        Listen.Echo = echo;
        RoomListen.Echo = echo;
        var mic = RoomSource();
        mic.Silenced = () => echo.Gate.Closed;
        mic.Heard = echo.Gate.RoomLevel;
        echo.Gate.Forced = fakeEcho;
        roomSources.Add(mic);
        mic.Ended += reason =>
        {
            if (reason is null) return;
            Log.Debug($"hybrid: room mic ended {reason}");
            Dispatch.BeginInvoke(() =>
            {
                if (reason == "denied")
                {
                    HybridMicDenied = true;
                    Toast(L("听会议室要先允许麦克风"), L("电脑声音照常在记"), () => Open("ms-settings:privacy-microphone"));
                }
                else if (reason == "none") Toast(L("没有可用的麦克风"), L("电脑声音照常在记"));
                else Toast(L("会议室的麦克风断开了"), L("电脑声音照常在记"));
                // The mic is really off now: say so in the tray and the menu, not only stop hearing it.
                if (reason == "denied") { _ = StopRoomSide(); Changed(); } else SetMic(false);
            });
        };
        HybridMicDenied = false;
        RoomListen.Join(mic, id, session.StartedAt, Listen.Mix);
        Log.Debug("hybrid: room side started");
    }

    async Task StopRoomSide()
    {
        Listen.Echo = null;
        if (!RoomListen.Listening) return;
        await RoomListen.Stop();
        Log.Debug("hybrid: room side stopped");
    }

    /// A source about to be listened to: a room mic is remembered (the talk key mutes it), and one
    /// that can't go on says why.
    IAudioSource Watch(IAudioSource source)
    {
        if (source is GatedSource room) roomSources.Add(room);
        source.Ended += reason =>
        {
            if (reason is null) return;
            Log.Debug($"listen: source ended {reason}");
            Dispatch.BeginInvoke(() =>
            {
                if (source is GatedSource && reason == "denied")
                    Toast(L("听会议室要先允许麦克风"), L("Windows 不让Arara用麦克风：设置 › 隐私和安全性 › 麦克风"), () => Open("ms-settings:privacy-microphone"));
                else if (source is GatedSource && reason == "none")
                    Toast(L("没有可用的麦克风"), L("插上麦克风后再开始听。"));
                else if (source is GatedSource)
                    Toast(L("会议室的麦克风断开了"), L("已停止记录；插好麦克风后再开始听。"));
                else
                    Toast(L("听不到电脑的声音了"), L("已停止记录；稍后再开始听，或重启电脑后再试。"));
                _ = StopListening();
            });
        };
        return source;
    }

    /// The user's 开始听: blocked only by a failure the last result knows of. A hear model that
    /// can't hear asks to switch to the recommended one; an unreachable service is looked at once
    /// more, but only waited for briefly (a check that can't connect takes 10–20 s): still unknown
    /// then, the dialog says what the last check found and its 重新检查并开始 waits in place, with
    /// 正在检查… on the button. Unknown or busy starts as usual. A dialog comes after a yield, so
    /// the debug pipe that asked for the start replies first; a start that needs none has happened by then.
    public async Task StartChecked(Func<IAudioSource> source)
    {
        if (Listen.Listening || starting) return;
        if (!Ling.HasKey) { StartListening(source()); return; }
        // Fork (spec 006): a principal that is out doesn't stop the start while a reserve can
        // hear: the reserve takes the audio, and the settings say which one is in use.
        if (Ling.Health.Failure is not null && HearReserve is { } reserve)
        {
            Log.Debug($"listen: start, {Ling.Provider.Id} {Ling.Health.Failure?.Why}, the reserve {reserve.Provider.Id} hears");
            StartListening(source());
            return;
        }
        starting = true;
        try
        {
            var shown = Ling.Health;
            Task? recheck = null;
            if (shown.Failure?.Why == AICheck.Reason.Unreachable)
            {
                recheck = Ling.Check();
                if (await Task.WhenAny(recheck, Task.Delay(QuickLook)) == recheck) shown = Ling.Health;
                else Log.Debug($"listen: start, the service still unreachable after {QuickLook.TotalSeconds:0} s, asking");
            }
            var f = shown.Failure;
            if (f?.Why == AICheck.Reason.Deaf)
            {
                var service = Ling.ServiceName;
                var recommended = Ling.Recommended(AICheck.StepId.Hear);
                await Task.Yield();
                var choice = Dialogs.Choose(VisibleWindow(), LF("%@ 现在听不了声音", service), LF("%@ 只收文字。换成推荐的模型就能开始听。", Ling.HearName),
                    recommended is null ? null : L("换成推荐的并开始"), L("打开设置"));
                if (choice == 1 && recommended is not null)
                {
                    UseRecommended(AICheck.StepId.Hear);
                    StartListening(source());
                }
                else if (choice == 2) ShowAISettings();
                return;
            }
            if (f?.Why == AICheck.Reason.Unreachable)
            {
                string Body(AICheck h) => (h.Message(Ling.ServiceLabel, Ling.ServiceHost, Ling.Config.TextModel, Ling.HearName) ?? "")
                    + (h.ProxyLine(Ling.ServiceLabel, Ling.ServiceHost) is { } proxy ? "\n" + proxy : "");
                await Task.Yield();
                // 重新检查并开始: the check already under way (or one that finished reachable while the
                // dialog was up), else a new one; reachable closes the dialog.
                async Task<string?> Retry()
                {
                    var under = recheck;
                    recheck = null;
                    if (under is null || under.IsCompleted && Ling.Health.Failure?.Why == AICheck.Reason.Unreachable) await Ling.Check();
                    else await under;
                    var h = Ling.Health;
                    return h.Failure?.Why == AICheck.Reason.Unreachable ? Body(h) : null;
                }
                var choice = Dialogs.Choose(VisibleWindow(), LF("连不上 %@", Ling.ServiceName), Body(shown), L("重新检查并开始"), L("打开设置"), Retry);
                if (choice == 2) ShowAISettings();
                else if (choice == 1)
                {
                    // Reached now; the check may still have found something else (a deaf model): ask again.
                    starting = false;
                    await StartChecked(source);
                }
                return;
            }
            StartListening(source());
        }
        finally { starting = false; }
    }

    bool starting;

    /// The hearing reserve, when it has a key that works and can hear (spec 006).
    LingClient? HearReserve => Services.Hear.Chain().Skip(1).FirstOrDefault(c => c.CanHear && c.Health.Failure is null);

    /// How long 开始听 waits for a fresh look at an unreachable service before asking.
    static readonly TimeSpan QuickLook = TimeSpan.FromSeconds(2);

    /// A window of ours to put a dialog over; null (the screen's centre) from the tray.
    Window? VisibleWindow() => new Window?[] { mainWindow, onboarding }.FirstOrDefault(w => w?.IsVisible == true && w.WindowState != WindowState.Minimized);

    /// The user's 结束 (buttons, menu, hotkey): a meeting with lines ends only after asking, in the
    /// notes window or subtitle bar, which never take focus, so no modal dialog fights them for it.
    /// An empty one just stops.
    public void RequestStop()
    {
        if (!Listen.Listening) return;
        if (Listen.SessionId is not { } id || Store.Get(id) is not { Lines.Count: > 0 }) { _ = StopListening(); return; }
        ConfirmingEnd = true;
        ShowNotes();
        Changed();
    }

    public void CancelStop()
    {
        ConfirmingEnd = false;
        Changed();
    }

    public void StartListening(IAudioSource source)
    {
        if (Listen.Listening) return;
        if (!Ling.HasKey) { ShowOnboarding(0); return; }
        Watch(source);
        AutoEnded = false;
        Ending = null;
        problemNotified = false;
        endWatch = new MeetingEndWatch(EndConfig(), DateTimeOffset.Now);
        // One reset per call, here: the room side joins this same meeting and writes to the same store.
        Suggest.Reset();
        captionVotes = new();
        meetingSeen = default;
        Listen.Start(source, room: source is GatedSource);
        if (ActivePrep is { } prep && Listen.SessionId is { } sid) Store.SetPrep(sid, prep);
        if (Listen.SessionId is { } metered && Meter.Open(metered, Principals()) is { } before) Store.SetUsage(before.Id, before.Usage);
        if (Settings.HearsBoth && source is SystemAudioTap) StartRoomSide();
        ShowNotes();
    }

    /// The meeting being ended: Quit waits for it, or a meeting ended a moment before quitting
    /// (its last sentences still out at the AI service) was never closed and came back empty.
    Task stopping = Task.CompletedTask;

    public Task StopListening(DateTimeOffset? endedAt = null, bool auto = false)
    {
        var t = Stopping(endedAt, auto);
        if (!t.IsCompleted) stopping = t; // a second, empty stop mustn't hide the one still running
        return t;
    }

    async Task Stopping(DateTimeOffset? endedAt, bool auto)
    {
        var id = Listen.SessionId;
        endWatch = null;
        Ending = null;
        ConfirmingEnd = false;
        AutoEnded = auto;
        HybridMicDenied = false;
        await StopRoomSide();
        roomSources.Clear();
        await Listen.Stop(endedAt);
        // Kept now too: the final notes may never finish (no key, the app quit).
        if (id is not null && Meter.Snapshot(id) is { } spent) Store.SetUsage(id, spent);
        if (id is not null) FolderExport.Ended(id);
        Changed();
        if (id is not null) _ = TellWhenNotesReady(id);
    }

    // MARK: 结束会议

    MeetingEndWatch.Config EndConfig()
    {
        var c = new MeetingEndWatch.Config(Settings.EndWithApp, MeetingEndWatch.ParseSilence(Settings.SilenceEnd), Settings.SilenceMinutes * 60);
        return EndTimes is { } t ? c with { SilenceAfter = t.Silence, Countdown = t.Countdown, AppGrace = t.Grace } : c;
    }

    /// Words recognised in the live meeting (theirs or mine): the silence countdown stops now.
    void HeardWords(string id)
    {
        if (endWatch is null || !Listen.Listening || id != Listen.SessionId) return;
        endWatch.Heard(DateTimeOffset.Now);
        SetEnding(endWatch.Waiting);
    }

    /// Every 2 s: which calls are on (the call window's line, fork 011); while listening,
    /// whether the meeting is over; after one ended by itself, whether a meeting app started the next
    /// call; otherwise whether one started a call, to say so once. The registry is read off the UI thread.
    async Task WatchEnd()
    {
        if (readingCalls) return;
        readingCalls = true;
        var found = FakeCalls ?? await Task.Run(MicReaders.Calls);
        readingCalls = false;
        var before = CallsNow;
        CallsNow = found;
        speakersOnCable = Listen.Listening && Endpoints.SpeakerIsCable();
        var calls = Settings.EndWithApp ? found : new();
        var now = DateTimeOffset.Now;
        if (Listen.Listening && endWatch is { } w)
        {
            w.Settings = EndConfig();
            var said = Listen.SessionId is { } id && Store.Get(id) is { Lines.Count: > 0 };
            var reason = w.Tick(now, calls, said);
            SetEnding(w.Waiting);
            if (reason is not null) await AutoEnd(reason, w);
        }
        else if (!Listen.Listening && AutoEnded && Settings.EndWithApp && MicUse.Starts(calls))
        {
            Log.Debug("meeting end: a meeting app started a call, starting a new meeting");
            StartListening(NewSource());
        }
        else if (!Listen.Listening && Settings.CallNotice && MicUse.Started(before, found) is { } name)
        {
            Log.Debug($"call notice: {name}");
            Toast($"{name} está numa chamada", $"Clique para começar a ouvir ({Hotkey.Label})", () => { if (!Listen.Listening) _ = ToggleListening(); });
        }
    }

    /// Fork (spec 013): every 2 s while listening with voices on, the meeting window's participants
    /// (kept with the call) and captions (matched against the lines heard). UI Automation is read off
    /// the UI thread, one reading at a time: a meeting app that hangs only stops the next ones.
    async Task ReadMeeting()
    {
        if (readingMeeting || !Listen.Listening || !Settings.SpeakerVoices || Listen.SessionId is not { } id) return;
        readingMeeting = true;
        try
        {
            var r = FakePeople is not null || FakeCaptions is not null
                ? new MeetingWindows.Reading("dev", FakePeople ?? [], FakeCaptions ?? [])
                : await Task.Run(MeetingWindows.Read);
            if (id != Listen.SessionId) return;
            var people = MeetingPeople.List(r.People);
            if (people.Count > 0) Store.SetParticipants(id, people);
            var known = Store.Read(id, s => s.Participants?.ToList()) ?? [];
            var pairs = MeetingPeople.Pairs(r.Captions, known);
            captionVotes.Saw(pairs, Clock());
            var seen = (r.App, people.Count, pairs.Count > 0);
            if (seen != meetingSeen)
            {
                meetingSeen = seen;
                Log.Debug($"meeting window: {r.App ?? "none"}, {people.Count} participants, captions {(pairs.Count > 0 ? "on" : "off")}");
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Log.Debug($"meeting window: not read ({e.GetType().Name})"); }
        finally { readingMeeting = false; }
    }

    /// Fork (011): the meeting apps and browsers reading a mic at the last reading (every 2 s).
    public IReadOnlyDictionary<string, string> CallsNow { get; private set; } = new Dictionary<string, string>();
    bool speakersOnCable;

    /// Fork (spec 012): who said a line of the meeting being listened to, by name or number; null
    /// when nobody knows (or it is mine).
    public string? WhoSaid(string? line) => line is not null && Listen.SessionId is { } sid
        ? Store.Read(sid, s => SpeakerNames.Lines(s.Lines, SpeakerNames.Of(s), SpeakerLabels.Voices).GetValueOrDefault(line))
        : null;

    /// Fork (spec 012): the user names a voice of `session`, or corrects the name the AI heard; it
    /// is for the whole call and its file in the vault.
    public void RenameVoice(Window owner, string session, int voice)
    {
        var (now, number, people) = Store.Read(session, s => (SpeakerNames.Of(s).GetValueOrDefault(voice) ?? "", SpeakerLabels.VoiceNumbers(s.Lines).GetValueOrDefault(voice), s.Participants?.ToList() ?? []));
        // Spec 013: the meeting's own list first, to pick from; typing is for a name not on it.
        if (people is { Count: > 0 })
        {
            var options = people.Select(p => (p, p == now ? "o nome de agora" : (string?)null)).Append(("Outro nome…", "digitar")).ToList();
            if (Dialogs.Pick(owner, "Quem está falando?", options, "Escolher", Math.Max(0, people.IndexOf(now ?? ""))) is not { } picked) return;
            if (picked < people.Count)
            {
                Store.NameVoice(session, voice, people[picked]);
                Log.Debug($"names: voice {voice} picked by the user");
                return;
            }
        }
        var hint = number > 0
            ? $"Vale para a chamada inteira e para a nota no cofre. Vazio volta a “{Strings.LF("说话人 %lld", number)}”."
            : "Vale para a chamada inteira e para a nota no cofre. Vazio tira o nome.";
        if (Dialogs.Prompt(owner, "Nome de quem fala", now ?? "", hint, "Salvar") is not { } answer) return;
        Store.NameVoice(session, voice, SpeakerNames.Typed(answer));
        Log.Debug($"names: voice {voice} named by the user");
    }

    /// Fork (spec 014): prepares an interview (PrepMaker) and keeps it: its file in the app's folder,
    /// its note in the vault's Arara/Preparação when meetings are saved there, else beside its file.
    /// The company is looked up through OpenAI when it has a key; the rest goes the suggestions' way.
    public async Task<InterviewPrep> Prepare(string company, string job, Action<string>? step = null)
    {
        var openai = Services.For("openai");
        Func<string, string, CancellationToken, Task<CompanyFindings>>? research = openai.Usable
            ? async (instructions, input, cancel) => CompanyResearch.Read(await openai.Research(instructions, input, PrepMaker.ResearchTimeout, cancel))
            : null;
        var maker = new PrepMaker(research,
            (system, user, cancel) => Services.Suggest.Run(c => c.Chat(system, user, Priority.Notes, json: true, maxTokens: PrepMaker.Tokens, timeout: PrepMaker.WriteTimeout, cancel: cancel), cancel),
            () => File.Exists(SuggestEngine.ProfileFile) ? File.ReadAllText(SuggestEngine.ProfileFile) : null,
            Vault.Find);
        var p = await Task.Run(() => maker.Make(company, job, DateTimeOffset.Now, step));
        PrepStore.Save(p);
        try
        {
            p.Note = PrepStore.WriteNote(p, FolderExport.On && FolderExport.Folder is { } f ? Path.Combine(f, "Preparação") : PrepStore.Folder);
            PrepStore.Save(p);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Debug($"prep: note not written {e.GetType().Name}"); }
        return p;
    }

    /// Fork (spec 014): the interview the suggestion knows about from now on; null: none.
    public void UsePrep(InterviewPrep? p, bool save = true)
    {
        ActivePrep = p;
        activeJob = p is null ? "" : PrepWork.ForSuggestion(p);
        if (save)
        {
            Settings.PrepActive = p?.Id ?? "";
            Settings.Save();
            Log.Debug(p is null ? "prep: none in use" : "prep: one in use");
        }
        // Spec 015: switched on during the call, the meeting had it too.
        if (p is not null && Listen.Listening && Listen.SessionId is { } sid) Store.SetPrep(sid, p);
        notesWindow?.Refresh();
        mainWindow?.Refresh();
    }

    /// Fork (spec 015): Preparar entrevista is a page of the main window.
    public void ShowPrep() => ShowMain("preparar");

    /// Dev: a preparation as the window makes it, followed through `state`.
    public void DevPrepare(string company, string job)
    {
        devPrepProblem = null; devPrepLast = null; devPrepStep = "começando";
        _ = Run();
        async Task Run()
        {
            try { var p = await Prepare(company, job, s => devPrepStep = s); devPrepStep = "pronta"; devPrepLast = p.Id; UsePrep(p); }
            catch (PrepException e) { devPrepProblem = e.Message; devPrepStep = null; }
            catch (Exception e) { devPrepProblem = e.GetType().Name; devPrepStep = null; }
        }
    }

    /// Fork (011): the call window's line while listening.
    public LiveStatus.Line LiveLine()
    {
        var now = DateTimeOffset.Now;
        var words = endWatch is { } w ? (now - w.LastSpeech).TotalSeconds : double.MaxValue;
        var elapsed = Listen.SessionId is { } id && Store.Get(id) is { } s ? (now - s.StartedAt).TotalSeconds : 0;
        var ending = Ending is { } p ? $"{EndingTitle(p)} · termina em {EndingLeft(p)} s" : null;
        return LiveStatus.Of(MicUse.Said(CallsNow), Math.Min(Listen.SilentFor, words), elapsed, speakersOnCable, ending, relay?.Error);
    }

    void SetEnding(MeetingEndWatch.Pending? p)
    {
        if (p == Ending) return;
        if (p is not null) Log.Debug($"meeting end: pending {p.Reason}, ends in {(int)(p.Deadline - DateTimeOffset.Now).TotalSeconds} s");
        else if (Ending is not null) Log.Debug("meeting end: pending cleared");
        Ending = p;
        Changed();
    }

    /// Ends where the meeting really ended: a little after the last words, or at the hang-up if that
    /// was later.
    async Task AutoEnd(MeetingEndWatch.Reason reason, MeetingEndWatch w)
    {
        if (reason.Kind == "nobody")
        {
            // Nothing to keep or summarise: back to 开始听, not 会议已自动结束.
            Log.Debug($"meeting end: nobody spoke for {(int)w.Settings.SilenceAfter} s, stopped");
            await StopListening();
            return;
        }
        var now = DateTimeOffset.Now;
        var at = w.LastSpeech.AddSeconds(5);
        if (reason.Kind is "app" or "browser" && now.AddSeconds(-w.Settings.AppGrace) > at) at = now.AddSeconds(-w.Settings.AppGrace);
        if (at > now) at = now;
        Log.Debug($"meeting end: ended by itself ({reason}), end time {(int)(now - at).TotalSeconds} s ago");
        await StopListening(at, auto: true);
    }

    /// 继续记录 on the ending prompt.
    public void KeepRecording()
    {
        endWatch?.KeepGoing(DateTimeOffset.Now);
        SetEnding(null);
        Log.Debug("meeting end: kept going");
    }

    public string EndingTitle(MeetingEndWatch.Pending p) => p.Reason.Kind switch
    {
        "app" => LF("%@ 已挂断", p.Reason.Name),
        "browser" => $"O {p.Reason.Name} largou o microfone", // fork (010), Portuguese only
        _ => LF("已经 %lld 分钟没人说话", Math.Max(1, (int)Math.Round(EndConfig().SilenceAfter / 60))),
    };

    public static int EndingLeft(MeetingEndWatch.Pending p) => Math.Max(0, (int)Math.Round((p.Deadline - DateTimeOffset.Now).TotalSeconds));

    /// The final notes take a few seconds after 结束; say so once they're written.
    async Task TellWhenNotesReady(string id)
    {
        for (int i = 0; i < 120; i++)
        {
            await Task.Delay(1000);
            var s = Store.Get(id);
            if (s is null || Listen.SessionId == id && Listen.Listening) return;
            if (s.Notes is { Final: true, IsEmpty: false })
            {
                Dispatch.Invoke(() => Toast(L("纪要整理好了"), LF("%@ · 点这里打开", SessionStore.DisplayTitle(s)), () => ShowRecords(id)));
                return;
            }
        }
    }

    /// The panel was closed while listening: the first time, say that listening goes on.
    public void CollapsedWhileListening()
    {
        if (!Listen.Listening || Settings.ToldStillListening) return;
        Settings.ToldStillListening = true; Settings.Save();
        // Fork: the window it reopens is the call window, not the notes.
        Toast(L("Arara还在听"), "Clique no ícone do Arara na bandeja para abrir a janela da chamada de novo.", ShowNotes);
    }

    /// The onboarding sample: heard straight from the file (Arara's own sound is left out of
    /// the system capture) while it plays aloud for the user.
    public async Task PlaySample()
    {
        if (Bundled.Sample() is not { } wav || Listen.Listening) return;
        var source = new FileAudioSource(wav);
        var done = new TaskCompletionSource();
        source.Ended += _ => done.TrySetResult();
        StartListening(source);
        try { new SoundPlayer(wav).Play(); } catch (Exception e) { Log.Debug($"sample: play failed {e.GetType().Name}"); }
        await done.Task;
        await Task.Delay(3000); // the last segment's reply
        await StopListening();
    }

    // MARK: Speaking (同声传译)

    public bool NotesVisible => notesWindow?.IsVisible == true;
    /// Fork (spec 015): the subtitle bar along the bottom, shown with the call window when chosen.
    public bool SubtitleBarVisible => subtitleBar?.IsVisible == true;
    /// Where the call window is on screen: the talk bar keeps out of it.
    public Rect? NotesBounds => NotesVisible
        ? new Rect(notesWindow!.Left, notesWindow.Top, notesWindow.ActualWidth, notesWindow.ActualHeight) : null;

    public void SetFakeMic(string? path) { fakeMic = path; fakePcm = null; Log.Debug($"speak: fake mic {(path is null ? "off" : "on")}"); }
    short[]? fakePcm;
    /// The dev pipe's "fakemic" WAV: what the talk key and the training send instead of the microphone.
    public string? FakeMic => fakeMic;
    public void SetTalkMic(string? name) { talkMic = name; Log.Debug($"speak: talk mic {name ?? "default"}"); }

    /// Dev: what the meeting hears. Records "CABLE Output" for `seconds` into `path` ("8 C:\x.wav").
    public async Task RecordCable(string arg)
    {
        var parts = arg.Split(' ', 2);
        if (parts.Length < 2 || !double.TryParse(parts[0], out var seconds) || Endpoints.CableOutput() is not { } d) { Log.Debug("record: no cable output"); return; }
        var r = new DeviceRecorder(d.Id);
        r.Start();
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        var pcm = r.Stop();
        File.WriteAllBytes(parts[1], Wav.Bytes(pcm));
        double sum = 0; foreach (var x in pcm) sum += (double)x * x;
        Log.Debug($"record: {pcm.Length / 16000.0:F1} s from {d.Name}, rms {Math.Sqrt(sum / Math.Max(1, pcm.Length)) / 32768:F4}");
    }

    void PressBegan()
    {
        if (!Settings.Speak || Speak.State is SpeakEngine.Phase.Recording or SpeakEngine.Phase.Translating) return;
        if (!Ling.HasKey) { Speak.Report(Ling.Config.IsLing ? L("需要 Ling key 才能说") : LF("需要 %@ 的 key 才能说", Ling.Config.Name)); return; }
        if (VoiceOut() is null) { Speak.Report(L("还没装虚拟麦克风，去设置里装一下")); return; }
        // Spec 019: from here what I say is the sentence, not my voice in the cable. Every way out
        // below reports, and the report opens the mic again (Speak.Changed).
        if (relay is { } passing) passing.Open = false;
        // With a fake mic the WAV is what is sent; a dev talk mic still opens, to run the real capture.
        if (fakeMic is null || talkMic is not null)
        {
            if (TalkMic() is not { } m) { if (fakeMic is null) { Speak.Report(L("没找到麦克风")); return; } }
            else if (OpenTalkMic(m) is { } err)
            {
                if (fakeMic is null) { Speak.Report(err == "denied" ? L("Windows 不让Arara用麦克风：设置 › 隐私和安全性 › 麦克风") : L("麦克风打不开")); return; }
            }
        }
        GroundTruth.Write("fala_inicio");
        // Spec 021: from the mic open, so its opening isn't counted as time it sent nothing.
        pressAt = Environment.TickCount64;
        Speak.BeginRecording();
        // What you say isn't someone in the room.
        foreach (var r in roomSources) r.Muted = true;
    }

    /// The press's microphone: through Windows' echo cancellation when it opens, so what I say while
    /// the other side talks on the speakers is sent (EchoMic); the plain mic when it doesn't. Null,
    /// or why the mic can't be had ("denied").
    string? OpenTalkMic(Endpoints.Device m)
    {
        var aec = new EchoMic(m.Id, EchoReference());
        aec.Start();
        if (aec.Error is null)
        {
            echoMic = aec;
            echoLogged = aec.EchoCancelled;
            Log.Debug($"speak: mic {(aec.EchoCancelled ? "with echo cancellation" : "plain, no echo cancellation")} ({aec.Detail})");
            return null;
        }
        if (aec.Error == "denied") return "denied";
        mic = new DeviceRecorder(m.Id);
        mic.Start();
        Log.Debug($"speak: mic plain, the communications stream failed {aec.Error}");
        if (mic.Error is { } err) { mic = null; return err; }
        return null;
    }

    /// The talk key's microphone. Dev: `talkmic <name>` picks any input (the VM's only one is CABLE Output).
    /// The user's own pick (Configurações › Falar) comes next, by Id; then Windows' default mic.
    /// Spec 019: never an end of the cable, whatever was chosen (CableRoute.Mic).
    Endpoints.Device? TalkMic()
    {
        var inputs = Endpoints.All(Endpoints.Flow.Capture);
        if (talkMic is { } name) return inputs.FirstOrDefault(d => d.Description == name || d.Name.StartsWith(name));
        var id = CableRoute.Mic(Settings.MicDevice, Endpoints.Default(Endpoints.Flow.Capture)?.Id, [.. inputs.Select(d => (d.Id, Endpoints.IsCable(d)))]);
        return inputs.FirstOrDefault(d => d.Id == id);
    }

    /// Spec 019: the speakers the echo is taken from (CableRoute.EchoReference): where a program
    /// that reads CABLE Output plays (the meeting app), else Windows' device for calls, then media.
    string? EchoReference()
    {
        var call = cableHeardBy.Count == 0 ? null
            : Endpoints.All(Endpoints.Flow.Render).Where(d => !Endpoints.IsCable(d)).FirstOrDefault(d => Endpoints.Programs(d.Id).Any(cableHeardBy.Contains))?.Id;
        var cable = Endpoints.CableIds();
        return CableRoute.EchoReference(call, Endpoints.Default(Endpoints.Flow.Render, role: 2)?.Id, Endpoints.Default(Endpoints.Flow.Render)?.Id, cable.Contains);
    }

    /// Spec 019, every 2 s: the mic goes into the cable while another program reads CABLE Output,
    /// and stops when none does. A mic that changed (unplugged, another chosen) opens again; one
    /// that failed is tried again after 10 s.
    void RelayTick()
    {
        var output = Endpoints.CableOutput();
        cableHeardBy = output is null ? [] : Endpoints.Programs(output.Id);
        var cable = VoiceOut();
        var mic = TalkMic();
        if (!CableRoute.Relay(cableHeardBy.Count > 0, cable is not null && Endpoints.IsCable(cable), mic is not null)) { StopRelay(); return; }
        // Spec 021: a quiet mic stays open (its packets may come back); the call's line says it.
        if (relay is { } r && (r.Error is null || r.Quiet) && r.MicId == mic!.Id && r.CableId == cable!.Id) return;
        if (relay is { Error: not null } && DateTime.UtcNow < relayRetry) return;
        StopRelay();
        relay = new MicRelay(mic!.Id, cable!.Id, EchoReference()) { Open = CableRoute.Open(Speak.State) };
        relay.Start();
        if (relay.Error is not null) relayRetry = DateTime.UtcNow.AddSeconds(10);
        Log.Debug(relay.Error is null ? $"relay: on, {(relay.EchoCancelled ? "with echo cancellation" : "no echo cancellation")} ({relay.Detail})" : $"relay: failed ({relay.Error})");
        Changed();
    }

    public void DebugPress(bool down) { if (down) PressBegan(); else PressEnded(); }

    public JsonObject RelayState()
    {
        RelayTick();
        var reference = EchoReference();
        return new JsonObject
        {
            ["on"] = relay is { Error: null }, ["open"] = relay?.Open, ["error"] = relay?.Error, ["echoCancelled"] = relay?.EchoCancelled,
            ["mic"] = TalkMic()?.Name, ["out"] = VoiceOut()?.Name, ["heardBy"] = string.Join(", ", ProgramNames(cableHeardBy)),
            ["reference"] = reference is null ? null : Endpoints.All(Endpoints.Flow.Render).FirstOrDefault(d => d.Id == reference)?.Name,
            ["formFactor"] = reference is null ? null : Endpoints.FormFactor(reference),
        };
    }

    void StopRelay()
    {
        if (relay is null) return;
        relay.Stop();
        relay = null;
        Log.Debug("relay: off");
        Changed();
    }

    /// Fork: where the translated voice is played — the device the user chose (Configurações › Falar),
    /// or VB-Cable when none is chosen or the chosen one is gone. Null only when there is no output at all.
    public Endpoints.Device? VoiceOut() =>
        Settings.VoiceOutput is { Length: > 0 } id && Endpoints.All(Endpoints.Flow.Render).FirstOrDefault(d => d.Id == id) is { } d ? d : Endpoints.Cable();

    /// Fork: where a 试听/preview is heard. The sample plays where the translated voice will go — the
    /// output the user chose (Configurações › Falar) — but never the VB-Cable, which feeds the meeting
    /// and not the user's own ears. Falls back to a real speaker so the sample is audible even while the
    /// cable is Windows' default device: that silent default was the "找不到扬声器" the preview used to hit.
    public Endpoints.Device? PreviewOut()
    {
        if (Settings.VoiceOutput is { Length: > 0 } id
            && Endpoints.All(Endpoints.Flow.Render).FirstOrDefault(d => d.Id == id) is { } picked
            && !Endpoints.IsCable(picked)) return picked;
        if (Endpoints.Default(Endpoints.Flow.Render) is { } def && !Endpoints.IsCable(def)) return def;
        return Endpoints.All(Endpoints.Flow.Render).FirstOrDefault(d => !Endpoints.IsCable(d)) ?? Endpoints.Default(Endpoints.Flow.Render);
    }

    /// How loud the press's microphone is now, 0–1, for the talk bar's bars; 0 with none open.
    public float TalkLevel => echoMic?.Level ?? mic?.Level ?? FakeLevel();

    /// Dev: with the pipe's fake mic and no microphone open, the bars follow the WAV as if it were
    /// being said since the key went down.
    float FakeLevel()
    {
        if (fakeMic is null || Speak.State != SpeakEngine.Phase.Recording) return 0;
        try { fakePcm ??= Wav.Read(fakeMic); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return 0; }
        return VoiceMeter.At(fakePcm, Segmenter.Rate, (Environment.TickCount64 - pressAt) / 1000.0);
    }

    /// Ends the press's recording: what it heard, and whether through echo cancellation.
    (short[] pcm, bool echoCancelled) StopTalkMic()
    {
        // As logged when the press began (a stream still opening then counts as plain), and still so.
        var cancelled = echoLogged && echoMic?.EchoCancelled == true;
        echoLogged = false;
        var pcm = echoMic?.Stop() ?? mic?.Stop() ?? [];
        echoMic = null;
        mic = null;
        return (pcm, cancelled);
    }

    /// Another key went down while a modifier talk key was held (Ctrl C): a shortcut, not talking.
    void PressInterrupted()
    {
        foreach (var r in roomSources) r.Muted = false;
        if (Speak.State != SpeakEngine.Phase.Recording) return;
        StopTalkMic();
        Speak.Cancel();
        Log.Debug("talk: interrupted by another key");
    }

    /// 更改 the talk key: the next key pressed anywhere comes to `chosen` (on the UI thread).
    public void ChooseTalkKey(Action<int> chosen)
    {
        if (talk is null) return;
        talk.Capture = vk => Dispatch.BeginInvoke(() => chosen(vk));
    }

    public void StopChoosingTalkKey() { if (talk is not null) talk.Capture = null; }

    public void SetTalkKey(TalkKey.Key key)
    {
        PushToTalk.Current = key;
        Settings.TalkKey = key.Name; Settings.Save();
        Log.Debug($"talk: key {key.Name}");
        Changed();
    }

    void PressEnded()
    {
        foreach (var r in roomSources) r.Muted = false;
        if (Speak.State != SpeakEngine.Phase.Recording) return;
        var (recorded, echoCancelled) = StopTalkMic();
        var pcm = fakeMic is { } f ? Wav.Read(f) : recorded;
        // Spec 021: held, and almost nothing came (a headset that dropped): said, not a silent tap.
        var held = (Environment.TickCount64 - pressAt) / 1000.0;
        if (fakeMic is null && MicCheck.Dead(held, recorded.Length, Segmenter.Rate))
        {
            Log.Debug($"talk: held {held:F1} s, the mic gave {recorded.Length / (double)Segmenter.Rate:F1} s");
            Speak.Report(MicCheck.Said(TalkMic()?.Name));
            return;
        }
        // A tap, not a sentence.
        if (pcm.Length < Segmenter.Rate * 3 / 10) { Speak.Cancel(); return; }
        // Held but nothing said (a muted mic): Ming would make something up from the hiss.
        if (pcm.Max(x => Math.Abs((int)x)) < 300) { Speak.Report(L("没听到你说话，没有发出去")); return; }
        _ = Speak.Speak(Wav.Bytes(pcm), new DeviceSpeaker(VoiceOut), echoCancelled);
    }

    public enum PreviewResult { Played, Stopped, NoSpeaker, NoVoice, FellBack, Reserve, Failed }
    DeviceSpeaker? previewing;
    public bool Previewing => previewing is not null;
    public void StopPreview() => previewing?.Stop();

    /// 试听: a voice speaks its sample line on the speakers (not into the meeting). It used to fail
    /// without a word (#22); now the result says why, for the line under the voice.
    public async Task<PreviewResult> Preview(string language)
    {
        previewing?.Stop();
        // "Testar voz" tries the chosen voice first, whatever failed a minute ago.
        Speak.Fresh();
        var speaker = new DeviceSpeaker(PreviewOut);
        PreviewResult result;
        if (!speaker.Ready) result = PreviewResult.NoSpeaker;
        else
        {
            previewing = speaker;
            Changed();
            try
            {
                var chosen = Speak.ChosenVoice(language);
                var voiced = await Speak.Voice(VoiceCatalog.Sample(language), language, speaker);
                result = speaker.Stopped ? PreviewResult.Stopped
                    : !voiced ? (WindowsVoice.Has(language) ? PreviewResult.Failed : PreviewResult.NoVoice)
                    : speaker.Failed ? PreviewResult.NoSpeaker
                    : Speak.LastVoice == "reserve" ? PreviewResult.Reserve
                    : chosen != VoiceCatalog.SystemId && Speak.LastVoice == "system" ? PreviewResult.FellBack
                    : PreviewResult.Played;
            }
            catch (Exception e) { Log.Debug($"preview: failed {e.GetType().Name}"); result = PreviewResult.Failed; }
            finally { if (previewing == speaker) previewing = null; }
        }
        Log.Debug($"preview: {language} {result}");
        Changed();
        return result;
    }

    /// Spec 025: a training's question read aloud on the speakers, in the voice chosen for its
    /// language (never into the meeting); StopPreview stops it. False when nothing played.
    public async Task<bool> SayAloud(string text, string language)
    {
        previewing?.Stop();
        var speaker = new DeviceSpeaker(PreviewOut);
        if (!speaker.Ready) return false;
        previewing = speaker;
        Changed();
        try { return await Speak.Voice(text, language, speaker) && !speaker.Failed && !speaker.Stopped; }
        catch (Exception e) { Log.Debug($"training: question not read {e.GetType().Name}"); return false; }
        finally { if (previewing == speaker) previewing = null; Changed(); }
    }

    // MARK: 我自己的声音

    /// The microphone a recording for the user's own voice comes from: the talk key's.
    public Endpoints.Device? OwnVoiceMic() => TalkMic();

    /// What a recording says, as the hear model (Ming on Ling) hears it; null when it heard nothing.
    public async Task<string?> Transcribe(byte[] wav) =>
        (await Translator.Hear(wav, Speak.Target, Speak.MyLanguage, Priority.Speak))?.Original;

    /// Plays a recording (16 kHz mono WAV) on the speakers; 停止 is StopPreview.
    public async Task PlayRecording(byte[] wav)
    {
        previewing?.Stop();
        var speaker = new DeviceSpeaker(PreviewOut);
        Log.Debug($"preview: recording on {PreviewOut()?.Name ?? "no speaker"}");
        if (!speaker.Ready) return;
        previewing = speaker;
        try
        {
            speaker.Begin(Segmenter.Rate);
            speaker.Write(wav.Length > 44 ? wav[44..] : wav);
            await speaker.End();
        }
        finally { if (previewing == speaker) previewing = null; }
    }

    /// The review's 用你的声音说…: the language's sample line in a voice cloned from a recording not
    /// yet kept, on the speakers. True once something played.
    public async Task<bool> PreviewOwnVoice(byte[] wav, string text, string language)
    {
        previewing?.Stop();
        var speaker = new DeviceSpeaker(PreviewOut);
        Log.Debug($"preview: cloned voice on {PreviewOut()?.Name ?? "no speaker"}");
        var cloner = Services.Cloner;
        if (!speaker.Ready || !cloner.Clones) return false;
        previewing = speaker;
        Changed();
        int chunks = 0;
        try
        {
            var reference = ("data:audio/wav;base64," + Convert.ToBase64String(wav), text);
            await foreach (var pcm in cloner.Speech(VoiceCatalog.Sample(language), null, VoiceCatalog.MingLanguage(language), reference))
            {
                if (speaker.Stopped) break;
                if (chunks++ == 0) speaker.Begin(24000);
                speaker.Write(pcm);
            }
            if (chunks > 0) await speaker.End();
        }
        catch (LingException e) { Log.Debug($"preview: cloned voice failed {e.Message}"); }
        finally { if (previewing == speaker) previewing = null; Changed(); }
        Log.Debug($"preview: cloned voice {language} {(chunks > 0 ? "played" : "silent")}");
        return chunks > 0;
    }

    /// Keeps a recording as the user's own voice and uses it for `language` (VoiceCloneSheet.save).
    public void SaveOwnVoice(byte[] wav, string text, string language)
    {
        OwnVoice.Save(wav, text);
        // Spec 007: while the user's own voice is the reserve, a new recording stays the reserve.
        if (Settings.VoiceBackup != VoiceCatalog.CloneId) Settings.SpeakVoices[VoiceCatalog.Key(language)] = VoiceCatalog.CloneId;
        Settings.Save();
        Log.Debug($"voice clone saved {(wav.Length - 44) / 32000.0:F0} s");
        Changed();
    }

    /// 删除: the recording goes, and every language that used it gets its default back.
    public void RemoveOwnVoice()
    {
        OwnVoice.Remove();
        foreach (var k in Settings.SpeakVoices.Where(p => p.Value == VoiceCatalog.CloneId).Select(p => p.Key).ToList()) Settings.SpeakVoices.Remove(k);
        Settings.Save();
        Log.Debug("voice clone removed");
        Changed();
    }

    // MARK: Windows

    /// The tray icon while listening: the notes window comes and goes.
    public void HideNotes()
    {
        if (NotesVisible) ToggleNotes();
    }

    public void ToggleNotes()
    {
        if (NotesVisible) notesWindow!.Hide(); else ShowNotes();
        Changed();
    }

    /// The first time a window's × is clicked: closing it doesn't quit, Arara stays in the tray.
    public void WindowClosed()
    {
        if (Settings.TrayHintShown) return;
        Settings.TrayHintShown = true; Settings.Save();
        Toast(L("Arara还在任务栏右下角"), LF("关掉窗口不会退出，按 %@ 随时开始听。", Hotkey.Label.Replace('+', ' ')));
    }

    public void ShowNotes()
    {
        notesWindow ??= new NotesWindow(this);
        notesWindow.Show();
        notesWindow.Refresh();
        SyncSubtitleBar();
    }

    /// Fork (spec 015): the subtitle bar is an extra, not a mode: along the bottom while listening
    /// when "Barra de legendas" is on, whatever the call window does.
    void SyncSubtitleBar()
    {
        if (Settings.View == "subtitles" && Listen.Listening)
        {
            subtitleBar ??= new NotesWindow(this, bar: true);
            if (subtitleBar.IsVisible) return;
            subtitleBar.Show();
            subtitleBar.Refresh();
        }
        else if (subtitleBar?.IsVisible == true) subtitleBar.Hide();
    }

    // MARK: Setup (the main window's 还差几步 and the title bar's pill)

    /// The setup steps, as the onboarding numbers them: what is done, by what really happened
    /// rather than by "the onboarding was finished".
    public (bool Key, bool Audio, bool Sample) SetupDone => (Ling.HasKey && !KeyStepFailed, Settings.HeardSystemAudio || Settings.Onboarded, Settings.SampleSeen || Settings.Onboarded);

    /// The AI service's last result is a failure only the user can fix (not "still checking", not
    /// busy, not a server error, not a balance running low): 还差几步 shows it as not done yet.
    public bool KeyStepFailed => Ling.Health is { NeedsUser: true, Failure: not null };

    /// Steps left before listening works; 0 once set up. 同声传译 is optional and never counted.
    public int SetupLeft
    {
        get
        {
            var (k, a, sm) = SetupDone;
            if (Settings.Onboarded && k) return 0;
            // Set up once, and the service broke later: that one step is left.
            if (Settings.Onboarded && Ling.HasKey) return 1;
            return (k ? 0 : 1) + (a ? 0 : 1) + (sm ? 0 : 1);
        }
    }

    /// The onboarding, at `step` or at the first step not done; one window at a time.
    public void ShowOnboarding(int? step = null)
    {
        var (k, a, _) = SetupDone;
        var at = step ?? (!k ? 0 : !a ? 1 : 2);
        if (onboarding is null)
        {
            onboarding = new Onboarding(this, installed: Arrived == "--installed");
            onboarding.Closed += (_, _) => { onboarding = null; Changed(); };
            if (mainWindow?.IsVisible == true) { onboarding.Owner = mainWindow; onboarding.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        }
        onboarding.At(at);
        onboarding.Show();
        onboarding.Activate();
    }

    public void SetupChanged() => Changed();

    /// Fork (005, Conexões): what the page shows, read now from the keys, the devices, the vault
    /// and the export folder.
    public Connections.Facts ConnectionFacts()
    {
        static Connections.Service Of(LingClient c)
        {
            var h = c.Health;
            var key = !c.HasKey ? Connections.Key.None
                : h.IsRunning ? Connections.Key.Checking
                : h.At is null ? Connections.Key.Unchecked
                : h.Failure is not null ? (h.NeedsUser ? Connections.Key.Failed : Connections.Key.Busy)
                : h.IsBusy ? Connections.Key.Busy
                : Connections.Key.Ok;
            return new(c.ServiceName, key, h.Failure is { } f ? Connections.Problem(f.Why) : null);
        }
        var s = Settings;
        var hear = Services.Hear.Chain();
        var suggest = Services.Suggest.Chain();
        var main = Services.For(s.AiProvider);
        var (voice, voiceClient) = s.VoiceMain switch
        {
            VoiceCatalog.CloneId => ("sua voz", Services.Cloner),
            VoiceCatalog.SystemId => ("voz do Windows", (LingClient?)null),
            var v when v.StartsWith(VoiceCatalog.ElevenPrefix) => (ElevenVoiceName(v), Services.For(AIProvider.ElevenLabs.Id)),
            var v when v.StartsWith(VoiceCatalog.MingPrefix) => ($"Ling · {v[VoiceCatalog.MingPrefix.Length..]}", Services.For("ling")),
            var v when v.StartsWith(VoiceCatalog.CloudPrefix) => ($"{main.ServiceName} · {v[VoiceCatalog.CloudPrefix.Length..]}", main),
            _ => (main.Config.Voices.FirstOrDefault()?.Id is { } first ? $"{main.ServiceName} · {first}" : main.ServiceName, main),
        };
        var speakers = Endpoints.Default(Endpoints.Flow.Render);
        var output = VoiceOut();
        var talkDevice = TalkMic();
        var root = s.VaultOn ? VaultBase.Root(s.VaultFolder, s.ExportFolder) : null;
        var trouble = FolderExport.Trouble?.Kind;
        return new Connections.Facts
        {
            Hear = Of(hear[0]), HearReserve = hear.Count > 1 ? Of(hear[1]) : null,
            Suggest = Of(suggest[0]), SuggestReserve = suggest.Count > 1 ? Of(suggest[1]) : null,
            Voice = voice, VoiceService = voiceClient is null ? null : Of(voiceClient),
            VoiceIsOwn = s.VoiceMain == VoiceCatalog.CloneId, OwnVoiceRecorded = OwnVoice.Exists,
            OwnVoiceLanguages = [.. s.SpeakVoices.Where(p => p.Value == VoiceCatalog.CloneId).Select(p => p.Key).Order()],
            Speak = s.Speak,
            Speakers = speakers?.Name, SpeakersAreCable = speakers is { } sp && Endpoints.IsCable(sp),
            Mic = talkDevice?.Name,
            // Spec 019: how the cable is wired, from the audio sessions of its two ends.
            CableHeardBy = ProgramNames(cableHeardBy),
            CablePlayedBy = ProgramNames([.. Endpoints.All(Endpoints.Flow.Render).Where(Endpoints.IsCable).SelectMany(d => Endpoints.Programs(d.Id)).Distinct()]),
            MicBluetooth = talkDevice is { } td && Endpoints.IsBluetooth(td.Id),
            RelayEchoCancelled = relay is { Error: null } on ? on.EchoCancelled : null,
            CallOnSpeakers = EchoReference() is { } reference && CableRoute.Loud(Endpoints.FormFactor(reference)),
            RelayProblem = relay?.Error,
            VoiceOut = output?.Name, VoiceOutIsCable = output is { } o && Endpoints.IsCable(o), CableInstalled = Endpoints.Cable() is not null,
            VaultOn = s.VaultOn, Vault = root is null ? null : FolderExportFormat.LastName(root), VaultNotes = root is null ? 0 : Vault.Size().Notes,
            Profile = File.Exists(SuggestEngine.ProfileFile),
            ExportOn = FolderExport.On, ExportFolder = FolderExport.Folder is { } folder ? FolderExportFormat.ShortPath(folder) : null,
            ExportProblem = trouble switch
            {
                FolderExporter.Kind.Denied => "sem permissão para gravar na pasta",
                FolderExporter.Kind.Missing => "a pasta não existe mais",
                FolderExporter.Kind.Failed => "não deu para gravar agora",
                _ => null,
            },
            InCall = MicUse.Said(FakeCalls ?? MicReaders.Calls()),
        };
    }

    /// Spec 019: programs by the names the windows say (MicUse.NameOf), each once.
    static List<string> ProgramNames(IEnumerable<int> pids) =>
        [.. pids.Select(pid =>
        {
            try { using var p = System.Diagnostics.Process.GetProcessById(pid); return MicUse.NameOf(p.ProcessName + ".exe"); }
            catch { return null; }
        }).OfType<string>().Distinct().Order(StringComparer.Ordinal)];

    /// "ElevenLabs · Alberto": the account's name for the voice, once the check read the list; the
    /// first one when none was chosen.
    public string ElevenVoiceName(string choice)
    {
        var id = choice[VoiceCatalog.ElevenPrefix.Length..];
        var voices = Services.For(AIProvider.ElevenLabs.Id).AccountVoices;
        var name = id.Length == 0 ? voices.FirstOrDefault()?.Name : voices.FirstOrDefault(x => x.Id == id)?.Name ?? id;
        return name is null ? "ElevenLabs" : $"ElevenLabs · {name}";
    }

    /// Spec 018, debug pipe in a demo folder only: every service in use gets a demo key (when it has
    /// none), checks that pass and requests that fail at once without leaving the PC.
    public void DemoOn()
    {
        const string demo = "sk-demo-0000000000000000";
        foreach (var id in new[] { Settings.AiProvider }.Concat(FunctionServiceIds()).Distinct())
        {
            var c = Services.For(id);
            if (!c.HasKey)
            {
                if (id == Settings.AiProvider) Key.Save(demo); else Key.Save(demo, id);
                c.KeyChanged();
            }
            c.SimulatePass = true;
            c.SimulateFailure = LingException.Kind.Timeout;
            _ = c.Check();
        }
        Changed();
    }

    /// Conexões › Conferir de novo: every key in use is checked again.
    public void CheckConnections()
    {
        if (Ling.HasKey) _ = Ling.Check();
        foreach (var id in FunctionServiceIds())
            if (Services.For(id) is { HasKey: true } c && !c.Health.IsRunning) _ = c.Check();
        Changed();
    }

    public void ShowRecords() => ShowRecords(null);

    /// Debug pipe: a record opened at a tab, and the player in it.
    public void OpenRecord(string id, string tab) { ShowRecords(id); mainWindow?.Select(id, tab); }
    public void Play(string arg) => mainWindow?.DebugPlay(arg);

    public void ShowRecords(string? id) => ShowMain("reunioes", id);

    /// Fork (spec 015): the main window at a page of its menu ("inicio", "reunioes"), with a meeting chosen.
    public void ShowMain(string page = "inicio", string? id = null)
    {
        if (mainWindow is null) { mainWindow = new MainWindow(this, page, id); mainWindow.Closed += (_, _) => { mainWindow = null; WindowClosed(); }; }
        if (mainWindow.WindowState == WindowState.Minimized) mainWindow.WindowState = WindowState.Normal;
        mainWindow.Show();
        mainWindow.Activate();
        mainWindow.ShowPage(page, id);
    }

    /// Debug pipe: the meetings' filter, as clicked.
    public void MainFilter(string value) => mainWindow?.SetFilter(value);
    /// Debug pipe: a tab of the chosen preparation, or the form ("nova").
    public void MainPrepTab(string tab) => mainWindow?.PrepTab(tab);

    /// Fork (spec 015): the settings are a page of the main window.
    public void ShowSettings() => ShowMain("configuracoes");

    public void SettingsPage(string id) => mainWindow?.SettingsAt(id);
    /// The settings page once it was opened, for the debug pipe's preview and talkkey.
    public SettingsView? OpenSettings => mainWindow?.OpenSettings;
    /// The window the settings' dialogs belong to.
    public Window? MainOwner => mainWindow;
    /// Debug: 改这句… on a record's line; 词表 › 粘贴导入 with `text` pasted in.
    public void DebugEditLine(string id, string line) { ShowRecords(id); mainWindow?.DebugEdit(id, line); }
    public void DebugPaste(string text) { ShowSettings(); SettingsPage("words"); OpenSettings?.DebugImport(text); }

    // MARK: AI 服务

    /// 设置 › AI 服务: another service, with its own key file and models; checked again.
    public void SetAIProvider(string provider)
    {
        if (AIProvider.Named(provider).Id != provider || provider == Settings.AiProvider) return;
        // Spec 006: from any menu, the reserve that becomes the one in use hands its place to the old one.
        if (Settings.HearBackup == provider) Settings.HearBackup = Settings.AiProvider;
        Settings.AiProvider = provider;
        Settings.Save();
        AIChanged();
    }

    /// A model chosen over the recommended one ("text", "hear" or "voice"; "" goes back to it).
    public void SetAIModel(string kind, string model)
    {
        var p = Settings.AiProvider;
        if (kind == "text" && p == "ling") Settings.Model = model.Length > 0 ? model : LingClient.DefaultModel;
        // A custom service's notes model: "" is the translation model's.
        else if (kind == "notes")
        {
            if (model.Length > 0) Settings.AiModels["custom.notes"] = model; else Settings.AiModels.Remove("custom.notes");
        }
        else
        {
            var table = kind switch { "text" => Settings.AiModels, "hear" => Settings.AiHearModels, "voice" => Settings.AiVoiceModels, _ => null };
            if (table is null) return;
            if (model.Length > 0) table[p] = model; else table.Remove(p);
        }
        Settings.Save();
        AIChanged();
    }

    /// 设置 › AI 服务, opened at its page (the fix for every AI problem the app names).
    public void ShowAISettings()
    {
        ShowSettings();
        SettingsPage("ai");
    }

    /// One click on 换成推荐的: the service's first recommended text or hear model, then a fresh check.
    public void UseRecommended(AICheck.StepId step)
    {
        if (Ling.Recommended(step) is not { } id) return;
        Log.Debug($"ai: {step} model -> the recommended {id}");
        SetAIModel(step == AICheck.StepId.Hear ? "hear" : "text", id);
    }

    /// A key pasted for one service that belongs to another (改用 OpenRouter): switch, keep it there, check.
    public void SwitchService(string provider, string key)
    {
        if (AIProvider.Named(provider).Id != provider) return;
        Settings.AiProvider = provider;
        Settings.Save();
        Key.Save(key);
        AIChanged();
    }

    /// "改用 Ling" where another service is out of reach: only when a Ling key is already saved,
    /// so the one click works without a trip to the settings.
    public bool CanSwitchToLing => Settings.AiProvider != "ling" && Key.Read("ling") is not null;

    public void SwitchToLing()
    {
        if (!CanSwitchToLing) return;
        Log.Debug("ai: switched to Ling from the status line");
        SetAIProvider("ling");
    }

    /// What the tray says first when the AI service needs the user (title, detail); null otherwise.
    /// On Windows the service hears too, so a dead service means no subtitles either.
    public (string Title, string Detail)? AIProblem()
    {
        var h = Ling.Health;
        if (!Ling.HasKey || !h.NeedsUser) return null;
        var name = Ling.ServiceLabel;
        if (h.Failure is not { } f) return h.BalanceLine(name) is { } low ? (low, L("用完后就听不了对方")) : null;
        // Fork (spec 006): the reserve hears meanwhile.
        var stopped = HearReserve is { } reserve ? $"A reserva ({reserve.Config.Name}) está ouvindo no lugar" : L("听对方暂时用不了");
        return f.Why switch
        {
            AICheck.Reason.Unreachable => (LF("连不上 %@", name), stopped),
            AICheck.Reason.InvalidKey or AICheck.Reason.MgmtKey => (LF("%@ 的 key 用不了", name), stopped),
            AICheck.Reason.NoCredit => (LF("%@ 账户余额不足。", name), stopped),
            AICheck.Reason.NoModel => (LF("%@ 上找不到 %@ 这个模型。", name, Ling.Config.TextModel), L("纪要和整句翻译先停下")),
            AICheck.Reason.Deaf => (LF("%@ 听不了声音。", Ling.HearName), stopped),
            _ => (L("AI 服务的设置要改一下"), L("纪要和整句翻译先停下")),
        };
    }

    /// Network changes (Wi-Fi back, a proxy app's TUN, a cable): 3 s for it to settle, then the AI
    /// service is looked at again if it was unreachable. No timer: nothing is checked while it stays the same.
    void WatchNetwork()
    {
        var settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        settle.Tick += (_, _) => { settle.Stop(); Ling.NetworkChanged(); };
        void Changed() => Dispatch.BeginInvoke(() => { settle.Stop(); settle.Start(); });
        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (_, _) => Changed();
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += (_, e) => { if (e.IsAvailable) Changed(); };
    }

    /// Turning the system proxy on or off (or pointing it elsewhere) changes no address, so the
    /// watch above misses it. While the service is unreachable (and through the check that follows)
    /// the proxy settings are read every 3 s (three registry values; HttpClient follows them by
    /// itself) and a change is checked like a network change. Not polled otherwise. ProxyWatch decides.
    void WatchProxy()
    {
        var h = Ling.Health;
        if (!proxyWatch.Update(Ling.HasKey && h.Failure?.Why == AICheck.Reason.Unreachable, Ling.HasKey && h.IsRunning, WinProxy.Snapshot))
        {
            proxyPoll?.Stop();
            return;
        }
        if (proxyPoll is null)
        {
            proxyPoll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            proxyPoll.Tick += (_, _) =>
            {
                if (!proxyWatch.Changed(WinProxy.Snapshot(), Ling.Health.IsRunning)) return;
                Log.Debug("proxy: system proxy settings changed");
                Ling.NetworkChanged();
            };
        }
        if (!proxyPoll.IsEnabled) proxyPoll.Start();
    }

    DispatcherTimer? proxyPoll;
    readonly ProxyWatch proxyWatch = new();

    /// The service, its address, models or key changed: forget the old check and check again.
    public void AIChanged()
    {
        Translator.GoogleOff = Settings.GoogleOff;
        Ling.KeyChanged();
        if (Ling.HasKey) _ = Ling.Check();
        // A key typed while a service was the one in use is in its file: the clients kept for the
        // functions read it again (they cached "no key").
        Services.KeysChanged();
        Services.Hear.Reset();
        Services.Suggest.Reset();
        Speak.Fresh();
        CheckFunctionServices();
        Changed();
    }

    // MARK: Fork, services by function (spec 006)

    /// The ids the functions name besides the service in use, each once.
    public IReadOnlyList<string> FunctionServiceIds() =>
        new[] { Settings.HearBackup, Settings.SuggestMain, Settings.SuggestBackup, Settings.VoiceMain.StartsWith(VoiceCatalog.ElevenPrefix) ? AIProvider.ElevenLabs.Id : "",
                Settings.VoiceBackup.Split(':')[0], OwnVoice.Exists ? "ling" : "" }
            .Where(id => id.Length > 0 && id != Settings.AiProvider && AIProvider.Find(id) is not null).Distinct().ToList();

    /// Each function's other services with a key is checked once (launch, a change): the settings
    /// show whether its key works before a call needs it.
    void CheckFunctionServices()
    {
        foreach (var id in FunctionServiceIds())
            if (Services.For(id) is { HasKey: true } c && c.Health.At is null && !c.Health.IsRunning) _ = c.Check();
    }

    /// Settings › AI 服务 › Por função: `slot` is hearMain, hearBackup, suggestMain, suggestBackup,
    /// voiceMain or voiceBackup. A principal never is its own reserve: picking the reserve's service
    /// as the principal swaps them.
    public void SetFunction(string slot, string value)
    {
        var s = Settings;
        switch (slot)
        {
            case "hearMain":
                if (value == s.AiProvider || AIProvider.Named(value).Id != value) return;
                SetAIProvider(value);
                return;
            case "hearBackup": s.HearBackup = value == s.AiProvider ? "" : value; break;
            case "suggestMain":
                if (s.SuggestBackup == value) s.SuggestBackup = s.SuggestMain;
                s.SuggestMain = value;
                break;
            case "suggestBackup": s.SuggestBackup = value == s.SuggestMain ? "" : value; break;
            // The voice's principal is for every language: the ones set one by one follow it again.
            case "voiceMain":
                if (value == VoiceCatalog.CloneId && s.VoiceBackup == VoiceCatalog.CloneId) s.VoiceBackup = "openai:" + AIProvider.OpenAI.Voices[0].Id;
                s.VoiceMain = value; s.SpeakVoices.Clear();
                break;
            case "voiceBackup": s.VoiceBackup = value; break;
            default: return;
        }
        Log.Debug($"ai functions: {slot} -> {(value.Length == 0 ? "none" : value)}");
        s.Save();
        Services.Hear.Reset();
        Services.Suggest.Reset();
        Speak.Fresh();
        CheckFunctionServices();
        Changed();
    }

    /// A text-only service's model, or a voice-only one's (Settings › Por função); "" goes back to
    /// the recommended one.
    public void SetFunctionModel(string id, string model)
    {
        if (AIProvider.Find(id) is not { } p || !(p.TextOnly || p.VoiceOnly)) return;
        var table = p.VoiceOnly ? Settings.AiVoiceModels : Settings.AiModels;
        if (model.Length > 0) table[id] = model; else table.Remove(id);
        Settings.Save();
        Services.For(id).KeyChanged();
        if (Services.For(id).HasKey) _ = Services.For(id).Check();
        Changed();
    }

    /// Spec 020: the first steps' plan, from the keys that passed: each function's principal and
    /// reserve at once (KeyPlan.Build). The service that hears is the one in use, so changing it
    /// reads its key again.
    public void ApplyKeyPlan(KeyPlan.Slots p)
    {
        var s = Settings;
        if (p == KeyPlan.Slots.Of(s)) return;
        var hearChanged = p.Hear != s.AiProvider;
        // The voice's principal is for every language: the ones set one by one follow it again.
        if (p.VoiceMain != s.VoiceMain) s.SpeakVoices.Clear();
        (s.AiProvider, s.HearBackup, s.SuggestMain, s.SuggestBackup, s.VoiceMain, s.VoiceBackup) = (p.Hear, p.HearBackup, p.SuggestMain, p.SuggestBackup, p.VoiceMain, p.VoiceBackup);
        s.Save();
        Log.Debug($"ai functions: plan hear {p.Hear}/{Or(p.HearBackup)}, suggest {p.SuggestMain}/{Or(p.SuggestBackup)}, voice {Or(p.VoiceMain)}/{Or(p.VoiceBackup)}");
        static string Or(string v) => v.Length == 0 ? "none" : v;
        if (hearChanged) { AIChanged(); return; }
        Services.Hear.Reset();
        Services.Suggest.Reset();
        Speak.Fresh();
        CheckFunctionServices();
        Changed();
    }

    /// Another service's key, saved in its own file (never in settings) and checked.
    public bool SaveServiceKey(string id, string key)
    {
        if (AIProvider.Find(id) is null || key.Trim().Length == 0) return false;
        if (id == Settings.AiProvider) { if (!Key.Save(key)) return false; AIChanged(); return true; }
        if (!Key.Save(key, id)) return false;
        var c = Services.For(id);
        c.KeyChanged();
        Speak.Fresh();
        _ = c.Check();
        Changed();
        return true;
    }

    public void RemoveServiceKey(string id)
    {
        if (id == Settings.AiProvider || AIProvider.Find(id) is null) return;
        Key.Remove(id);
        Services.For(id).KeyChanged();
        Changed();
    }

    /// For the debug pipe: each function's chain, who is in use and the last failure (never a key).
    public JsonObject FunctionState()
    {
        JsonObject Route(AIRoute r) => new()
        {
            ["chain"] = new JsonArray([.. r.Chain().Select(c => (JsonNode)new JsonObject { ["id"] = c.Provider.Id, ["model"] = c.Config.TextModel, ["key"] = c.HasKey, ["state"] = c.KeyState.ToString(), ["check"] = c.Health.Summary })]),
            ["inUse"] = r.InUse, ["onReserve"] = r.OnReserve, ["answered"] = r.Answered,
            ["lastFailure"] = r.LastFailure is { } f ? $"{f.Service} {f.At:HH:mm:ss}" : null,
        };
        var v = Services.VoiceReserve;
        return new JsonObject
        {
            ["hear"] = Route(Services.Hear), ["suggest"] = Route(Services.Suggest),
            ["voice"] = new JsonObject
            {
                ["main"] = Speak.ChosenVoice(Speak.Target), ["clone"] = Speak.CloneReady,
                ["reserve"] = Settings.VoiceBackup == VoiceCatalog.CloneId ? "clone" : v is { } r ? $"{r.Client.Provider.Id}:{r.Voice}" : null,
                ["reserveSpeaks"] = Settings.VoiceBackup == VoiceCatalog.CloneId ? Speak.CloneReady : v?.Client.Speaks, ["last"] = Speak.LastVoice,
            },
        };
    }

    /// For the debug pipe: the AI service in use and what its last check found (never the key).
    public JsonObject AIState()
    {
        var c = Ling.Config;
        return new JsonObject
        {
            ["provider"] = c.Provider.Id, ["base"] = c.Base, ["hearBase"] = c.HearBase, ["text"] = c.TextModel, ["hear"] = c.HearModel, ["voice"] = c.VoiceModel,
            ["notesBase"] = c.NotesApart ? c.ForNotes.Base : null, ["notesModel"] = c.NotesApart ? c.ForNotes.TextModel : null, ["notesOwnKey"] = Ling.NotesHasOwnKey,
            ["state"] = Ling.KeyState.ToString(), ["hears"] = Ling.Hears, ["seconds"] = Ling.Seconds is { } s ? Math.Round(s, 1) : null,
            ["check"] = Ling.Health.Summary,
            ["problem"] = Ling.Health.Message(Ling.ServiceLabel, Ling.ServiceHost, Ling.Config.TextModel, Ling.HearName),
            ["proxy"] = Ling.Health.ProxyLine(Ling.ServiceLabel, Ling.ServiceHost),
            ["tray"] = AIProblem()?.Title,
            ["dot"] = Problem is not null ? "problem" : Listen.Listening ? "live" : null,
            ["blocking"] = Problem,
            ["notified"] = problemNotified,
            ["simulated"] = Ling.SimulateCheck?.ToString() ?? (Ling.SimulateBalance is null ? null : "lowBalance"),
            ["catalog"] = new JsonArray(Ling.TextCatalog.Count, Ling.HearCatalog.Count), ["keyFile"] = Path.GetFileName(Key.File_),
            ["customOnly"] = Settings.AiCustomOnly, ["googleOff"] = Translator.GoogleOff, ["untranslated"] = Translator.SentencesUntranslated,
        };
    }

    public void SetView(string view)
    {
        Settings.View = view;
        Settings.Save();
        Changed();
    }

    /// Dev pipe (spec 015): open the call window's Resumo or Transcrição, or fold them ("closed").
    public void CallPanel(string how) { ShowNotes(); notesWindow!.SetPanel(how); }

    public void CallDetails(bool on) { ShowNotes(); notesWindow!.SetDetails(on); }

    /// Spec 027: the call window's edge, width or answer size changed in Configurações: it moves
    /// there now, and the answer is drawn again at its size.
    public void CallWindowChanged()
    {
        Settings.Save();
        notesWindow?.Place();
        notesWindow?.Refresh();
    }

    public void SetTarget(string target)
    {
        Settings.Target = target;
        Settings.Save();
        Changed();
    }

    /// Spec 018: the manual inside the app, written beside the settings and opened in the PDF reader.
    public void OpenManual()
    {
        if (Manual.Save(Paths.Root) is { } path && Open(path)) return;
        Toast("Não deu para abrir o manual", "Ele também vem na pasta de instalação: 3 - Manual do Arara.pdf");
    }

    /// Configurações › Sobre: the license, or the credits with the Apache text, in Notepad.
    public void OpenLegal(string fileName, params string[] names)
    {
        if (Legal.Save(Paths.Root, fileName, names) is { } path && Open(path)) return;
        Toast("Não deu para abrir o arquivo", "Os arquivos LICENSE e NOTICE também vêm na pasta de instalação");
    }

    /// False when no browser took it (none set, or Windows refused).
    public static bool Open(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); return true; }
        catch (Exception e) { Log.Debug($"update: open failed {e.GetType().Name}: {e.Message}"); return false; }
    }

    // MARK: Fork, theme (spec 020)

    bool themeSet, themeWaiting;

    /// A new theme chosen during a call: the windows keep their colours until it ends.
    public bool ThemeWaiting => themeWaiting;

    public void SetTheme(string theme)
    {
        Settings.Theme = ThemeChoice.Parse(theme);
        Settings.Save();
        Log.Debug($"theme: chose {Settings.Theme}");
        ApplyTheme();
    }

    /// The colours the setting and Windows call for, in every window now open (the palette's
    /// brushes change in place) and in the stock controls. Not during a call: the call window
    /// keeps its colours until the meeting ends.
    public void ApplyTheme()
    {
        var dark = ThemeChoice.IsDark(Settings.Theme, Native.AppsUseLightTheme());
        if (themeSet && dark == Palette.IsDark) { if (themeWaiting) { themeWaiting = false; Changed(); } return; }
        if (themeSet && Listen.Listening) { themeWaiting = true; Changed(); return; }
        themeSet = true; themeWaiting = false;
        Palette.Apply(dark);
#pragma warning disable WPF0001
        application.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        foreach (Window w in application.Windows) Native.DarkFrame(w, dark);
        Log.Debug($"theme: {(dark ? "dark" : "light")}");
        Changed();
    }

    public bool HotkeyRegistered => hotkey?.Registered ?? false;
    public void SettingsChanged()
    {
        SpeakerLabels.Voices = Settings.SpeakerVoices;
        Changed();
    }

    /// Spec 019: leaving while the meeting app hears me through the cable leaves the room without my
    /// voice until the mic is changed there, so the menu's Sair asks first.
    public async Task QuitAsking()
    {
        if (relay is { Error: null } && cableHeardBy.Count > 0
            && MessageBox.Show("O app da chamada ouve você pelo VB-Cable. Se o Arara fechar agora, a outra pessoa deixa de ouvir você até você trocar o microfone no app da chamada.\n\nSair mesmo assim?",
                "Arara", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await Quit();
    }

    public async Task Quit()
    {
        StopRelay();
        if (Listen.Listening) await StopListening();
        else await stopping;
        Store.Flush();
        hotkey?.Dispose();
        suggestTick?.Stop();
        suggestKey?.Dispose();
        talk?.Dispose();
        tray.Visible = false;
        tray.Dispose();
        application.Shutdown();
    }

    /// For the debug pipe: what a test needs to see (never meeting text).
    /// 存到文件夹 for the debug pipe (paths and file names, never meeting text).
    public JsonObject ExportState()
    {
        var ex = FolderExport;
        return new JsonObject
        {
            ["on"] = ex.On, ["folder"] = ex.Folder, ["short"] = ex.Folder is { } f ? FolderExportUi.ShortPath(f) : null,
            ["checking"] = ex.Checking, ["problem"] = ex.Trouble?.Kind.ToString(), ["message"] = ex.Trouble?.Message,
            ["protected"] = ex.Folder is { } pf && FolderExportFormat.Protected(pf), ["vault"] = ex.Folder is { } vf ? FolderExportFormat.Vault(vf) : null,
            ["files"] = new JsonObject(ex.State.Files.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
            ["pending"] = new JsonArray(ex.State.Pending.Select(id => (JsonNode?)id).ToArray()),
            ["unwritten"] = ex.Unwritten.Count, ["lastFile"] = ex.State.LastFile, ["lastAt"] = ex.State.LastAt?.ToString("o"),
        };
    }

    public JsonObject State() => new()
    {
        ["listening"] = Listen.Listening,
        ["session"] = Listen.SessionId,
        ["lines"] = Listen.SessionId is { } id ? Store.Get(id)?.Lines.Count ?? 0 : 0,
        ["pending"] = Listen.Pending,
        ["spoken"] = Listen.Spoken,
        ["target"] = Listen.Target,
        ["problem"] = Listen.Problem?.ToString(),
        ["notes"] = Notes.Status.ToString(),
        ["topics"] = Notes.Notes.Topics.Count,
        ["key"] = Ling.KeyState.ToString(),
        ["ai"] = AIState(),
        ["view"] = Settings.View,
        // Fork (spec 015): the call window, its folded panel ("closed", "notes", "transcript"), and the bar.
        ["callVisible"] = NotesVisible,
        ["page"] = mainWindow is { IsVisible: true } main ? main.Page : null,
        // Spec 025: the training's phase, "Recording 1/3", with the problem when it stopped.
        ["train"] = mainWindow?.TrainState,
        ["filter"] = mainWindow?.Filter,
        ["callPanel"] = notesWindow?.PanelState,
        ["barVisible"] = SubtitleBarVisible,
        ["sessions"] = Store.All().Count,
        ["hotkey"] = HotkeyRegistered,
        ["speakerVoices"] = Settings.SpeakerVoices,
        ["confirmingEnd"] = ConfirmingEnd,
        ["voices"] = Listen.SessionId is { } vid && Store.Get(vid) is { } vs ? string.Join(",", vs.Lines.Where(l => l.Speaker == "them").Select(l => SpeakerLabels.Numbers(vs.Lines).TryGetValue(l.Id, out var n) ? n.ToString() : l.Voice is { } v ? $"v{v}" : "-")) : "",
        // Fork (spec 012): each voice's name, and who the live card shows with how many lines.
        ["names"] = Listen.SessionId is { } nid ? Store.Read(nid, s => string.Join(",", SpeakerNames.Of(s).OrderBy(kv => kv.Key).Select(kv => $"v{kv.Key}={kv.Value}"))) : "",
        ["turn"] = Listen.SessionId is { } tid ? Store.Read(tid, s => Turns.Current(s.Lines, SpeakerNames.Of(s)) is { } t
            ? $"{(t.Mine ? "me" : SpeakerNames.Label(t.Voice, SpeakerLabels.VoiceNumbers(s.Lines), SpeakerNames.Of(s)) ?? "?")}:{string.Join("+", t.Lines.Select(l => l.Id))}" : null) : null,
        // Fork (spec 013): the meeting's participants as kept with the call.
        ["participants"] = Listen.SessionId is { } pid ? Store.Read(pid, s => string.Join(",", s.Participants ?? [])) : "",
        // Fork (spec 014): the interview in use, and the last one the pipe prepared.
        ["prep"] = ActivePrep?.Id,
        ["prepStep"] = devPrepStep,
        ["prepProblem"] = devPrepProblem,
        ["prepLast"] = devPrepLast,
        ["speak"] = Settings.Speak,
        ["speakState"] = Speak.State.ToString(),
        ["speakTarget"] = Speak.Target,
        ["said"] = Speak.Said,
        ["heard"] = Speak.Heard,
        ["speakProblem"] = Speak.Problem,
        ["voice"] = Speak.LastVoice,
        ["ownVoice"] = OwnVoice.Exists ? Math.Round(OwnVoice.Duration, 1) : null,
        ["ownVoiceReady"] = Speak.CloneReady,
        ["voiceFor"] = Speak.ChosenVoice(Speak.Target),
        ["cable"] = Endpoints.Cable() is not null,
        ["autostart"] = AutoStart.Enabled,
        ["ending"] = Ending is { } p ? $"{EndingTitle(p)} · {EndingLeft(p)}" : null,
        ["autoEnded"] = AutoEnded,
        ["inCall"] = endWatch is { } w ? string.Join(",", w.InCall.Values) : null,
        ["callLine"] = Listen.Listening ? LiveLine().ToString() : null,
        ["listenSource"] = Settings.Listens,
        ["mic"] = MicOn,
        ["roomEcho"] = Listen.Echo?.Gate.Echo,
        ["roomMusic"] = Listen.Echo?.Gate.PlayingMusic,
        ["room"] = Listen.Room,
        ["recordAudio"] = Settings.RecordAudio,
        ["export"] = ExportState(),
        ["hasAudio"] = Listen.SessionId is { } aid && Store.Get(aid) is { } a ? a.HasAudio : null,
        ["player"] = mainWindow?.PlayerState(),
    };
}

/// Debug commands over a named pipe (\\.\pipe\arara-dev), dev builds only: the Windows
/// counterpart of the Mac's `tools/lsctl`. One command per connection, one JSON line back.
///   state | start | stop | feed <wav> | sample | view notes|subtitles | callpanel transcript|notes|closed | calldetails on|off | page inicio|preparar|reunioes|configuracoes | filter todas|preparadas | preptab mapa|perguntas|lacunas|empresa|nova
///   listensource system|room|both | fakeroom <wav>|off (a WAV the room mic hears; the VM has no mic)
///   show notes|records|settings [page]|flyout|menu | quit
///   calls <program=name,…>|none|real | realcalls | endtimes <silence> <countdown> <grace>|off | endkeep
///   provider ling|openrouter|zenmux|custom | ai-model hear|text|voice <id> (设置 › AI 服务; no id: the recommended)
///   ownvoice <wav>[|<text>] | ownvoice remove | ownvoice dialog [<wav>] | voice <lang>=<id> (我自己的声音)
///   open <id> [transcript] | play <seconds>|toggle|speed|follow|row <i> | recordaudio on|off (保存会议录音 and 回放)
///   aacencode <wav>|<out.aac> | aacrewrap <in.aac>|<out.m4a>[|<seconds>]
///   ai-check | ai-check-sim <reason|lowBalance|off> (unreachable, invalidKey, noCredit, noModel, deaf, busy…)
///   ai-custom-only on|off (语音和文字只发给你的服务; acts with the custom service only)
///   改正听错的词: silentlisten [lang] | heard <text> (a finished sentence, no audio) | fixes on|off | asknames on|off
///   vocabadd <word = heard、…|…> | vocabremove <word> | vocabstate | fixstate [@id] | fixanswer yes|no [@id]
///   fixlater | fixrevert <line> [@id] | fixedit <line>=<text>[|one][|keep0] [@id] | fixundo
static class DebugServer
{
    static string Pipe => Paths.Dev ? "arara-dev" : "arara";

    public static void Start(Controller app)
    {
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var server = new NamedPipeServerStream(Pipe, PipeDirection.InOut, 1);
                    server.WaitForConnection();
                    using var reader = new StreamReader(server);
                    using var writer = new StreamWriter(server) { AutoFlush = true };
                    var line = reader.ReadLine() ?? "";
                    // A release build only takes a second launch's and the installer's few commands; the
                    // rest is for dev builds.
                    if (!Paths.Dev && line is not ("show records" or "setup status" or "setup quit" or "setup opened")) { writer.WriteLine("{\"error\":\"dev builds only\"}"); continue; }
                    var reply = app.Dispatcher().Invoke(() => Run(app, line));
                    writer.WriteLine(reply.ToJsonString());
                }
                catch (Exception e) { Log.Debug($"debug: {e.GetType().Name}"); Thread.Sleep(200); }
            }
        }) { IsBackground = true, Name = "DebugServer" }.Start();
    }

    static Dispatcher Dispatcher(this Controller _) => Application.Current.Dispatcher;

    static JsonObject Quitting(Controller app) { _ = app.Quit(); return new JsonObject { ["ok"] = true }; }
    static JsonObject Opened(Controller app) { app.FromInstaller(); return new JsonObject { ["ok"] = true }; }

    static JsonObject Run(Controller app, string line)
    {
        var parts = line.Trim().Split(' ', 2);
        var arg = parts.Length > 1 ? parts[1].Trim() : "";
        // The installer asks for status every 2 seconds while its window is open: not worth a line each.
        if (line != "setup status") Log.Debug($"debug: {parts[0]}");
        switch (parts[0])
        {
            // The installer (Install.cs): is a meeting on, quit for the new copy, show yourself.
            case "setup": return arg switch
            {
                "status" => new JsonObject { ["listening"] = app.Listen.Listening },
                "quit" => Quitting(app),
                _ => Opened(app),
            };
            case "start": _ = app.StartChecked(app.NewSource); break;
            // mic:<on|off> is the button; listenSource:<system|room|both> the old names for it.
            case "mic" or "listensource": app.SetMic(arg is "on" or "both" or "room"); break;
            case "roomechosim": app.SetFakeEcho(arg is "real" or "" ? null : arg != "off"); break;
            case "fakeroom": app.SetFakeRoom(arg is "" or "off" ? null : arg); break;
            case "stop": _ = app.StopListening(); break;
            case "end": app.RequestStop(); break;  // the user's 结束: asks first when anything was said
            case "notesproblem": app.Notes.SimulateStatus(arg); break;
            case "feed": _ = app.StartChecked(() => new FileAudioSource(arg)); break;
            case "sample": _ = app.PlaySample(); break;
            case "view": app.SetView(arg == "subtitles" ? "subtitles" : "notes"); break;
            // Fork (spec 015): the call window's folded panel and its suggestion's Detalhes.
            case "callpanel": app.CallPanel(arg); break;
            case "calldetails": app.CallDetails(arg == "on"); break;
            // The main window's menu (spec 015, parte B): page inicio|preparar|reunioes|configuracoes,
            // and the meetings' filter: filter todas|preparadas.
            case "page": app.ShowMain(arg.Length == 0 ? "inicio" : arg); break;
            case "filter": app.ShowMain("reunioes"); app.MainFilter(arg); break;
            case "preptab": app.ShowMain("preparar"); app.MainPrepTab(arg); break;
            case "show":
                if (arg == "records") app.ShowRecords();
                else if (arg.StartsWith("settings")) { app.ShowSettings(); if (arg.Length > 9) app.SettingsPage(arg[9..]); }
                else if (arg == "flyout") app.ShowFlyout();
                else if (arg == "menu") app.ShowMenu();
                else if (arg == "prep") app.ShowPrep();
                else if (arg.StartsWith("onboarding")) app.ShowOnboarding(int.TryParse(arg[10..].Trim(), out var n) ? n : null);
                else app.ShowNotes();
                break;
            case "hide": if (arg == "notes") app.HideNotes(); break;
            case "toast": app.Toast(L("纪要整理好了"), LF("%@ · 点这里打开", "Test"), () => app.ShowRecords()); break;
            case "problem": app.Listen.SimulateProblem(arg); break;
            case "speak":
                if (arg == "on" || arg == "off") { app.Settings.Speak = arg == "on"; app.Settings.Save(); app.SettingsChanged(); }
                else _ = app.Speak.Speak(Wav.Bytes(Wav.Read(arg)), new DeviceSpeaker(Endpoints.Cable));
                break;
            // 我自己的声音 without a microphone: "ownvoice <wav>[|<what it says>]" checks a recording as
            // the dialog does (heard by Ming unless the words are given) and keeps it; "ownvoice remove"
            // is 删除; "ownvoice dialog [<wav>]" opens the recording dialog (with a WAV: as if just read).
            case "ownvoice":
            {
                if (arg == "remove") { app.RemoveOwnVoice(); return new JsonObject { ["ownVoice"] = app.OwnVoice.Exists }; }
                if (arg.StartsWith("dialog"))
                {
                    var file = arg[6..].Trim();
                    app.Dispatcher().BeginInvoke(() => VoiceCloneDialog.Open(app, app.Speak.Target, file.Length > 0 ? Wav.Bytes(Wav.Read(file)) : null));
                    break;
                }
                // Fork: "ownvoice probe <ref.wav>|<what it says>|<out.wav>[|<line to speak>]": a line
                // (the sample one by default) in a voice cloned from that clip, into a file. The clip is
                // trimmed and cut as the dialog keeps it (heard again by Ming when cut, since the words
                // given no longer match). Nothing is kept or played: for finding what the service
                // accepts as a reference and whether it says a long line whole.
                if (arg.StartsWith("probe "))
                {
                    var q = arg[6..].Split('|', 5);
                    if (q.Length < 3) return new JsonObject { ["error"] = "ownvoice probe <ref.wav>|<text>|<out.wav>[|<line>[|<max s>]]" };
                    var max = q.Length > 4 && double.TryParse(q[4].Trim(), System.Globalization.CultureInfo.InvariantCulture, out var m) ? m : VoiceReference.MaxSeconds;
                    var raw = Wav.Bytes(Wav.Read(q[0].Trim()));
                    var outFile = q[2].Trim();
                    var lang = app.Speak.Target;
                    var say = q.Length > 3 && q[3].Trim() is { Length: > 0 } l ? l : VoiceCatalog.Sample(lang);
                    _ = Task.Run(async () =>
                    {
                        var trimmed = VoicePace.Trim(raw);
                        var refWav = VoicePace.Best(trimmed, max);
                        string said;
                        try { said = refWav.Length == trimmed.Length ? q[1].Trim() : await app.Transcribe(refWav) ?? ""; }
                        catch (LingException) { said = ""; }
                        var got = new List<byte>();
                        string result;
                        try
                        {
                            await foreach (var chunk in app.Services.Cloner.Speech(say, null, VoiceCatalog.MingLanguage(lang), ("data:audio/wav;base64," + Convert.ToBase64String(refWav), said)))
                                got.AddRange(chunk);
                            result = $"{got.Count / 48000.0:F1} s of audio";
                        }
                        catch (LingException e) { result = $"failed {e.Message}"; }
                        var samples = new short[got.Count / 2];
                        Buffer.BlockCopy(got.ToArray(), 0, samples, 0, samples.Length * 2);
                        File.WriteAllBytes(outFile, Wav.Bytes(samples, 24000));
                        // Whether the whole line came out: Ming hears the result back and only the word
                        // counts are logged (never the words).
                        if (samples.Length > 24000)
                        {
                            try { result += $", heard back {VoicePace.Tokens(await app.Transcribe(Wav.Bytes(Wav.Read(outFile))) ?? "").Count} of {VoicePace.Tokens(say).Count} words"; }
                            catch (LingException e) { result += $", hearing back failed {e.Message}"; }
                        }
                        Log.Debug($"ownvoice probe: reference {(raw.Length - 44) / 32000.0:F1} s kept as {(refWav.Length - 44) / 32000.0:F1} s, {said.Length} chars, line {say.Length} chars -> {result}");
                    });
                    break;
                }
                var p = arg.Split('|', 2);
                var wav = Wav.Bytes(Wav.Read(p[0]));
                var given = p.Length > 1 ? p[1].Trim() : null;
                var target = app.Speak.Target;
                _ = Task.Run(async () =>
                {
                    var (outcome, text, trimmed) = await VoiceCloneCheck.Check(wav, w => given is not null ? Task.FromResult<string?>(given) : app.Transcribe(w));
                    Log.Debug($"ownvoice: {outcome}");
                    if (outcome == VoiceCloneCheck.Outcome.Ready) app.Dispatcher().Invoke(() => app.SaveOwnVoice(trimmed, text, target));
                });
                break;
            }
            // voice <lang>=<id>: 线上的人听到的声音 for a language ("voice en=clone", "voice zh=ming:灵小雅").
            case "voice":
            {
                var kv = arg.Split('=', 2);
                if (kv.Length == 2) { app.Settings.SpeakVoices[VoiceCatalog.Key(kv[0])] = kv[1]; app.Settings.Save(); app.SettingsChanged(); }
                return new JsonObject { ["voice"] = app.Speak.ChosenVoice(kv[0]), ["clone"] = app.Speak.CloneReady };
            }
            case "provider": app.SetAIProvider(arg); break;
            // Fork (spec 006): "functions" says each function's chain and who is in use; "function
            // <slot> <id>" sets one (hearMain, hearBackup, suggestMain, suggestBackup, voiceBackup;
            // "-" for none); "ai-fail <id> <Network|Timeout|InvalidKey|off>" makes that service's
            // requests fail at once, to watch its reserve take over.
            case "functions": return app.FunctionState();
            // Fork: "langs" says the language the other side is taken to speak and the one my voice
            // goes out in; "tts <service>|<voice>|<lang>|<out.wav>|<text>" writes a test line in one
            // of a service's voices to a file (a clip in a language Windows has no voice for).
            case "langs": return new JsonObject { ["spoken"] = app.Listen.Spoken, ["reply"] = app.Listen.Reply, ["speakTarget"] = app.Speak.Target, ["mine"] = app.Speak.MyLanguage };
            // Fork (spec 008): "vault" says how much of the vault is in; "vault find <question>"
            // which pieces a question picks; "ask <lang>|<as heard>|<in Portuguese>" hands the
            // suggestions a line of the other side, as if heard; "suggestion" the answer now.
            case "vault":
            {
                if (arg.StartsWith("find "))
                    return new JsonObject { ["pieces"] = new JsonArray([.. app.Vault.Find(arg[5..]).Select(p => (JsonNode)new JsonObject { ["note"] = p.Note, ["heading"] = p.Heading, ["chars"] = p.Text.Length })]) };
                var (notes, pieces) = app.Vault.Size();
                return new JsonObject { ["on"] = app.Settings.VaultOn, ["root"] = VaultBase.Root(app.Settings.VaultFolder, app.Settings.ExportFolder) is { } r ? FolderExportFormat.LastName(r) : null, ["notes"] = notes, ["pieces"] = pieces };
            }
            case "ask":
            {
                var q = arg.Split('|', 3);
                if (q.Length < 3) return new JsonObject { ["error"] = "ask <lang>|<as heard>|<in Portuguese>" };
                // While listening, at the meeting's clock: the answer is kept with it (spec 009).
                var at = app.Listen.Listening && app.Store.Get(app.Listen.SessionId ?? "") is { } live ? (DateTimeOffset.Now - live.StartedAt).TotalSeconds : 0;
                app.Suggest.Heard(new TranscriptLine { Id = "dev-" + Environment.TickCount64, Speaker = "them", SrcLang = q[0].Trim(), Src = q[1].Trim(), Dst = q[2].Trim(), DstLang = "pt", T = at });
                return new JsonObject { ["status"] = app.Suggest.Status.ToString() };
            }
            // Conexões (005): each row's state and detail, as the page shows them.
            case "connections":
            {
                var rows = Connections.Build(app.ConnectionFacts());
                return new JsonObject
                {
                    ["summary"] = Connections.Summary(rows),
                    ["rows"] = new JsonArray([.. rows.Select(r => (JsonNode)new JsonObject { ["id"] = r.Id, ["state"] = r.State.ToString(), ["detail"] = r.Detail, ["page"] = r.Page })]),
                };
            }
            case "suggestion":
            {
                var now = app.Suggest.Current;
                return new JsonObject
                {
                    ["status"] = app.Suggest.Status.ToString(), ["problem"] = app.Suggest.Problem, ["seconds"] = now?.Seconds, ["notes"] = app.Suggest.NotesUsed,
                    ["outside"] = now?.OutsideProfile, ["by"] = now?.By ?? app.Services.Suggest.InUse, ["question"] = now?.QuestionPt, ["answer"] = now?.Answer,
                };
            }
            case "tts":
            {
                var q = arg.Split('|', 5);
                if (q.Length < 5 || AIProvider.Find(q[0].Trim()) is null) return new JsonObject { ["error"] = "tts <service>|<voice>|<lang>|<out.wav>|<text>" };
                var client = app.Services.For(q[0].Trim());
                var (voice, lang, outFile, say) = (q[1].Trim(), q[2].Trim(), q[3].Trim(), q[4].Trim());
                _ = Task.Run(async () =>
                {
                    var got = new List<byte>();
                    // Spec 017: the first sound and the whole sentence, to set ElevenLabs beside marin.
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    long? first = null;
                    var languageId = client.Config.IsLing ? VoiceCatalog.MingLanguage(lang) : client.Provider.VoiceOnly ? VoiceCatalog.Key(lang) : null;
                    try
                    {
                        await foreach (var chunk in client.Speech(say, voice.Length > 0 ? voice : null, languageId)) { first ??= clock.ElapsedMilliseconds; got.AddRange(chunk); }
                    }
                    catch (LingException e) { Log.Debug($"tts: {client.Provider.Id} failed {e.Message}"); return; }
                    var samples = new short[got.Count / 2];
                    Buffer.BlockCopy(got.ToArray(), 0, samples, 0, samples.Length * 2);
                    File.WriteAllBytes(outFile, Wav.Bytes(samples, 24000));
                    Log.Debug($"tts: {client.Provider.Id} {client.Config.VoiceModel} {lang} first sound {first} ms, all in {clock.ElapsedMilliseconds} ms, {samples.Length / 24000.0:F1} s written");
                });
                break;
            }
            case "function":
            {
                var kv = arg.Split(' ', 2);
                if (kv.Length == 2) app.SetFunction(kv[0], kv[1].Trim() == "-" ? "" : kv[1].Trim());
                return app.FunctionState();
            }
            case "ai-fail":
            {
                var kv = arg.Split(' ', 2);
                if (kv.Length < 2 || AIProvider.Find(kv[0]) is null) return new JsonObject { ["error"] = "ai-fail <id> <Network|Timeout|InvalidKey|off>" };
                app.Services.For(kv[0]).SimulateFailure = Enum.TryParse<LingException.Kind>(kv[1], true, out var kind) ? kind : null;
                Log.Debug($"ai-fail {kv[0]} -> {app.Services.For(kv[0]).SimulateFailure?.ToString() ?? "off"}");
                return app.FunctionState();
            }
            // switchtoling: the 改用 Ling on a status line (logs why when it isn't offered).
            case "switchtoling": Log.Debug($"switchtoling offered={app.CanSwitchToLing}"); app.SwitchToLing(); break;
            case "ai-check":
                // ai-check: a check now; ai-check-sim <reason|lowBalance|off>: every check ends this way (screenshots).
                _ = app.Ling.Check();
                break;
            case "ai-check-sim":
                app.Ling.SimulateCheck = Enum.TryParse<AICheck.Reason>(arg, true, out var reason) ? reason : null;
                app.Ling.SimulateBalance = arg == "lowBalance" ? 0.4 : null;
                _ = app.Ling.Check();
                break;
            case "ai-custom-only": app.Settings.AiCustomOnly = arg == "on"; app.Settings.Save(); app.AIChanged(); break;
            // 纪要 on a custom service: "ai-notes same|own [address]" (the notes model: ai-model notes <id>).
            case "ai-notes":
            {
                var p = arg.Split(' ', 2);
                app.Settings.AiCustomNotesOwn = p[0] == "own";
                if (p.Length > 1) app.Settings.AiCustomNotesBase = p[1].Trim();
                app.Settings.Save(); app.AIChanged();
                break;
            }
            case "ai-model":
            {
                var kv = arg.Split(' ', 2);
                app.SetAIModel(kv[0], kv.Length > 1 ? kv[1].Trim() : "");
                break;
            }
            case "speakers": app.Settings.SpeakerVoices = arg == "on"; app.Settings.Save(); app.SettingsChanged(); break;
            // speaker: the defaults and whether the cable holds the speaker; "cable" hands it the speaker
            // (what Windows may do on install), "install" does that and then the installer's give-back,
            // "restore" is 恢复声音, "notify" the startup notification again.
            case "speaker":
                if (arg is "cable" or "install")
                {
                    var before = Endpoints.Defaults();
                    var to = Endpoints.Cable()!.Id;
                    for (var role = 0; role < 3; role++) Endpoints.SetDefault(to, role);
                    if (arg == "install") _ = CableInstaller.GiveBackDefaults(before); // about 4 s; ask "speaker" after
                }
                else if (arg == "restore") Endpoints.RestoreSpeaker();
                else if (arg == "notify") { app.Settings.CableSpeakerNotified = false; app.NotifyCableSpeaker(); }
                return new JsonObject { ["onCable"] = Endpoints.SpeakerIsCable(), ["speaker"] = Endpoints.Default(Endpoints.Flow.Render)?.Name, ["notified"] = app.Settings.CableSpeakerNotified,
                    ["defaults"] = string.Join(" ", Endpoints.Defaults().OrderBy(d => d.Key).Select(d => $"{d.Key}={(Endpoints.CableIds().Contains(d.Value) ? "cable" : "real")}")) };
            case "fakemic": app.SetFakeMic(arg == "off" ? null : arg); break;
            // talkmic <name>: the talk key reads this input (with fakemic the WAV is still what is sent).
            case "talkmic": app.SetTalkMic(arg is "" or "off" ? null : arg); break;
            // Spec 019: "relay": the mic into the cable as it stands (device and program names only).
            case "relay": return app.RelayState();
            // "press down|up": the talk key without a keyboard (the relay stops, then comes back).
            case "press": app.DebugPress(arg == "down"); return app.RelayState();
            // Fork: "miccheck": 1.5 s from every microphone, how much sound came and how loud (numbers
            // and names only), for "recorded 0 s".
            case "miccheck":
                _ = Task.Run(() =>
                {
                    foreach (var d in Endpoints.All(Endpoints.Flow.Capture))
                    {
                        var r = new DeviceRecorder(d.Id);
                        r.Start();
                        Thread.Sleep(1500);
                        var pcm = r.Stop();
                        var peak = pcm.Length == 0 ? 0 : pcm.Max(s => Math.Abs((int)s)) / 32768.0;
                        Log.Debug($"miccheck: {d.Name}: {pcm.Length / 16000.0:F2} s, peak {peak:F3}{(r.Error is { } e ? $", error {e}" : "")}");
                    }
                    Log.Debug("miccheck: done");
                });
                break;
            case "record": _ = app.RecordCable(arg); break;
            // 回放: "open <id> [transcript]", "play <seconds>|toggle|speed|follow|row <i>" (follow: 回到正在播放; row: a line
            // clicked), "recordaudio on|off".
            case "rename": { var p = arg.Split(' ', 2); app.Store.Rename(p[0], p.Length > 1 ? p[1] : ""); break; }  // rename <id> <title> ("" back to automatic)
            case "open": { var p = arg.Split(' '); app.OpenRecord(p[0], p.Length > 1 ? p[1] : "notes"); break; }
            case "play": app.Play(arg); break;
            // 存到文件夹: export [state] | on | off | folder <path> | choose | all | retry
            case "export":
            {
                var p = arg.Split(' ', 2);
                switch (p[0])
                {
                    case "on": if (app.FolderExport.Folder is { } f) app.FolderExport.Choose(f); else app.FolderExport.Choose(FolderExportFormat.DefaultFolder()); break;
                    case "off": app.FolderExport.TurnOff(); break;
                    case "folder" when p.Length > 1: app.FolderExport.Choose(p[1].Trim().Trim('"')); break;
                    case "choose": // modal: shown after the reply, or the pipe would wait for it
                        app.ShowFolderSettings();
                        app.Dispatcher().BeginInvoke(() => { if (FolderExportUi.Choose(app.MainOwner, app.FolderExport.Folder) is { } picked) app.FolderExport.Choose(picked); });
                        break;
                    case "all": app.FolderExport.WriteAll(); break;
                    case "retry": app.FolderExport.Retry(); break;
                }
                return app.ExportState();
            }
            case "recordaudio": app.Settings.RecordAudio = arg == "on"; app.Settings.Save(); app.SettingsChanged(); break;
            // 保存会议录音 on its own: "aacencode <wav>|<out.aac>", "aacrewrap <in.aac>|<out.m4a>[|<seconds>]".
            case "aacencode":
                {
                    var p = arg.Split('|');
                    var w = app.Store.Audio?.Open(p[1]);
                    if (w is null) return new JsonObject { ["error"] = "no encoder" };
                    var pcm = Wav.Read(p[0]);
                    for (int i = 0; i < pcm.Length; i += 1600) w.Write(pcm.AsSpan(i, Math.Min(1600, pcm.Length - i)));
                    w.Close();
                    return new JsonObject { ["ok"] = true };
                }
            case "aacrewrap":
                {
                    var p = arg.Split('|');
                    return new JsonObject { ["ok"] = app.Store.Audio?.Rewrap(p[0], p[1], p.Length > 2 ? double.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture) : null) ?? false };
                }
            // preview: 试听 in the open settings (its result line shows there), else on its own.
            case "preview":
                if (arg.Length == 0 && app.OpenSettings is { } sw) _ = sw.RunPreview();
                else _ = app.Preview(arg.Length > 0 ? arg : app.Speak.Target);
                break;
            // talkkey <name>: set it; talkkey choose: settings' 更改 (the next key pressed).
            case "talkkey":
                if (arg == "choose") app.OpenSettings?.StartChoosingKey();
                else if (TalkKey.All.FirstOrDefault(k => k.Name == arg) is { } tk) app.SetTalkKey(tk);
                return new JsonObject { ["talkKey"] = PushToTalk.Current.Name };
            case "calls":
                app.FakeCalls = arg switch { "real" => null, "" or "none" => [], _ => arg.Split(',').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[^1]) };
                break;
            case "realcalls": return new JsonObject { ["calls"] = string.Join(",", MicReaders.Calls().Select(p => $"{p.Key}={p.Value}")) };
            case "endtimes":
                app.EndTimes = arg is "" or "off" ? null : arg.Split(' ') is [var a, var b, var c] ? (double.Parse(a), double.Parse(b), double.Parse(c)) : null;
                break;
            case "endkeep": app.KeepRecording(); break;
            case "quit": _ = app.Quit(); break;
            // 改正听错的词 (AppModel.debugCommand's fix commands). A command acts on the meeting being
            // listened to, else the newest; "… @<id>" names another.
            case "silentlisten": app.SilentLang = arg.Length > 0 ? arg : "zh-CN"; app.StartListening(new SilentSource()); break;
            // Fork (spec 012): "v2:Hi, I'm Maria" is a line in voice 2.
            // Spec 018: "v2:Hi, I'm Maria => Oi, sou a Maria" comes with its translation.
            case "heard":
            {
                var heardAs = System.Text.RegularExpressions.Regex.Match(arg, @"^v(\d+):\s*(.*)$", System.Text.RegularExpressions.RegexOptions.Singleline);
                var said = (heardAs.Success ? heardAs.Groups[2].Value : arg).Split(" => ", 2);
                app.Listen.DebugHeard(said[0], app.SilentLang ?? "zh-CN", heardAs.Success ? int.Parse(heardAs.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null,
                    said.Length > 1 ? said[1] : null);
                break;
            }
            // Spec 018: the manual's pictures, in a demo folder only (ARARA_HOME). "demo on" gives the
            // services in use a demo key whose checks pass and whose requests never leave the PC;
            // "demo suggest <question>|<answer>|<by>" shows an answer in the call window.
            case "demo":
            {
                if (Environment.GetEnvironmentVariable("ARARA_HOME") is null) return new JsonObject { ["error"] = "demo only runs in a demo folder (ARARA_HOME)" };
                if (arg == "on") { app.DemoOn(); return app.FunctionState(); }
                // Spec 020: "demo key gemini" passes its check, "demo key claude NoCredit" fails it so.
                if (arg.StartsWith("key ") && arg[4..].Split(' ', 2) is [var keyId, ..] && AIProvider.Find(keyId) is not null)
                {
                    var demoClient = app.Services.For(keyId);
                    if (keyId == app.Settings.AiProvider) app.Key.Save("sk-demo-0000000000000000"); else app.Key.Save("sk-demo-0000000000000000", keyId);
                    demoClient.KeyChanged();
                    demoClient.SimulateCheck = arg[4..].Split(' ', 2) is [_, var why] && Enum.TryParse<AICheck.Reason>(why, true, out var failed) ? failed : null;
                    demoClient.SimulatePass = demoClient.SimulateCheck is null;
                    demoClient.SimulateFailure = LingException.Kind.Timeout;
                    _ = demoClient.Check();
                    return new JsonObject { ["key"] = keyId, ["simulated"] = demoClient.SimulateCheck?.ToString() ?? "pass" };
                }
                if (arg.StartsWith("suggest "))
                {
                    // Spec 027: a fourth part is the answer in Portuguese, under one in the call's language.
                    var q = arg[8..].Replace("\\n", "\n").Split('|', 4);
                    app.Suggest.Show(new Suggestion(q[0].Trim(), q.Length > 1 ? q[1].Trim() : "", false, 1.6, By: q.Length > 2 && q[2].Trim().Length > 0 ? q[2].Trim() : app.Settings.SuggestMain,
                        AnswerPt: q.Length > 3 ? q[3].Trim() : null), notesUsed: 3);
                    break;
                }
                return new JsonObject { ["error"] = "demo on | demo key <id> [reason] | demo suggest <question>|<answer>|<by>|<answer in Portuguese>" };
            }
            // Fork (spec 020): "theme system|light|dark", as Configurações › Idioma sets it.
            case "theme":
                if (arg.Length > 0) app.SetTheme(arg);
                return new JsonObject
                {
                    ["theme"] = app.Settings.Theme, ["dark"] = Palette.IsDark, ["waiting"] = app.ThemeWaiting, ["page"] = Palette.Page.Color.ToString(),
                    ["windows"] = new JsonArray([.. Application.Current.Windows.OfType<Window>().Select(w => (JsonNode)$"{w.GetType().Name} {(w.Background as System.Windows.Media.SolidColorBrush)?.Color} {(ReferenceEquals(w.Background, Palette.Page) ? "page" : ReferenceEquals(w.Background, Palette.Mica) ? "mica" : "own")} frozen={w.Background?.IsFrozen}")]),
                };
            // Fork (spec 012): "<voice> <name>" as if the user typed it; no name takes it away.
            case "namevoice" when app.Listen.SessionId is { } naming && int.TryParse(arg.Split(' ', 2)[0], out var namedVoice):
                app.Store.NameVoice(naming, namedVoice, SpeakerNames.Typed(arg.Split(' ', 2) is [_, var givenName] ? givenName : ""));
                break;
            // Fork (spec 013): a meeting window as the reader would see it. "participants Maria Silva (Host),João"
            // lists them, "caption Maria Silva|So what is your stack" adds a name and its caption line,
            // "real" goes back to the real windows. "uiadump" writes the real windows' shape, no words.
            case "participants":
                app.FakePeople = arg == "real" ? null : [.. arg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
                if (arg == "real") app.FakeCaptions = null;
                break;
            case "caption":
                if (arg is "real" or "clear") { app.FakeCaptions = arg == "clear" ? [] : null; break; }
                app.FakeCaptions ??= [];
                app.FakeCaptions.AddRange(arg.Split('|', 2, StringSplitOptions.TrimEntries));
                break;
            // Fork (spec 014): "prep Acme|<the job's text, \n for a new line>" prepares as the window
            // does (state › prepStep, prepProblem, prepLast); "prepuse <id>|off" sets the one in use.
            case "prep":
                {
                    var given = arg.Split('|', 2);
                    app.DevPrepare(given[0], given.Length > 1 ? given[1].Replace("\\n", "\n") : "");
                    break;
                }
            case "prepuse": app.UsePrep(arg == "off" ? null : PrepStore.Load(arg)); break;
            case "uiadump":
                {
                    var file = Path.Combine(Paths.Root, "uia-estrutura.txt");
                    File.WriteAllText(file, MeetingWindows.Shape());
                    return new JsonObject { ["file"] = file, ["meetings"] = string.Join(",", MeetingWindows.Find().Select(m => m.App)) };
                }
            case "target": app.SetTarget(arg.Length > 0 ? arg : "system"); break;  // 翻译成: a code, or system
            case "fixes": app.Settings.FixMisheard = arg != "off"; app.Settings.Save(); app.SettingsChanged(); break;
            case "asknames": app.Settings.AskNames = arg != "off"; app.Settings.Save(); app.SettingsChanged(); break;
            case "vocabadd": return new JsonObject { ["result"] = app.Vocabulary.Import(arg.Replace('|', '\n')).ToString() };
            case "vocabremove": app.Vocabulary.Remove(arg); break;
            case "vocabstate":
                return new JsonObject { ["terms"] = new JsonArray(app.Vocabulary.Terms.Select(t => (JsonNode)$"{t.Word} = {string.Join("、", t.Heard)} · {t.Source} · {t.Fixes}").ToArray()) };
            case "fixstate":
                {
                    var (id, _) = FixTarget(app, arg);
                    var lines = app.Store.Get(id)?.Lines.ToList() ?? [];
                    var all = lines.SelectMany(l => l.Fixes ?? []).ToList();
                    return new JsonObject
                    {
                        ["session"] = id, ["on"] = app.Settings.FixMisheard,
                        ["applied"] = all.Count(f => f.Applied), ["asked"] = all.Count(f => f.Ask == true), ["off"] = all.Count(f => f.Off == true),
                        ["asking"] = app.Fixes.Asking(id) is { } ask ? $"{ask.Fix.From}→{ask.Fix.To}" : null,
                        ["toast"] = app.Fixes.Toast?.Text, ["canUndo"] = app.Fixes.CanUndo,
                        ["lines"] = new JsonArray(lines.Where(l => l.Fixes is not null).Select(l => (JsonNode)
                            $"{l.Id} [{string.Join(", ", l.Fixes!.Select(f => $"{f.From}→{f.To}{(f.Ask == true ? "?" : f.Off == true ? "✗" : f.User == true ? "✓" : "")}"))}] {l.Shown} | {l.Dst}").ToArray()),
                    };
                }
            case "fixanswer":   // fixanswer yes|no [@id]
                {
                    var (id, rest) = FixTarget(app, arg);
                    if ((app.Fixes.Asking(id)?.Fix ?? app.Fixes.Pending(id).Select(p => p.Fix).FirstOrDefault()) is { } f) app.Fixes.Answer(f, rest == "yes", id);
                    break;
                }
            case "fixlater": { var (id, _) = FixTarget(app, arg); if (app.Fixes.Asking(id) is { } ask) app.Fixes.Later(ask.Fix, id); break; }
            case "fixrevert":   // fixrevert <line id> [@id]: the line's first applied fix
                {
                    var (id, lineId) = FixTarget(app, arg);
                    if (app.Store.Get(id)?.Lines.FirstOrDefault(l => l.Id == lineId)?.Fixes?.FirstOrDefault(f => f.Applied) is { } f) app.Fixes.Revert(f, lineId, id);
                    break;
                }
            case "fixedit":     // fixedit <line id>=<new text>[|one][|keep0] [@id]
                {
                    var (id, rest) = FixTarget(app, arg);
                    var p = rest.Split('=', 2);
                    if (p.Length < 2) break;
                    var opts = p[1].Split('|');
                    return new JsonObject { ["changed"] = app.Fixes.Edit(p[0], id, opts[0], everywhere: !opts.Contains("one"), remember: !opts.Contains("keep0")) };
                }
            case "fixundo": app.Fixes.Undo(); break;
            case "fixeditor": { var (id, lineId) = FixTarget(app, arg); app.DebugEditLine(id, lineId); break; }  // fixeditor <line> [@id]
            case "vocabpaste": app.DebugPaste(arg); break;  // vocabpaste <line|line…>: 粘贴导入, filled in, not imported
            case "state": break;
            default: return new JsonObject { ["error"] = $"unknown command {parts[0]}" };
        }
        return app.State();
    }

    /// The meeting a fix command acts on ("… @<id>", else the one being listened to, else the
    /// newest), and the rest of its argument.
    static (string Id, string Arg) FixTarget(Controller app, string arg)
    {
        var at = arg.LastIndexOf(" @", StringComparison.Ordinal);
        if (arg.StartsWith('@')) return (arg[1..].Trim(), "");
        if (at >= 0) return (arg[(at + 2)..].Trim(), arg[..at].Trim());
        return (app.Listen.SessionId ?? app.Store.All().FirstOrDefault()?.Id ?? "", arg);
    }

    /// Sends one command to the running app (a second launch uses it to bring records forward).
    public static string? Send(string command)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut);
            client.Connect(2000);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            using var reader = new StreamReader(client);
            writer.WriteLine(command);
            return reader.ReadLine();
        }
        catch { return null; }
    }
}
