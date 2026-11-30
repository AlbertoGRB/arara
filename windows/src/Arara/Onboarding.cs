using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using static Arara.Strings;

namespace Arara.App;

/// First run, as the Mac's setup window without Windows' title bar: the logo and a bar per step
/// along the top, a big heading with one grey line, the task in white cards, Back / Continue at the
/// bottom. Windows needs no permission for system audio and listening needs an AI key (recognition
/// is Ming's, or another service's hear model behind 用不了 Ling？), so: 接 Ling → 听声音 → 看效果 →
/// 同声传译, then where the tray icon lives.
sealed class Onboarding : Window
{
    readonly Controller app;
    readonly ContentControl stepper = new(), page = new(), footer = new();
    int step;
    const int Steps = 4;
    SystemAudioTap? tap;
    readonly DispatcherTimer meter = new() { Interval = TimeSpan.FromMilliseconds(80) };
    readonly double[] levels = new double[9];
    double level, peak;
    bool autoStart = true, playing;
    // 同声传译 is on while its step is showing (so 右 Ctrl can be tried); this is what it was before.
    bool? speakBefore;
    // Step 1: the key field and what we know about it
    readonly PasswordBox keyBox = new() { FontSize = 14, MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center };
    readonly TextBox keyText = new() { FontSize = 14, MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    readonly ContentControl keyStatus = new();
    bool checking;
    // A pasted key's prefix said something (a management key, another service's): that stays until the next paste.
    bool hinting;

    /// Opened by the installer: step 1 says so, and 开机时启动Arara shows what the installer set.
    readonly bool installed;
    /// The first page after installing carries 已装好: the installer's window becomes this one.
    readonly int badgeStep;
    readonly ScrollViewer scroller;

    public Onboarding(Controller app, bool installed = false)
    {
        this.app = app;
        this.installed = installed;
        if (installed) autoStart = AutoStart.Enabled;
        Title = L("设置Arara");
        Width = 860; Height = 640; ResizeMode = ResizeMode.CanMinimize;
        Background = Palette.Page; FontFamily = Palette.Font; Icon = AppIcon.Image;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var dock = new DockPanel();
        DockPanel.SetDock(stepper, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        // The page scrolls if it must (a failed check's reason and proxy hint under the key).
        dock.Children.Add(stepper); dock.Children.Add(footer);
        dock.Children.Add(scroller = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = Ui.Frameless(this, dock, resizable: false, captionHeight: 24);
        meter.Tick += (_, _) => { if (step == 1) Meter(); };
        app.Speak.Changed += SpeakChanged;
        app.Ling.Changed += LingChanged;
        app.Services.Changed += ServicesChanged;
        Closed += (_, _) => { StopTap(); app.Speak.Changed -= SpeakChanged; app.Ling.Changed -= LingChanged; app.Services.Changed -= ServicesChanged; LeaveSpeak(keep: false); };
        System.Windows.Automation.AutomationProperties.SetName(keyBox, L("API key"));
        System.Windows.Automation.AutomationProperties.SetName(keyText, L("API key"));
        keyBox.PasswordChanged += (_, _) => { if (keyText.Text != keyBox.Password) keyText.Text = keyBox.Password; };
        keyText.TextChanged += (_, _) => { if (keyBox.Password != keyText.Text) keyBox.Password = keyText.Text; };
        step = app.Ling.HasKey ? 1 : 0;
        badgeStep = installed ? step : -1;
        Render();
    }

    /// Dev: open on a given step (araractl show onboarding <n>).
    public Onboarding At(int to) { Go(to); return this; }

    void Go(int to)
    {
        StopTap();
        if (step == 3 && to != 3) LeaveSpeak(keep: to > 3 && Endpoints.Cable() is not null);
        if (to > Steps)
        {
            AutoStart.Enabled = autoStart;
            app.Settings.Onboarded = true; app.Settings.Save();
            Close();
            app.ShowFlyout();
            return;
        }
        // Spec 020: the keys page is long; the next step starts at its top.
        if (Math.Max(0, to) != step) scroller.ScrollToTop();
        step = Math.Max(0, to);
        if (step == 3 && speakBefore is null) { speakBefore = app.Settings.Speak; app.Settings.Speak = true; }
        Render();
    }

    /// Leaving 同声传译: keep it on (继续, with the virtual mic in), or put back what it was.
    void LeaveSpeak(bool keep)
    {
        if (speakBefore is not { } before) return;
        app.Settings.Speak = keep || before;
        app.Settings.Save();
        speakBefore = null;
    }

    // The service the key page was last shown for: another one's status and key don't carry over.
    string? shownProvider;

    void Render()
    {
        if (shownProvider != app.Settings.AiProvider) { shownProvider = app.Settings.AiProvider; keyBox.Clear(); keyStatus.Content = null; hinting = false; }
        stepper.Content = Stepper();
        page.Content = step switch { 0 => Other ? OtherStep() : KeysStep(), 1 => AudioStep(), 2 => SampleStep(), 3 => SpeakStep(), _ => DoneStep() };
        footer.Content = Footer();
    }

    // The Mac's setup layout (Onboarding.swift): the logo and a bar per step along the top. The last
    // page isn't a step: the logo alone.
    FrameworkElement Stepper()
    {
        var grid = new Grid { Margin = new Thickness(64, 36, 64, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logo = AppIcon.Small(34);
        logo.Margin = new Thickness(0, 0, 14, 0); logo.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(logo);
        if (step >= Steps) return grid;
        string[] names = [Other ? L("接 AI 服务") : "Chaves e tema", L("听声音"), L("看效果"), L("同声传译")];
        for (int i = 0; i < names.Length; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < names.Length; i++)
        {
            var bar = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = i <= step ? Palette.Primary : Palette.Line };
            var name = Ui.Text(names[i], 13, i == step ? Palette.Ink : Palette.Secondary, wrap: false);
            name.Margin = new Thickness(0, 9, 0, 0);
            var col = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 6, 8, 0, 0), Children = { bar, name } };
            Grid.SetColumn(col, i + 1);
            grid.Children.Add(col);
        }
        return grid;
    }

    FrameworkElement Page(string title, string text, params UIElement[] body) => AsidePage(title, text, null, body);

    /// A page with something beside its title, at the right (the keys' theme choice).
    FrameworkElement AsidePage(string title, string text, FrameworkElement? aside, params UIElement[] body)
    {
        var s = new StackPanel { Margin = new Thickness(64, 30, 64, 0) };
        if (step == badgeStep)
        {
            var note = Ui.Row(10, Ui.Badge(L("已装好"), Palette.SuccessPale, Palette.Success),
                Ui.Text(L("开始菜单里有Arara了，安装包可以删掉"), 12, Palette.Secondary, wrap: false));
            note.Margin = new Thickness(0, 0, 0, 14);
            s.Children.Add(note);
        }
        var heading = Ui.Text(title, 30, Palette.Ink, FontWeights.Bold);
        if (aside is null) s.Children.Add(heading);
        else
        {
            var top = new DockPanel();
            DockPanel.SetDock(aside, Dock.Right);
            aside.VerticalAlignment = VerticalAlignment.Bottom;
            top.Children.Add(aside); top.Children.Add(heading);
            s.Children.Add(top);
        }
        var p = Ui.Text(text, 14, Palette.Secondary);
        p.Margin = new Thickness(0, 8, 0, 0); p.LineHeight = 22;
        s.Children.Add(p);
        var head = s.Children.Count;
        foreach (var b in body) { if (b is FrameworkElement f) f.Margin = new Thickness(f.Margin.Left, f.Margin.Top + (s.Children.Count == head ? 24 : 16), f.Margin.Right, f.Margin.Bottom); s.Children.Add(b); }
        return s;
    }

    /// The Mac's white step card: 18-point corners, no line on the grey ground.
    static Border StepCard(UIElement child, Thickness? padding = null) => new()
    {
        Background = Palette.Surface, CornerRadius = new CornerRadius(18),
        Padding = padding ?? new Thickness(22, 20, 22, 20), Child = child,
    };

    /// Two cards side by side, the first wider.
    static Grid Columns(UIElement main, UIElement side, double sideWidth = 236)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(sideWidth) });
        Grid.SetColumn(side, 2);
        g.Children.Add(main); g.Children.Add(side);
        return g;
    }

    /// The lead of a numbered row: a grey disc with the number, or a green-tinted tick once it's done.
    static FrameworkElement Disc(int n, bool done = false)
    {
        var disc = new Grid { Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) };
        disc.Children.Add(new Ellipse { Fill = done ? Palette.SuccessPale : Palette.Mica });
        if (done) disc.Children.Add(Ui.Icon(Icons.Check, 14, Palette.Success, stroke: 1.8));
        else { var num = Ui.Text($"{n}", 13, Palette.Ink, wrap: false); num.HorizontalAlignment = HorizontalAlignment.Center; num.VerticalAlignment = VerticalAlignment.Center; disc.Children.Add(num); }
        return disc;
    }

    /// A numbered row in a step card: the disc, a line in ink, a grey line, and maybe a control.
    static FrameworkElement Numbered(FrameworkElement lead, string title, string? detail, UIElement? right = null, UIElement? below = null)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(title, 16, Palette.Ink));
        if (detail is not null) { var d = Ui.Text(detail, 13, Palette.Secondary); d.Margin = new Thickness(0, 3, 0, 0); text.Children.Add(d); }
        if (below is FrameworkElement b) { b.Margin = new Thickness(0, 14, 0, 0); text.Children.Add(b); }
        var dock = new DockPanel();
        DockPanel.SetDock(lead, Dock.Left);
        dock.Children.Add(lead);
        if (right is FrameworkElement r) { DockPanel.SetDock(r, Dock.Right); r.VerticalAlignment = below is null ? VerticalAlignment.Center : VerticalAlignment.Top; r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(16, 0, 0, 0); dock.Children.Add(r); }
        dock.Children.Add(text);
        return dock;
    }

    static FrameworkElement Divider(double gap = 20) => new Border { Height = 1, Background = Palette.Line, Margin = new Thickness(0, gap, 0, gap) };

    static FrameworkElement Tick(string text) => Ui.Row(6, Ui.Icon(Icons.Check, 14, Palette.Success, stroke: 1.8), Ui.Text(text, 14, Palette.Success, wrap: false));

    FrameworkElement Footer()
    {
        var back = Ui.Button(L("上一步"), () => Go(step - 1), Ui.Kind.Subtle, height: 44);
        back.MinWidth = 0; back.HorizontalAlignment = HorizontalAlignment.Left; back.Padding = new Thickness(0);
        ((TextBlock)((StackPanel)back.Content).Children[0]).Foreground = Palette.Secondary;
        UIElement left = back;
        if (step == 0 && Other)
        {
            // Spec 020: back to the page with every key.
            var keys = Ui.LinkText("‹ Voltar às chaves", () => Switch(KeyPlan.Hearers.FirstOrDefault(id => app.Services.For(id).HasKey) ?? KeyPlan.Hearers[0]));
            keys.Foreground = Palette.Secondary;
            left = Ui.Row(16, keys, Ui.Row(8, Ui.Icon(Icons.Lock, 14, Palette.Secondary), Ui.Text(LF("仅保存在本机当前账户下，仅发送至 %@", app.Ling.Config.Name), 13, Palette.Secondary, wrap: false)));
        }
        else if (step == 0)
        {
            // A grey link: OpenRouter and ZenMux stay one click away.
            var other = Ui.LinkText("Usar OpenRouter ou ZenMux", () => Switch("openrouter"));
            other.Foreground = Palette.Secondary;
            left = Ui.Row(16, Ui.Row(8, Ui.Icon(Icons.Lock, 14, Palette.Secondary), Ui.Text("Guardadas só neste PC; cada uma vai só para o seu serviço", 13, Palette.Secondary, wrap: false)), other);
        }
        var next = step switch
        {
            0 when !Other => KeysNext(),
            0 => Ui.Button(L("继续"), () => _ = SaveKey(), Ui.Kind.Primary, Icons.Arrow, height: 44, iconAfter: true),
            1 => Ui.Button(L("继续"), () => Go(2), peak >= 0.01 ? Ui.Kind.Primary : Ui.Kind.Standard, Icons.Arrow, height: 44, iconAfter: true),
            < Steps => Ui.Button(L("继续"), () => Go(step + 1), Ui.Kind.Primary, Icons.Arrow, height: 44, iconAfter: true),
            _ => Ui.Button(L("开始用"), () => Go(Steps + 1), Ui.Kind.Primary, height: 44),
        };
        next.MinWidth = 108; next.HorizontalAlignment = HorizontalAlignment.Right;
        next.IsEnabled = !checking;
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        if (step == 3)
        {
            var later = Ui.Button(L("以后再说"), () => { LeaveSpeak(keep: false); speakBefore = null; step = 4; Render(); }, height: 44);
            later.Margin = new Thickness(0, 0, 12, 0); later.MinWidth = 100; later.Background = Palette.Selected;
            right.Children.Add(later);
        }
        right.Children.Add(next);
        var row = Ui.Spread(left, right);
        row.Margin = new Thickness(64, 16, 64, 36);
        return row;
    }

    // MARK: 1 · Every key and the theme (spec 020)

    /// What each service does here, in the page's words.
    static string Role(string id) => id switch
    {
        "openai" => "Ouve a chamada, sugere respostas e fala a tradução. Só ela já basta.",
        "ling" => "Também ouve e sugere: fica de reserva da OpenAI e guarda a sua própria voz.",
        "elevenlabs" => "A voz da tradução, mais natural.",
        "deepseek" => "Reserva das sugestões. Servidores na China.",
        _ => "Reserva das sugestões.",
    };

    // Each service's field, row and what was last said under it, kept across renders: a check
    // finishing redraws only the rows that changed, so a field being typed in keeps its focus.
    readonly Dictionary<string, PasswordBox> boxes = [];
    readonly Dictionary<string, ContentControl> rows = [];
    readonly Dictionary<string, string> drawn = [];
    readonly Dictionary<string, string> notes = [];
    readonly HashSet<string> changing = [];
    readonly ContentControl plan = new();

    FrameworkElement KeysStep()
    {
        var list = new StackPanel();
        foreach (var id in KeyPlan.Offered)
        {
            if (list.Children.Count > 0) list.Children.Add(Divider(12));
            if (!rows.TryGetValue(id, out var host)) rows[id] = host = new ContentControl();
            Detach(host);
            drawn.Remove(id);
            list.Children.Add(host);
            // A key saved before (Configurações, an earlier run) is checked again here.
            if (app.Services.For(id) is { HasKey: true, Health: { At: null, IsRunning: false } } c) _ = c.Check();
        }
        Detach(plan);
        plan.Margin = new Thickness(0);
        RefreshKeys();
        var theme = Ui.Stack(6, Ui.Text("Tema", 12, Palette.Secondary, wrap: false),
            Ui.Segmented([(ThemeChoice.System, "Igual ao Windows"), (ThemeChoice.Light, "Claro"), (ThemeChoice.Dark, "Escuro")], ThemeChoice.Parse(app.Settings.Theme), v => { app.SetTheme(v); Render(); }));
        return AsidePage("Suas chaves de IA", "Cole as chaves que você tem: cada uma é verificada na hora. Para ouvir a chamada basta a da OpenAI (ou a do Ling); as outras são opcionais e também entram depois, em Configurações.",
            theme, StepCard(list, new Thickness(22, 16, 22, 16)), plan);
    }

    /// The services whose key passed its check (busy, or a server error that fixes itself, too):
    /// the plan is built from these.
    HashSet<string> Verified() =>
        KeyPlan.Offered.Append(app.Settings.AiProvider).Distinct()
            .Where(id => app.Services.For(id) is { HasKey: true, Health: { At: not null, IsRunning: false } h } && (h.Failure is null || !h.NeedsUser))
            .ToHashSet();

    void ServicesChanged() => Dispatcher.BeginInvoke(() => { if (step >= Steps) page.Content = DoneStep(); else RefreshKeys(); });

    /// The rows whose state changed, the plan and Continuar.
    void RefreshKeys()
    {
        if (step != 0 || Other) return;
        foreach (var id in KeyPlan.Offered)
        {
            if (!rows.TryGetValue(id, out var host)) continue;
            var c = app.Services.For(id);
            var h = c.Health;
            var state = $"{c.HasKey}|{c.CurrentKey()?.Length}|{h.IsRunning}|{h.At}|{h.Failure?.Why}|{h.IsBusy}|{changing.Contains(id)}|{notes.GetValueOrDefault(id)}|{c.AccountVoices.Count}";
            if (drawn.GetValueOrDefault(id) == state) continue;
            drawn[id] = state;
            host.Content = ServiceRow(id);
        }
        var ok = Verified();
        var slots = KeyPlan.Build(ok, KeyPlan.Slots.Of(app.Settings), keep: app.Settings.Onboarded);
        var grid = new Grid();
        var lines = KeyPlan.Lines(slots, ok);
        for (int i = 0; i < lines.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var (function, text) = lines[i];
            var missing = text.StartsWith("falta");
            var cell = Ui.Stack(3, Ui.Text(function, 12, Palette.Secondary, wrap: false), Ui.Text(text, 14, missing ? Palette.Danger : Palette.Ink));
            cell.Margin = new Thickness(i == 0 ? 0 : 16, 0, 0, 0);
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        plan.Content = Gap(StepCard(Ui.Stack(10, Ui.Text("Como fica", 15, Palette.Ink, FontWeights.Bold), grid), new Thickness(22, 16, 22, 18)), 0);
        footer.Content = Footer();
    }

    FrameworkElement ServiceRow(string id)
    {
        var c = app.Services.For(id);
        var p = c.Provider;
        var h = c.Health;
        var key = c.CurrentKey();
        var name = Ui.Text(p.Name, 15, Palette.Ink, Palette.Strong, wrap: false);
        var head = id == KeyPlan.Hearers[0] ? Ui.Row(8, name, Ui.Badge("Recomendada")) : Ui.Row(8, name);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { head, Gap(Ui.Text(Role(id), 13, Palette.Secondary), 2) } };
        var refused = key is not null && h is { IsRunning: false, Failure: not null, NeedsUser: true };
        if (key is not null)
        {
            var masked = AIKey.Masked(key);
            FrameworkElement said = h.IsRunning || h.At is null ? Ui.Text($"{masked} · verificando…", 13, Palette.Secondary)
                : h.Failure is { } f && h.NeedsUser ? Ui.Text($"{masked} · {Connections.Problem(f.Why)}. Cole outra chave ou confira a conta no site.", 13, Palette.Danger)
                : h.Failure is { } passing ? Ui.Text($"{masked} · a chave vale; o serviço {(passing.Why == AICheck.Reason.Busy ? "está ocupado" : "deu erro")} agora e o Arara tenta de novo sozinho", 13, Palette.WarnIcon)
                : Ui.Row(6, Ui.Icon(Icons.Check, 14, Palette.Success, stroke: 1.8), Ui.Text(p.VoiceOnly ? $"{masked} · verificada · {c.AccountVoices.Count} vozes na conta" : $"{masked} · verificada", 13, Palette.Success, wrap: false));
            text.Children.Add(Gap(said, 6));
        }
        if (notes.GetValueOrDefault(id) is { } note) text.Children.Add(Gap(Ui.Text(note, 13, Palette.Secondary), 6));
        FrameworkElement control;
        var site = Ui.IconButton(Icons.OpenExternal, $"Criar a chave no site da {p.Name}", () => Controller.Open(p.Site ?? ""), Palette.Secondary, 34, 16);
        if (key is null || refused || changing.Contains(id))
        {
            var box = KeyBox(id);
            var field = Ui.FieldFrame(box, box);
            field.Width = 168; field.Height = 34;
            var paste = Ui.Button("Colar e verificar", () =>
            {
                try { if (Clipboard.ContainsText()) KeyBox(id).Password = Clipboard.GetText().Trim(); } catch { }
                SaveRowKey(id);
            }, id == KeyPlan.Hearers[0] ? Ui.Kind.Primary : Ui.Kind.Standard, height: 34);
            paste.MinWidth = 0;
            control = Ui.Row(8, field, paste, site);
        }
        else
        {
            var change = Ui.Button("Trocar", () => { changing.Add(id); RefreshKeys(); KeyBox(id).Focus(); }, height: 34);
            control = Ui.Row(8, change, site);
        }
        var dock = new DockPanel();
        DockPanel.SetDock(control, Dock.Right);
        control.VerticalAlignment = VerticalAlignment.Center;
        control.Margin = new Thickness(16, 0, 0, 0);
        dock.Children.Add(control); dock.Children.Add(text);
        return dock;
    }

    /// The field a service's key is pasted into: Ctrl+V or Enter checks it at once.
    PasswordBox KeyBox(string id)
    {
        if (boxes.TryGetValue(id, out var box)) { Detach(box); return box; }
        boxes[id] = box = new PasswordBox();
        Ui.StyleField(box);
        System.Windows.Automation.AutomationProperties.SetName(box, $"Chave da {AIProvider.Find(id)?.Name ?? id}");
        DataObject.AddPastingHandler(box, (_, _) => Dispatcher.BeginInvoke(() => SaveRowKey(id), DispatcherPriority.Background));
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; SaveRowKey(id); } };
        return box;
    }

    /// The key in a row's field: saved in its service's own file and checked. A key that is
    /// clearly another service's goes to that row (or, OpenRouter's and ZenMux's, to their page).
    void SaveRowKey(string id)
    {
        var box = boxes.GetValueOrDefault(id);
        var text = box?.Password.Trim() ?? "";
        if (text.Length == 0) return;
        box!.Clear();
        notes.Remove(id);
        if (AICheck.Owner(text) is { Management: true }) { notes[id] = "Essa é a chave de gerenciamento do ZenMux, que não chama modelos."; RefreshKeys(); return; }
        var owner = KeyPlan.Whose(text) ?? id;
        if (owner != id && !KeyPlan.Offered.Contains(owner))
        {
            Log.Debug($"onboarding: a {owner} key pasted for {id}, its own page");
            app.SwitchService(owner, text);
            Render();
            return;
        }
        if (owner != id) notes[id] = $"Essa chave é da {AIProvider.Find(owner)?.Name} e foi para a linha dela.";
        changing.Remove(owner);
        Log.Debug($"onboarding: key for {owner}");
        app.SaveServiceKey(owner, text);
        RefreshKeys();
    }

    /// Continuar: on once something that hears passed.
    Button KeysNext()
    {
        var ready = KeyPlan.CanListen(Verified(), app.Settings.AiProvider);
        var next = Ui.Button(L("继续"), FinishKeys, ready ? Ui.Kind.Primary : Ui.Kind.Standard, Icons.Arrow, height: 44, iconAfter: true);
        next.IsEnabled = ready;
        next.ToolTip = ready ? null : "Falta verificar a chave da OpenAI ou a do Ling";
        ToolTipService.SetShowOnDisabled(next, true);
        return next;
    }

    /// The functions from the keys that passed, then the sound.
    void FinishKeys()
    {
        app.ApplyKeyPlan(KeyPlan.Build(Verified(), KeyPlan.Slots.Of(app.Settings), keep: app.Settings.Onboarded));
        Go(1);
    }

    // MARK: 1 · 用其他服务 (OnboardingKey.swift › otherEntry)

    /// A gateway hears and writes (OpenRouter, ZenMux, an address of one's own): step 1 asks for
    /// its key instead of the services' keys (spec 020: OpenAI is one of those, at the top).
    bool Other => !KeyPlan.Offered.Contains(app.Settings.AiProvider);
    /// What the page offers; a custom address is set up in 设置 › AI 服务.
    static readonly string[] Others = ["openrouter", "zenmux"];

    void Switch(string provider)
    {
        keyBox.Clear(); keyStatus.Content = null; hinting = false;
        app.SetAIProvider(provider);
        Render();
    }

    FrameworkElement OtherStep()
    {
        var p = app.Ling.Provider;
        var choices = Ui.Segmented(Others.Select(id => (id, AIProvider.Named(id).Name)), Others.Contains(p.Id) ? p.Id : Others[0],
            v => { if (v != app.Settings.AiProvider) Switch(v); });
        UIElement top = choices;
        if (p.Site is { } site)
        {
            var open = Ui.Button(LF("打开 %@", app.Ling.Config.Name), () => Process.Start(new ProcessStartInfo(site) { UseShellExecute = true }), icon: Icons.OpenExternal, height: 36, iconAfter: true);
            open.MinWidth = 0;
            top = Ui.Spread(choices, open);
        }
        if (keyBox.Password.Length == 0 && keyStatus.Content is null) ShowCheck();
        var row = KeyRow(LF("粘贴 %@ 的 key", app.Ling.Config.Name));
        keyStatus.Margin = new Thickness(0, 12, 0, 0);
        row.Margin = new Thickness(0, 18, 0, 0);
        var card = StepCard(new StackPanel { Children = { top, row, keyStatus } });
        return Page(L("用其他服务"), L("听、纪要和翻译都能用，模型已经选好。"), card);
    }

    /// The key field with its reveal button, and 粘贴并检查.
    DockPanel KeyRow(string placeholder)
    {
        var reveal = Ui.IconButton(Icons.Eye, L("显示 key"), () =>
        {
            var show = keyText.Visibility != Visibility.Visible;
            keyText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            keyBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        }, Palette.Secondary, 32, 16);
        Detach(keyBox); Detach(keyText); Detach(keyStatus);
        var hint = Ui.Text(placeholder, 14, Palette.Tertiary, wrap: false);
        hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center;
        void Hint() => hint.Visibility = keyBox.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        keyBox.PasswordChanged += (_, _) => Hint();
        Hint();
        var boxes = new Grid { Children = { keyBox, keyText, hint } };
        var inner = new DockPanel();
        DockPanel.SetDock(reveal, Dock.Right);
        inner.Children.Add(reveal); inner.Children.Add(boxes);
        Ui.StyleField(keyBox); Ui.StyleField(keyText);
        var field = Ui.FieldFrame(inner, keyBox);
        field.Padding = new Thickness(12, 0, 4, 0);
        var paste = Ui.Button(L("粘贴并检查"), () =>
        {
            try { if (Clipboard.ContainsText()) keyText.Text = Clipboard.GetText().Trim(); } catch { }
            _ = SaveKey();
        }, Ui.Kind.Primary, height: 40);
        var row = new DockPanel();
        DockPanel.SetDock(paste, Dock.Right);
        paste.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(paste); row.Children.Add(field);
        return row;
    }

    static FrameworkElement Gap(FrameworkElement e, double top) { e.Margin = new Thickness(0, top, 0, 0); return e; }

    static void Detach(FrameworkElement e) { if (e.Parent is Panel p) p.Children.Remove(e); else if (e.Parent is ContentControl c) c.Content = null; else if (e.Parent is Decorator d) d.Child = null; }

    void Status(bool? ok, string text)
    {
        var color = ok == true ? Palette.Success : ok == false ? Palette.Danger : Palette.Secondary;
        keyStatus.Content = ok == true ? Tick(text) : Ui.Text(text, 13, color);
    }

    async Task SaveKey()
    {
        var text = keyBox.Password.Trim();
        // 继续 is always allowed once a key is in: a failed check stays in 还差几步 and the settings.
        if (text.Length == 0 && app.Ling.HasKey) { FinishKeys(); return; }
        if (!text.StartsWith("sk-")) { Status(false, L("要粘贴 sk- 开头的那串")); return; }
        // The prefix says whose key it is (SettingsView.SaveKey does the same).
        if (AICheck.Owner(text) is { } whose)
        {
            var (owner, management) = whose;
            if (management) { hinting = true; Status(false, L("这是 ZenMux 的管理 key，不能用来调用模型。请粘贴 sk-payg 开头的 key。")); return; }
            if (owner != app.Settings.AiProvider)
            {
                hinting = true;
                var words = Ui.Text(LF("这是 %@ 的 key。", AIProvider.Named(owner).Name), 13, Palette.Danger);
                words.VerticalAlignment = VerticalAlignment.Center;
                keyStatus.Content = Ui.Spread(words, Ui.Button(LF("改用 %@", AIProvider.Named(owner).Name), () =>
                {
                    hinting = false;
                    keyBox.Clear();
                    app.SwitchService(owner, text);
                    Render();
                }, Ui.Kind.Primary, height: 32));
                return;
            }
        }
        hinting = false;
        checking = true; footer.Content = Footer();
        Status(null, L("正在检查…"));
        app.Key.Save(text);
        keyBox.Clear();
        app.Ling.KeyChanged();
        await app.Ling.Check();
        checking = false; footer.Content = Footer();
        ShowCheck();
        if (app.Ling.Health.Passed) { await Task.Delay(600); if (step == 0) FinishKeys(); }
    }

    /// What the last check found, under the key: a tick when it passed (busy too), else where it
    /// broke and the one thing that fixes it, as in the settings.
    void ShowCheck()
    {
        var ling = app.Ling;
        var h = ling.Health;
        if (!ling.HasKey || hinting) return;
        if (h.IsRunning) Status(null, L("正在检查…"));
        else if (h.Passed) Status(true, AIKey.Masked(ling.CurrentKey() ?? "") + " · " + (h.IsBusy ? LF("%@ 现在很忙，key 没问题。开会时会自动重试。", ling.ServiceName) : L("已连接，可以用了")));
        else if (h.At is null) keyStatus.Content = null;
        else keyStatus.Content = AICheckView.Steps(app, () => { keyBox.Clear(); keyStatus.Content = null; keyBox.Focus(); }, recheckInStep: true, compact: true);
    }

    /// A check finished or a meeting request reported back while the key page is open.
    void LingChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (step >= Steps) { page.Content = DoneStep(); return; }
        if (step != 0) return;
        if (!Other) RefreshKeys();
        else if (!checking && keyBox.Password.Length == 0) ShowCheck();
    });

    // MARK: 2 · System audio

    readonly ContentControl meterHost = new(), heardHost = new();

    FrameworkElement AudioStep()
    {
        if (tap is null)
        {
            tap = new SystemAudioTap();
            tap.Samples += Heard;
            tap.Start();
            meter.Start();
        }
        Detach(meterHost); Detach(heardHost);
        heardHost.Tag = null;
        Meter();
        var tile = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Background = Palette.AccentPale, Margin = new Thickness(0, 0, 16, 0), Child = Ui.Icon(Icons.Speaker, 20, Palette.AccentText) };
        var status = Ui.Row(18, meterHost, heardHost);
        var device = AudioDevice.DefaultName() ?? L("默认扬声器");
        var test = Ui.Button(testing ? L("正在播放…") : L("放一段测试声音"), () => _ = PlayTest(), Ui.Kind.Accent, Icons.Play, 36, iconFill: true);
        test.IsEnabled = !testing;
        var card = StepCard(new StackPanel
        {
            Children =
            {
                Numbered(tile, L("电脑播放的声音"), LF("%@ · 只听声音，不录屏幕", device), status),
                Divider(16),
                Ui.Spread(Ui.Stack(2, Ui.Text(L("没有声音在放？"), 14, Palette.Ink, wrap: false), Ui.Helper(L("放 3 秒测试声音，从默认扬声器出来"))), test),
            },
        });
        // The two sounds side by side: people try speaking first, but this step hears the PC.
        var sources = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        sources.ColumnDefinitions.Add(new ColumnDefinition());
        sources.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        sources.ColumnDefinitions.Add(new ColumnDefinition());
        var theirs = Source(L("对方的声音"), Ui.Badge(L("这一步")), [L("会议软件"), L("扬声器"), L("Arara：字幕和纪要")], on: true);
        var yours = Source(L("你的声音 · 麦克风"), Ui.Badge(L("第 4 步再用"), Palette.Mica, Palette.Secondary), [L("麦克风"), L("同声传译"), L("对方听到译文")], on: false);
        Grid.SetColumn(yours, 2);
        sources.Children.Add(theirs); sources.Children.Add(yours);
        return Page(L("让Arara听到电脑里的声音"), L("会议里对方说的话从电脑扬声器放出来，字幕和纪要都从这里来。Windows 上不用授权。"), card, sources);
    }

    /// One of the two sounds: where it goes, outlined in ink when it is this step's.
    static FrameworkElement Source(string title, FrameworkElement badge, string[] flow, bool on)
    {
        var path = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        for (int i = 0; i < flow.Length; i++)
        {
            var last = on && i == flow.Length - 1;
            path.Children.Add(new Border { Background = last ? Palette.Primary : Palette.Mica, CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(0, 0, 0, 4), Child = Ui.Text(flow[i], 12, last ? Palette.OnPrimary : Palette.Ink, wrap: false) });
            if (i < flow.Length - 1) path.Children.Add(new TextBlock { Text = "→", FontSize = 12, Foreground = Palette.Secondary, Margin = new Thickness(6, 1, 6, 0) });
        }
        var head = Ui.Row(8, Ui.Text(title, 14, Palette.Ink, Palette.Strong, wrap: false), badge);
        return new Border
        {
            Background = Palette.Surface, CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 12, 16, 10),
            BorderBrush = on ? Palette.Ink : Palette.Line, BorderThickness = new Thickness(on ? 2 : 1),
            Child = new StackPanel { Children = { head, path } },
        };
    }

    void Heard(short[] buf)
    {
        double sum = 0;
        foreach (var s in buf) sum += (double)s * s;
        var rms = buf.Length == 0 ? 0 : Math.Sqrt(sum / buf.Length) / 32768;
        // The loudest buffer since the last bar, not the last one (often a silent fill).
        level = Math.Max(level, rms);
        peak = Math.Max(peak, rms);
    }

    bool testing;

    /// 放一段测试声音: the sample's first seconds through the default speakers. The listening tap
    /// leaves Arara's own sound out, so a second tap that hears only Arara feeds the same bars:
    /// they still move only if Windows really hands the PC's sound over.
    async Task PlayTest()
    {
        if (testing || Bundled.Sample() is not { } wav) return;
        testing = true; Render();
        var self = new SystemAudioTap { OnlySelf = true };
        self.Samples += Heard;
        self.Start();
        var player = new System.Media.SoundPlayer(wav);
        try
        {
            player.Play();
            Log.Debug("onboarding: test sound");
            await Task.Delay(3200);
        }
        catch (Exception e) { Log.Debug($"onboarding: test sound failed {e.GetType().Name}"); }
        finally
        {
            player.Stop();
            await Task.Delay(300);
            self.Stop();
            testing = false;
            if (IsLoaded && step == 1) Render();
        }
    }

    /// A few bars of the last moment's loudness, newest on the right, in the accent once there's sound.
    void Meter()
    {
        // A rolling history of the loudness, eased so a word reads as a rise and fall, not one spike.
        Array.Copy(levels, 1, levels, 0, levels.Length - 1);
        levels[^1] = Math.Max(Loudness(level), levels[^2] * 0.7);
        level = 0;
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Height = 22, VerticalAlignment = VerticalAlignment.Center };
        foreach (var v in levels)
            bars.Children.Add(new Rectangle { Width = 3, Height = 3 + v * 19, RadiusX = 1, RadiusY = 1, Margin = new Thickness(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Bottom, Fill = v > 0.08 ? Palette.Live : Palette.Toggle });
        System.Windows.Automation.AutomationProperties.SetName(bars, L("系统声音"));
        meterHost.Content = bars;
        var heard = peak >= 0.01;
        if (heard && !app.Settings.HeardSystemAudio) { app.Settings.HeardSystemAudio = true; app.Settings.Save(); app.SetupChanged(); }
        if (heardHost.Tag as bool? != heard)
        {
            heardHost.Tag = heard;
            heardHost.Content = heard ? Ui.Row(6, Ui.Icon(Icons.Check, 14, Palette.Ink, stroke: 1.8), Ui.Text(L("已收到声音"), 14, Palette.Ink, wrap: false)) : Ui.Text(L("还没听到声音"), 14, Palette.Secondary, wrap: false);
            footer.Content = Footer();
        }
    }

    /// -50 dBFS (a quiet room) to 0 dBFS on a log scale, so speech sits mid-bar instead of pinning it.
    static double Loudness(double rms) => rms <= 0 ? 0 : Math.Clamp((20 * Math.Log10(rms) + 50) / 50, 0, 1);

    // MARK: 3 · Try it

    FrameworkElement SampleStep()
    {
        var play = Ui.Button(playing ? L("正在播放…") : L("播放示例"), () => _ = PlaySample(), Ui.Kind.Accent, Icons.Play, 40, iconFill: true);
        play.IsEnabled = !playing;
        play.MinWidth = 132;
        var card = StepCard(new StackPanel
        {
            Children =
            {
                Numbered(Disc(1), L("播放示例"), L("一段 9 秒的英文会议"), play),
                Divider(),
                Numbered(Disc(2), L("看右边的纪要窗"), L("字幕和纪要一句句出来；点它不会抢走你正在用的窗口")),
            },
        });
        // Fork: the Mac's line said the window stays out of screen sharing. Arara hides nothing from a
        // capture (spec 001), so that half went.
        return Page(L("看看效果"), "Veja como as legendas e o resumo aparecem. A janela do resumo não tira o foco do app em que você está.", card);
    }

    async Task PlaySample()
    {
        // The notes panel opens along the right edge; keep the wizard's buttons clear of it.
        var area = SystemParameters.WorkArea;
        var room = area.Right - 440 - area.Left;
        Left = Math.Max(area.Left + 8, Math.Min(Left, room - Width));
        playing = true; Render();
        try { await app.PlaySample(); }
        finally
        {
            playing = false;
            if (!app.Settings.SampleSeen) { app.Settings.SampleSeen = true; app.Settings.Save(); app.SetupChanged(); }
            if (IsLoaded) Render();
        }
    }

    // MARK: 4 · Speak into the meeting

    string? cableProgress;

    FrameworkElement SpeakStep()
    {
        var cable = Endpoints.Cable() is not null;
        FrameworkElement cableControl = cable ? Ui.Text(L("已装好"), 14, Palette.Success, wrap: false)
            : cableProgress is { } busy ? Ui.Text(busy, 13, Palette.Secondary, wrap: false)
            : Ui.Button(L("安装"), () => _ = InstallCable(), Ui.Kind.Primary, height: 36);
        var held = app.Speak.State == SpeakEngine.Phase.Recording;
        var key = Ui.Keycap(PushToTalk.Label, big: true);
        if (held) { key.Background = Palette.AccentPale; key.BorderBrush = Palette.AccentFill; }
        FrameworkElement tried = app.Speak.State switch
        {
            SpeakEngine.Phase.Recording => Ui.Text(L("正在听你说 · 松开发送"), 13, Palette.AccentText),
            SpeakEngine.Phase.Translating => Ui.Text(L("正在翻译…"), 13, Palette.Secondary),
            SpeakEngine.Phase.Speaking => Ui.Text(L("正在说给对方听…"), 13, Palette.Secondary),
            SpeakEngine.Phase.Failed => Ui.Text(app.Speak.Problem ?? L("这句没翻译成 · 没有说出去"), 13, Palette.Danger),
            _ when app.Speak.Heard is { } h => Tick(L("对方已听到") + "：" + h),
            _ => new Border(),
        };
        var card = StepCard(new StackPanel
        {
            Children =
            {
                Numbered(Disc(1, cable), L("装一个虚拟麦克风"), L("VB-Cable，免费，Windows 会问一次是否允许"), cableControl, cable ? SpeakerNote() : null),
                Divider(),
                Numbered(Disc(2), L("会议软件里，麦克风选 CABLE Output"), L("Teams、Zoom、腾讯会议都在“音频设置”里")),
                Divider(),
                Numbered(Disc(3), L("按住说一句试试"), L("松开后约 2 秒，对方就会听到译文"), key, tried is Border ? null : tried),
            },
        });
        return Page(L("线上开会时要说外语吗？"), LF("按住%@说话，线上的人听到翻译后的声音。不需要可以跳过。", PushToTalk.Label), card);
    }

    /// After the install: where the computer's sound plays, so nobody thinks Arara took it.
    FrameworkElement? SpeakerNote() =>
        Endpoints.SpeakerIsCable() ? CableInstaller.SpeakerStrip(this, Render)
        : Endpoints.Default(Endpoints.Flow.Render) is { } d ? Ui.Text(LF("电脑声音照常从 %@ 播放", d.Name), 13, Palette.Secondary) : null;

    void SpeakChanged() => Dispatcher.BeginInvoke(() => { if (step == 3 && IsLoaded) page.Content = SpeakStep(); });

    async Task InstallCable()
    {
        cableProgress = L("正在下载…"); Render();
        var result = await CableInstaller.Install(p => Dispatcher.BeginInvoke(() => { cableProgress = p; Render(); }));
        cableProgress = null;
        Render();
        if (result != CableInstaller.Result.Installed)
            Dialogs.Tell(this, L("虚拟麦克风没装上"), result switch
            {
                CableInstaller.Result.DownloadFailed => L("下载失败，检查网络后再试。"),
                CableInstaller.Result.BadPackage => L("下载到的安装包和预期的不一样，为了安全没有安装。"),
                CableInstaller.Result.Declined => L("需要你在 Windows 的提示里点“是”才能安装。"),
                _ => L("安装没有完成，可以重启电脑后再试。"),
            });
    }

    // MARK: Done · where the icon lives

    /// Text that wraps on the left of a button that keeps its full width (English runs wider).
    static FrameworkElement Beside(FrameworkElement text, FrameworkElement button)
    {
        var d = new DockPanel();
        DockPanel.SetDock(button, Dock.Right);
        button.Margin = new Thickness(12, 0, 0, 0); button.VerticalAlignment = VerticalAlignment.Center;
        text.VerticalAlignment = VerticalAlignment.Center;
        d.Children.Add(button); d.Children.Add(text);
        return d;
    }


    FrameworkElement DoneStep()
    {
        var settings = Ui.Button(L("打开任务栏设置"), () => { try { Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true }); } catch { } }, height: 36);
        settings.MinWidth = 0;
        // Fork: the text over its button. Side by side, the Portuguese button left the text a word wide.
        settings.HorizontalAlignment = HorizontalAlignment.Left;
        var pin = StepCard(new StackPanel
        {
            Children =
            {
                TrayPicture(),
                Gap(Ui.Text(L("拖不动？在任务栏设置里打开“Arara”"), 13, Palette.Body), 16),
                Gap(settings, 10),
            },
        });
        FrameworkElement Key(string what, string keys) => Gap(Ui.Spread(Ui.Text(what, 14, Palette.Ink, wrap: false), Ui.Keycap(keys)), 14);
        var startup = Ui.Check(L("开机时启动Arara"), autoStart, v => autoStart = v);
        startup.Margin = new Thickness(0, 28, 0, 0);
        // Spec 018: the whole manual, with pictures, for everything after the first steps.
        var manual = Ui.LinkText("Abrir o manual do Arara", app.OpenManual);
        manual.Margin = new Thickness(0, 18, 0, 0);
        var keys = StepCard(new StackPanel
        {
            Children =
            {
                Ui.Text(L("在哪儿都能用"), 16, Palette.Ink, FontWeights.Bold),
                Key(L("开始 / 结束听"), Hotkey.Label.Replace('+', ' ')),
                Key(L("按住说话"), PushToTalk.Label),
                startup,
                manual,
            },
        });
        return Page(L("好了，Arara住在任务栏右下角"), L("Windows 会先把新图标收进 ^ 里。拖出来放在时钟旁边，开会时一眼就能看到。"), ConnectionsCard(), Columns(pin, keys, 310));
    }

    /// Spec 020: the 8 connections a call uses, as Configurações › Conexões shows them, two by two.
    FrameworkElement ConnectionsCard()
    {
        var rows = Connections.Build(app.ConnectionFacts());
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < rows.Count; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var r = rows[i];
            var dot = Ui.Dot(SettingsView.StateColor(r.State), 9);
            dot.VerticalAlignment = VerticalAlignment.Top; dot.Margin = new Thickness(0, 6, 10, 0);
            System.Windows.Automation.AutomationProperties.SetName(dot, SettingsView.StateSaid(r.State));
            var detail = Ui.Text(r.Detail, 12, Palette.Secondary, wrap: false);
            detail.ToolTip = r.Detail;
            var cell = new DockPanel { Margin = new Thickness(0, i < 2 ? 0 : 12, 0, 0) };
            DockPanel.SetDock(dot, Dock.Left);
            cell.Children.Add(dot);
            cell.Children.Add(Ui.Stack(1, Ui.Text(r.Title, 14, Palette.Ink, wrap: false), detail));
            Grid.SetRow(cell, i / 2); Grid.SetColumn(cell, i % 2 == 0 ? 0 : 2);
            grid.Children.Add(cell);
        }
        var open = Ui.Button("Ver conexões", () => { app.ShowSettings(); app.SettingsPage("start"); }, height: 32);
        open.MinWidth = 0;
        var head = Ui.Spread(Ui.Text(Connections.Summary(rows), 16, Palette.Ink, FontWeights.Bold, wrap: false), open);
        return StepCard(Ui.Stack(14, head, grid));
    }

    /// The corner of the taskbar: the ^ overflow with Arara in it, and a dashed arrow to beside the clock.
    static FrameworkElement TrayPicture()
    {
        // Spec 020: Windows' own taskbar is dark in the dark theme too.
        var dark = Palette.IsDark;
        SolidColorBrush Rgb(uint light, uint night) { var v = dark ? night : light; return new SolidColorBrush(Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v)); }
        var tile = Rgb(0xFFFFFF, 0x34373E);
        var glyph = Rgb(0xAEB3BF, 0x6B707B);
        var c = new Canvas { Height = 150, ClipToBounds = true };
        var ground = new Border { Width = 412, Height = 150, CornerRadius = new CornerRadius(12), Background = Rgb(0xE1E4EA, 0x2A2D33) };
        c.Children.Add(ground);
        var bar = new Border { Width = 412, Height = 40, CornerRadius = new CornerRadius(0, 0, 12, 12), Background = Rgb(0xEEF0F3, 0x1F2126), BorderBrush = Rgb(0xD3D7DE, 0x3A3E46), BorderThickness = new Thickness(0, 1, 0, 0) };
        Canvas.SetTop(bar, 110); c.Children.Add(bar);
        FrameworkElement Slot(bool ours, bool ring) => new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(7), Background = tile,
            BorderBrush = ring ? Palette.AccentFill : Brushes.Transparent, BorderThickness = new Thickness(ring ? 1.5 : 0),
            Child = ours ? AppIcon.Small(22) : new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = glyph },
        };
        var overflow = new Border
        {
            CornerRadius = new CornerRadius(12), Background = tile, Padding = new Thickness(10, 8, 10, 8),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { Plain(), Gap2(Slot(true, true)), Gap2(Plain()) } },
        };
        FrameworkElement Plain() => new Border { Width = 32, Height = 32, Child = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = glyph } };
        static FrameworkElement Gap2(FrameworkElement e) { e.Margin = new Thickness(8, 0, 0, 0); return e; }
        Canvas.SetLeft(overflow, 176); Canvas.SetTop(overflow, 48); c.Children.Add(overflow);
        var chevron = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(6), Background = tile, Child = Ui.Icon("M6,12 L10,8 L14,12", 12, Palette.Body, stroke: 1.6) };
        Canvas.SetLeft(chevron, 292); Canvas.SetTop(chevron, 116); c.Children.Add(chevron);
        var mine = Slot(true, true);
        Canvas.SetLeft(mine, 326); Canvas.SetTop(mine, 114); c.Children.Add(mine);
        var clock = Ui.Text("14:30", 13, Palette.Ink, wrap: false);
        Canvas.SetLeft(clock, 368); Canvas.SetTop(clock, 121); c.Children.Add(clock);
        var arrow = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M272,72 C312,64 340,70 352,98 M345,92 L352,100 L358,91"), Stroke = Palette.AccentFill, StrokeThickness = 1.6,
            StrokeDashArray = [3, 2.5], StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
        c.Children.Add(arrow);
        var holder = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = new Grid { Width = 412, Height = 150, Children = { c } } } };
        return holder;
    }

    void StopTap()
    {
        meter.Stop();
        tap?.Stop();
        tap = null;
    }
}
