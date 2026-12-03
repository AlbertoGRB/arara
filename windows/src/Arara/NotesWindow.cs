using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static Arara.Strings;

namespace Arara.App;

/// Fork (spec 015): the call window, one window for the whole call. From the top: the call line
/// (011), the time and the buttons, the interview in use (014), the meeting's notices, who speaks
/// now, the suggested answer in sentences, and Resumo / Transcrição (and the job's Roteiro, spec 027)
/// folded along the bottom.
/// `bar`: the subtitle bar instead, shown along the bottom of the screen as well when chosen.
/// Like the Mac's panel it never takes focus (the user keeps typing in their meeting app). It shows
/// in screenshots and screen sharing like any window, and says so: nothing of the call is hidden.
/// Its new texts are Portuguese, not L() keys.
sealed class NotesWindow : Window
{
    readonly Controller app;
    readonly bool bar;
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    // Hosts kept between renders: the clock redraws only its text, and the bodies keep their scroll.
    readonly ContentControl header = new(), job = new(), ending = new(), bars = new(), ask = new(), live = new(), toast = new(), tabs = new(), footer = new();
    readonly ContentControl suggestHead = new(), suggestFoot = new();
    readonly ScrollViewer answerScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 12, 8, 4) };
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 8, 8, 8) };
    /// The folded panel's one line: the last sentence, or where the notes are.
    readonly TextBlock peek = Ui.Text("", 13, Palette.Secondary, wrap: false);
    string tab = "transcript";
    /// Resumo / Transcrição open (spec 015: folded by default) and the suggestion's technical line.
    bool open, details;
    /// Spec 027: the roadmap's topic opened by a click, by its title; "" when one was closed by a
    /// click; null follows the question. `focusSeen`: the question's topic the last render showed.
    string? opened, focusSeen, panelSeen;
    /// The roadmap scrolls to the question's topic when that topic changes or the tab opens.
    bool jumpToFocus;
    Border? focusCard;
    bool renderQueued, placedSubtitles;
    // Rebuilt only when what they show changes, so a click never lands on a button that a
    // re-render just replaced; the clock, the call line and the countdown are text updated in place.
    string? headerKey, tabsKey, barsKey, jobKey, endingKey, askKey, toastKey, headKey, answerKey, footKey;
    readonly TextBlock clockText = Ui.Text("", 15, Palette.Ink, FontWeights.Bold, wrap: false), dueText = Ui.Text("", 12, Palette.Tertiary, wrap: false);
    /// Fork (011): the call line, a coloured strip along the top and its words in the header.
    readonly Border callBar = new() { Height = 4, Background = Palette.Line };
    readonly TextBlock callText = Ui.Text("", 13, Palette.Secondary, wrap: false);

    public NotesWindow(Controller app, bool bar = false)
    {
        this.app = app;
        this.bar = bar;
        // Transparent, so it can have the Mac's 16-point corners (Windows' own frame stops at 8). WPF
        // redraws such a window in software, so nothing here animates: the clock is the one redraw a
        // second, and the shadow is plain rings (Ui.Floating), not a blur.
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = bar ? ResizeMode.NoResize : ResizeMode.CanResizeWithGrip;
        FontFamily = Palette.Font;
        Title = bar ? "Barra de legendas" : "Janela da chamada";
        SourceInitialized += (_, _) => Native.MakeNonActivating(this);
        // Drag from anywhere that isn't a control (buttons and links mark the press handled).
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        clock.Tick += (_, _) => { Tick(); Pulse(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) clock.Start(); else clock.Stop(); };
        // The subtitle bar fits its text and grows upward, so its bottom edge stays put.
        SizeChanged += (_, e) =>
        {
            if (!Subtitles || !e.HeightChanged) return;
            if (e.PreviousSize.Height <= 0 || !placedSubtitles) { Top = SystemParameters.WorkArea.Bottom - e.NewSize.Height - 16 + Ui.ShadowRoom; placedSubtitles = true; }
            else Top -= e.NewSize.Height - e.PreviousSize.Height;
        };
        callText.TextTrimming = TextTrimming.CharacterEllipsis;
        peek.TextTrimming = TextTrimming.CharacterEllipsis;
        clockText.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        Content = bar ? SubtitleFrame() : PanelFrame();
        Place();
        Render();
    }

    bool Subtitles => bar;

    /// The call window along the edge and as wide as Configurações says (spec 027: the right one by
    /// default), the subtitle bar along the bottom, on the primary work area.
    public void Place()
    {
        var area = SystemParameters.WorkArea;
        if (Subtitles)
        {
            SizeToContent = SizeToContent.Height; MinHeight = 80; MinWidth = 480;
            Width = Math.Min(900, area.Width - 48) + 2 * Ui.ShadowRoom;
            Left = area.Left + (area.Width - Width) / 2; Top = area.Bottom - Math.Max(ActualHeight, MinHeight) - 16 + Ui.ShadowRoom;
            placedSubtitles = ActualHeight > 0;
        }
        else
        {
            SizeToContent = SizeToContent.Manual; MinHeight = 480; MinWidth = CallWindowLayout.MinWidth;
            var box = CallWindowLayout.Place(area.Left, area.Top, area.Width, area.Height, app.Settings.CallSide, app.Settings.CallWidth, Ui.ShadowRoom);
            Width = box.Width; Height = box.Height; Left = box.Left; Top = box.Top;
        }
    }

    /// Changes come from engine threads: coalesce them into one render on the UI thread.
    public void Refresh()
    {
        if (renderQueued) return;
        renderQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { renderQueued = false; Render(); });
    }

    /// Dev pipe and the folded panel's link: "transcript", "notes" or "prep" (the roadmap, spec 027)
    /// opens that tab, "closed" folds.
    public void SetPanel(string how)
    {
        if (how is "transcript" or "notes" or "prep") { tab = how; open = true; }
        else open = false;
        Render();
    }

    public void SetDetails(bool on) { details = on; Render(); }

    public string PanelState => open ? tab : "closed";

    /// Fork (011): the call line, each tick while listening: green, yellow or red, and its words
    /// without the clock (the header has the time).
    public void ShowLine(LiveStatus.Line l)
    {
        if (bar) return;
        var color = SettingsView.StateColor(l.State);
        if (callBar.Background != color) callBar.Background = color;
        var text = CallWindowText.CallLabel(l.Text);
        if (callText.Text == text) return;
        callText.Text = text;
        callText.Visibility = Visibility.Visible;
        callText.ToolTip = l.Text;
        callText.Foreground = l.State switch { Connections.State.Ok => Palette.Success, Connections.State.Warn => Palette.WarnIcon, _ => Palette.Danger };
        System.Windows.Automation.AutomationProperties.SetName(callText, $"{SettingsView.StateSaid(l.State)}: {l.Text}");
    }

    void Collapse()
    {
        Hide();
        app.CollapsedWhileListening();
    }

    void Tick()
    {
        var session = app.Listen.SessionId is { } id ? app.Store.Get(id) : null;
        clockText.Text = app.Listen.Listening && session is not null ? Languages.Clock((DateTimeOffset.Now - session.StartedAt).TotalSeconds) : "";
        dueText.Text = Due() ?? "";
        if (app.Ending is { } p)
        {
            endingDetail.Text = LF("%lld 秒后结束会议并整理纪要", Controller.EndingLeft(p));
            endingNotice.Text = $"{app.EndingTitle(p)} · {LF("%lld 秒后结束", Controller.EndingLeft(p))}";
        }
    }

    readonly TextBlock endingDetail = Ui.Text("", 12, Palette.Secondary);
    readonly TextBlock endingNotice = Ui.Text("", 13, Brushes.White, FontWeights.SemiBold, wrap: false);

    /// 已经 10 分钟没人说话 · 60 秒后结束 (MeetingEndingStrip): what will happen, and 继续记录 / 现在结束.
    /// The window never takes focus, so a click lands on the buttons at once.
    FrameworkElement EndingStrip()
    {
        if (!app.Listen.Listening) return new Border();
        if (app.ConfirmingEnd) return ConfirmEnd();
        if (app.Ending is not { } p)
        {
            return new Border();
        }
        Detach(endingDetail);
        var buttons = Ui.Row(8, Ui.Button(L("继续记录"), app.KeepRecording, Ui.Kind.Primary, height: 32),
                             Ui.Button(L("现在结束"), () => _ = app.StopListening(), height: 32));
        var stack = Ui.Stack(3, Ui.Text(app.EndingTitle(p), 14, Palette.Ink, FontWeights.Bold), endingDetail);
        buttons.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(buttons);
        Tick();
        return new Border { Background = Palette.AccentPale, CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Margin = new Thickness(14, 0, 14, 10), Child = stack };
    }

    /// 结束这场会议？ (NotesWindow.swift › meetingBar): below the header, away from the 结束 button,
    /// so a double click can't confirm it; no timeout, so it never vanishes under the pointer.
    FrameworkElement ConfirmEnd()
    {
        var stack = Ui.Stack(3, Ui.Text(L("结束这场会议？"), 14, Palette.Ink, FontWeights.Bold), Ui.Text(ConfirmEndDetail(), 12, Palette.Secondary));
        var buttons = Ui.Row(8, Ui.Button(L("继续记录"), app.CancelStop, height: 32),
                             Ui.Button(L("结束会议"), () => _ = app.StopListening(), Ui.Kind.Primary, height: 32));
        buttons.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(buttons);
        return new Border { Background = Palette.AccentPale, CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Margin = new Thickness(14, 0, 14, 10), Child = stack };
    }

    string ConfirmEndDetail()
    {
        var s = app.Listen.SessionId is { } id ? app.Store.Get(id) : null;
        return LF("已记录 %@ · %lld 句。结束后停止收听，并整理一份完整版纪要。",
                  Languages.Clock(s is null ? 0 : (DateTimeOffset.Now - s.StartedAt).TotalSeconds), s?.Lines.Count ?? 0);
    }

    static void Detach(FrameworkElement e) { if (e.Parent is Panel p) p.Children.Remove(e); }

    void Render()
    {
        var key = $"{app.Listen.Listening}|{app.MicOn}";
        if (key != headerKey) { headerKey = key; header.Content = Header(); }
        Tick();
        if (Subtitles) { live.Content = SubtitleLine(); return; }
        if (!app.Listen.Listening) { callBar.Background = Palette.Line; callText.Text = ""; }
        callText.Visibility = callText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Spec 027: the roadmap of the interview in use, and the topic of the last question.
        IReadOnlyList<RoadTopic> road = app.ActivePrep is { } prep ? PrepWork.Roadmap(prep) : [];
        var focus = road.Count > 0 && app.Suggest.Current is { } last ? PrepWork.Focus(road, last.Heard, last.QuestionPt) : -1;
        var focusTitle = focus >= 0 ? road[focus].Title : null;
        // A new question's topic opens by itself, whatever was clicked before.
        if (focusTitle != focusSeen) { focusSeen = focusTitle; opened = null; jumpToFocus = true; }
        if (road.Count == 0 && tab == "prep") tab = "transcript";
        var jk = $"{app.ActivePrep?.Name}|{focusTitle}";
        if (jk != jobKey) { jobKey = jk; job.Content = JobChip(app.ActivePrep?.Name, focusTitle); }
        var ek = !app.Listen.Listening ? null : app.ConfirmingEnd ? "confirm" : app.Ending is { } p ? p.Reason.ToString() : null;
        if (ek != endingKey) { endingKey = ek; ending.Content = EndingStrip(); }
        var bk = $"{app.Listen.Problem}|{app.Listen.ProblemStatus}|{(app.Listen.Listening && app.Notes.Status is NotesEngine.State.Failed or NotesEngine.State.RateLimited or NotesEngine.State.Unreachable or NotesEngine.State.Updating ? app.Notes.Status : null)}|{app.Ling.Health.Failure?.Why}|{app.Settings.AiProvider}|{app.CanSwitchToLing}|{app.Translator.GoogleOff && app.Translator.SentencesUntranslated}";
        if (bk != barsKey) { barsKey = bk; bars.Content = Bars(); }
        var asking = app.Listen.SessionId is { } aid ? app.Fixes.Asking(aid) : null;
        var ak = asking is { } a0 ? $"{a0.Line.Id}|{a0.Fix}|{a0.Of}" : null;
        if (ak != askKey) { askKey = ak; ask.Content = AskCard(asking); }
        var tk = app.Fixes.Toast is { } t0 ? $"{t0.Id}|{app.Fixes.CanUndo}" : null;
        if (tk != toastKey) { toastKey = tk; toast.Content = FixViews.Toast(app.Fixes); }
        live.Content = LiveCard();
        RenderSuggestion();
        var count = app.Listen.SessionId is { } sid ? app.Store.Get(sid)?.Lines.Count ?? 0 : 0;
        if ($"{tab}|{count}|{open}|{road.Count}" != tabsKey) { tabsKey = $"{tab}|{count}|{open}|{road.Count}"; tabs.Content = TabRow(count, road.Count); }
        if (footer.Content is null) footer.Content = Footer();
        peek.Text = Peek(road, focus);
        peek.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        scroll.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        panelRow.Height = open ? new GridLength(0.75, GridUnitType.Star) : GridLength.Auto;
        panelRow.MaxHeight = open ? 300 : double.PositiveInfinity;
        soundBars.Clear();
        if (!open) { scroll.Content = null; panelSeen = null; return; }
        if (tab != panelSeen) { panelSeen = tab; jumpToFocus = true; }
        var atBottom = scroll.VerticalOffset >= scroll.ScrollableHeight - 4;
        var offset = scroll.VerticalOffset;
        scroll.Content = tab switch { "transcript" => Transcript(), "prep" => RoadBody(road, focus), _ => NotesBody() };
        // The transcript follows new lines while the reader is at its end; otherwise nothing jumps.
        if (tab == "transcript" && atBottom) scroll.ScrollToEnd(); else scroll.ScrollToVerticalOffset(offset);
        if (tab == "prep" && jumpToFocus && focusCard is { } card)
        {
            jumpToFocus = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => card.BringIntoView());
        }
    }

    // MARK: The call window

    FrameworkElement PanelFrame()
    {
        var dock = new DockPanel();
        void Top(UIElement e) { DockPanel.SetDock(e, Dock.Top); dock.Children.Add(e); }
        void Bottom(UIElement e) { DockPanel.SetDock(e, Dock.Bottom); dock.Children.Add(e); }
        Top(callBar);
        Top(header);
        // Which call is heard and whether its sound comes, the whole width under the time: next to
        // the buttons "Chrome (navegador) · som chegando" would be cut.
        callText.Margin = new Thickness(18, -8, 18, 10);
        Top(callText);
        Top(job);
        // The notices stay right below the header, as before: the meeting ending, the confirmation,
        // the service's problems, and 这样改对吗？.
        Top(ending);
        Top(bars);
        Top(ask);
        // Who speaks now, on the dark card, then the suggestion under it, where the eye rests.
        live.Margin = new Thickness(14, 0, 14, 0);
        Top(live);
        Bottom(footer);
        // The suggestion is the main part: it keeps room for a few sentences, and Resumo /
        // Transcrição open take a share of the rest, not all of it.
        var middle = new Grid();
        middle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 240 });
        middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        middle.RowDefinitions.Add(panelRow);
        var suggestion = SuggestionSection();
        // The last fix decision with 撤销, just above the folded panel.
        toast.HorizontalAlignment = HorizontalAlignment.Center;
        toast.Margin = new Thickness(14, 4, 14, 4);
        var bottom = BottomPanel();
        Grid.SetRow(toast, 1); Grid.SetRow(bottom, 2);
        middle.Children.Add(suggestion); middle.Children.Add(toast); middle.Children.Add(bottom);
        dock.Children.Add(middle);
        // The call line runs along the very top: the card's corners clip it.
        dock.SizeChanged += (_, e) => dock.Clip = new RectangleGeometry(new Rect(e.NewSize), 15, 15);
        return Ui.Floating(dock, Palette.Surface);
    }

    FrameworkElement Header()
    {
        var listen = app.Listen;
        var session = listen.SessionId is { } id ? app.Store.Get(id) : null;
        if (Subtitles)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            buttons.Children.Add(Ui.IconButton(Icons.Close, "Esconder a barra de legendas", () => app.SetView("notes"), Palette.NightText, 32, 14, onDark: true));
            if (listen.Listening)
            {
                // 打开麦克风 (the Mac's bar has it while editing; this bar takes clicks anyway).
                var mic = Ui.IconButton(Icons.Mic, app.MicOn ? L("关闭麦克风") : L("打开麦克风"), () => app.SetMic(!app.MicOn),
                                        app.MicOn ? NightLive : Palette.NightText, 32, 15, onDark: true);
                if (app.MicOn) mic.Background = new SolidColorBrush(Color.FromArgb(0x33, 0xE8, 0x55, 0x2B));
                buttons.Children.Add(Gap(mic, 6));
                var stop = Ui.IconButton("M7,7 H13 V13 H7 Z", "Encerrar", app.RequestStop, NightLive, 32, 14, fill: true, onDark: true);
                stop.Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
                buttons.Children.Add(Gap(stop, 6));
            }
            return buttons;
        }
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Detach(clockText);
        if (listen.Listening && session is not null)
        {
            left.Children.Add(Ui.LiveDot(10));
            left.Children.Add(Gap(clockText, 10));
            // Microfone and Encerrar as in the prototype: 13 px labels, so the call line keeps room.
            right.Children.Add(Snug(MicButton(app)));
            var stop = Ui.Button("Encerrar", app.RequestStop, Ui.Kind.Pale, Icons.Stop, 36, iconFill: true);
            stop.MinWidth = 0;
            right.Children.Add(Gap(Snug(stop), 8));
        }
        else
        {
            left.Children.Add(AppIcon.Small(18));
            left.Children.Add(Gap(Ui.Text(L("Arara"), 14, Palette.Ink, FontWeights.Bold, wrap: false), 8));
            var start = Ui.Button("Começar a ouvir", () => _ = app.ToggleListening(), Ui.Kind.Accent, Icons.Wave, 36);
            start.MinWidth = 0;
            right.Children.Add(Snug(start));
        }
        right.Children.Add(Gap(Ui.IconButton("M5,10 H15", "Minimizar (continua ouvindo)", Collapse, Palette.Body, 36, 16), 4));
        // The buttons are docked first so nothing pushes Minimizar out of the window.
        var row = new DockPanel { LastChildFill = false, Height = 56, Margin = new Thickness(18, 0, 10, 0) };
        DockPanel.SetDock(right, Dock.Right); DockPanel.SetDock(left, Dock.Left);
        row.Children.Add(right); row.Children.Add(left);
        left.ClipToBounds = true;
        return row;
    }

    /// The voices' names, read under the store's lock: the namer and the captions add them from
    /// other threads.
    Dictionary<int, string> Names(Session s) => app.Store.Read(s.Id, x => SpeakerNames.Of(x)) ?? [];

    /// Abrir / Fechar o microfone (MicButton on the Mac), only here since the tray panel became a
    /// shortcut (015, parte C): a pale button beside Encerrar, tinted while on.
    static Button MicButton(Controller app)
    {
        var on = app.MicOn;
        var b = Ui.Button(on ? L("关闭麦克风") : L("打开麦克风"), () => app.SetMic(!on), on ? Ui.Kind.Pale : Ui.Kind.Standard, Icons.Mic, 32);
        b.MinWidth = 0; b.Padding = new Thickness(12, 0, 12, 0); b.VerticalAlignment = VerticalAlignment.Center;
        return b;
    }

    /// Spec 014: the interview the suggestion knows about, as a quiet chip. Spec 027: with the
    /// roadmap's topic of the last question, and a click opens the roadmap.
    FrameworkElement? JobChip(string? name, string? focus)
    {
        if (name is null) return null;
        var text = Ui.Text($"Entrevista preparada: {name}", 12, Palette.Body, wrap: false);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        var said = focus is null ? text.Text : $"{text.Text}\nAgora: {focus}";
        FrameworkElement inside = text;
        if (focus is not null)
        {
            // The topic on its own line: after the company and the role it would be cut.
            var now = Ui.Text($"Agora: {focus}", 12, Palette.AccentText, FontWeights.SemiBold, wrap: false);
            now.TextTrimming = TextTrimming.CharacterEllipsis;
            inside = Ui.Stack(1, text, now);
        }
        inside.ToolTip = said + "\nClique para ver o roteiro da vaga.";
        var chip = new Border { Background = Palette.Subtle, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(14, 0, 14, 10), HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, Child = inside };
        // Down, and handled: the window drags from a press nobody took.
        chip.MouseLeftButtonDown += (_, e) => { e.Handled = true; SetPanel("prep"); };
        System.Windows.Automation.AutomationProperties.SetName(chip, said.Replace("\n", ". ") + ". Abrir o roteiro da vaga");
        return chip;
    }

    /// What needs the user: the AI service failing.
    FrameworkElement Bars()
    {
        var stack = new StackPanel { Margin = new Thickness(14, 0, 14, 0) };
        void Add(FrameworkElement bar) { bar.Margin = new Thickness(0, 0, 0, 10); stack.Children.Add(bar); }
        // AI trouble is one status line each (NotesWindow.swift › banner): a dot, what waits for
        // what · what still works, at most one action. The service hears the meeting here, so its
        // failing stops the subtitles as well: hearing's line comes first and the notes' own lines
        // only add what it doesn't already say.
        (string, Action)? useLing = app.CanSwitchToLing ? (L("改用 Ling"), app.SwitchToLing) : null;
        var problem = app.Listen.Problem;
        if (problem is { } p)
        {
            var ling = app.Ling;
            var (title, body, settings) = ListenEngine.Words(p, app.Listen.ProblemStatus, ServiceLabel(), ling.HearName);
            var text = (title is null ? body : title.TrimEnd('。', '.') + " · " + body).TrimEnd('。', '.');
            // Can't reach it: picks up by itself once it answers; the proxy hint is in 设置 › AI 服务.
            if (p is LingException.Kind.Network or LingException.Kind.Timeout) Add(Ui.StatusLine(Ui.Tone.Waiting, text, useLing));
            // Busy or erring (a 5xx): it passes by itself, nothing to press.
            else if (p == LingException.Kind.RateLimited || ListenEngine.IsServerError(p, app.Listen.ProblemStatus)) Add(Ui.StatusLine(Ui.Tone.Waiting, text));
            else if (settings) Add(Ui.StatusLine(Ui.Tone.NeedsYou, text, (p is LingException.Kind.InvalidKey or LingException.Kind.NoKey ? L("换 key") : L("设置"), app.ShowAISettings)));
            // Anything else (a garbled reply, Ling's 400) also picks up by itself; 重试 asks now.
            else Add(Ui.StatusLine(Ui.Tone.Waiting, text, (L("重试"), () => { app.Listen.ClearProblem(); _ = app.Ling.Check(); })));
        }
        var unreachable = app.Ling.Health.Failure?.Why == AICheck.Reason.Unreachable;
        // 语音和文字只发给你的服务, and finished sentences go untranslated: it picks up by itself, and
        // no 改用 Ling (that would send the meeting elsewhere). When hearing failed, its line says so.
        var notesWait = app.Notes.Status is NotesEngine.State.Unreachable or NotesEngine.State.Updating && unreachable;
        var stalled = problem is null && app.Listen.Listening && app.Translator.GoogleOff && app.Translator.SentencesUntranslated;
        if (stalled)
            Add(Ui.StatusLine(Ui.Tone.Waiting, notesWait ? LF("译文和纪要等 %@ 恢复 · 字幕先显示原文", ServiceLabel())
                                                          : LF("译文等 %@ 恢复 · 字幕先显示原文", ServiceLabel())));
        if (app.Listen.Listening)
            switch (app.Notes.Status)
            {
                // Hearing goes ahead of the notes, so it is usually still fine: unless its line says otherwise.
                case NotesEngine.State.RateLimited when problem is null:
                    Add(Ui.StatusLine(Ui.Tone.Waiting, LF("%@ 很忙 · 纪要稍后补上，字幕照常", ServiceLabel())));
                    break;
                // Both: the notes' own request failed, and the service doesn't answer anything; notes that
                // only timed out while translations still came back retry on the next round. The retry
                // that follows (Updating) hangs as long as a timeout: the line stays meanwhile. When
                // hearing can't reach it either, its line above says so already.
                case NotesEngine.State.Unreachable or NotesEngine.State.Updating when unreachable && !stalled:
                    if (problem is not (LingException.Kind.Network or LingException.Kind.Timeout))
                    {
                        // A hear model served at another address still brings subtitles.
                        var until = NotesCoveredUntil();
                        var text = !app.Ling.Config.HearElsewhere ? LF("字幕和纪要等 %@ 恢复 · 连上后自动继续", ServiceLabel())
                            : until > 0 ? LF("纪要等 %@ 恢复 · 停在 %@，字幕照常", ServiceLabel(), Languages.Clock(until))
                                        : LF("纪要等 %@ 恢复 · 字幕照常", ServiceLabel());
                        Add(Ui.StatusLine(Ui.Tone.Waiting, text, useLing));
                    }
                    break;
                case NotesEngine.State.Failed:
                    Add(Ui.StatusLine(Ui.Tone.Info, L("这轮纪要没写好 · 下轮自动补上")));
                    break;
            }
        return stack;
    }

    string ServiceLabel() => app.Ling.ServiceLabel;

    /// When the last line the notes cover was said (0: nothing covered yet).
    double NotesCoveredUntil()
    {
        var lines = app.Listen.SessionId is { } id ? app.Store.Get(id)?.Lines : null;
        var covered = app.Notes.Notes.Covered;
        return lines is not null && covered > 0 && covered <= lines.Count ? lines[covered - 1].T : 0;
    }

    /// The current speaker's turn on the Mac's dark card (spec 012): who in their colour and 正在说
    /// while Ming works on the next; their earlier sentences of the turn, then the newest's
    /// original small and its translation large and bold. Who is a link that names their voice.
    FrameworkElement LiveCard()
    {
        var listen = app.Listen;
        var session = listen.SessionId is { } id ? app.Store.Get(id) : null;
        var lines = session?.Lines ?? [];
        var stack = new StackPanel();
        FrameworkElement? head = null;
        if (lines.Count == 0)
        {
            stack.Children.Add(Ui.Text(listen.Listening ? L("等有人说话") : "Clique em \"Começar a ouvir\": a fala da chamada aparece aqui, traduzida", 15, Brushes.White, listen.Listening ? FontWeights.Bold : FontWeights.Normal));
            if (listen.Listening) stack.Children.Add(Gap(Ui.Text(L("电脑里一有人声，字幕就出来"), 13, Palette.NightText), 4, top: true));
        }
        else
        {
            var voices = app.Settings.SpeakerVoices;
            var names = voices ? Names(session!) : [];
            var turn = Turns.Current(lines, names)!;
            var line = turn.Lines[^1];
            var label = turn.Mine || !voices ? null : SpeakerNames.Label(turn.Voice, SpeakerLabels.VoiceNumbers(lines), names);
            var who = Ui.Text(turn.Mine ? L("你 · 同传") : label ?? Ui.SpokenName(line.SrcLang), 13, NightAccent, FontWeights.SemiBold, wrap: false);
            if (!turn.Mine && voices && turn.Voice is { } v) Renamable(who, () => app.RenameVoice(this, session!.Id, v));
            var whoRow = Ui.Row(8, who);
            whoRow.Children.Add(Gap(Ui.Text(listen.Listening && listen.Pending > 0 ? L("正在说") : Languages.Clock(line.T), 13, Palette.NightText, wrap: false), 8));
            head = whoRow;
            foreach (var earlier in turn.Lines.Take(turn.Lines.Count - 1))
            {
                var said = Ui.Text(earlier.Dst ?? earlier.Shown, 15, Brushes.White);
                said.Opacity = 0.8;
                stack.Children.Add(Gap(said, 6, top: true));
            }
            if (line.Dst is not null && line.Dst != line.Src) stack.Children.Add(Gap(Ui.Text(line.Shown, 14, NightBody), turn.Lines.Count > 1 ? 10 : 6, top: true));
            var big = Ui.Text(line.Dst ?? line.Shown, 18, Brushes.White, FontWeights.Bold);
            big.LineHeight = 25;
            stack.Children.Add(Gap(big, 6, top: true));
        }
        // A long turn doesn't push the suggestion out of the window: the card stops at LiveMost and
        // keeps who speaks and the newest sentence in view; the wheel goes back to the earlier ones.
        var view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = stack };
        stack.SizeChanged += (_, _) => view.ScrollToEnd();
        view.Loaded += (_, _) => view.ScrollToEnd();
        UIElement card = view;
        if (head is not null)
        {
            var dock = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head); dock.Children.Add(view);
            card = dock;
        }
        return new Border { Background = Palette.Night, CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 14, 18, 16), Child = card, MinHeight = 96, MaxHeight = LiveMost };
    }

    /// The live card's most height: the suggestion under it keeps its room (PanelFrame).
    const double LiveMost = 230;

    /// Fork (spec 012): who speaks is a link that asks for their name, or corrects the AI's.
    internal static void Renamable(TextBlock who, Action rename)
    {
        who.Cursor = System.Windows.Input.Cursors.Hand;
        who.ToolTip = "Clique para dar ou corrigir o nome";
        who.MouseEnter += (_, _) => who.TextDecorations = TextDecorations.Underline;
        who.MouseLeave += (_, _) => who.TextDecorations = null;
        // Down, and handled: a row under it may take the press for itself.
        who.MouseLeftButtonDown += (_, e) => { e.Handled = true; rename(); };
        System.Windows.Automation.AutomationProperties.SetName(who, "Nome de quem fala: " + who.Text);
    }

    /// Text on the dark card: the accent lifted for contrast, and the original a light grey.
    static readonly SolidColorBrush NightAccent = new(Color.FromRgb(0x8F, 0xB0, 0xFF)), NightLive = new(Color.FromRgb(0xFF, 0x8A, 0x5C)), NightBody = new(Color.FromRgb(0xD9, 0xDC, 0xE1));

    // MARK: The suggestion (specs 002, 008, 015)

    static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    FrameworkElement SuggestionSection()
    {
        var dock = new DockPanel { Margin = new Thickness(18, 16, 14, 4) };
        DockPanel.SetDock(suggestHead, Dock.Top);
        dock.Children.Add(suggestHead);
        DockPanel.SetDock(suggestFoot, Dock.Bottom);
        dock.Children.Add(suggestFoot);
        dock.Children.Add(answerScroll);
        return dock;
    }

    void RenderSuggestion()
    {
        var s = app.Suggest;
        var c = s.Current;
        var (word, bg, fg) = SuggestState(s.Status, c);
        var asked = c is not { QuestionPt.Length: > 0 } ? "" : app.WhoSaid(c.Line) is { } asker ? $"{asker} perguntou: {c.QuestionPt}" : $"Pergunta: {c.QuestionPt}";
        var again = c is { Answer.Length: > 0 };
        var failed = s.Status == SuggestEngine.State.Failed;
        var note = failed ? s.Problem ?? "" : app.SuggestKeyReady ? "" : "O F9 está com outro programa ou é a tecla de falar: use o botão.";
        var hk = $"{word}|{asked}|{again}|{failed}|{note}|{app.SuggestKeyReady}";
        if (hk != headKey) { headKey = hk; suggestHead.Content = SuggestHead(word, bg, fg, asked, again, failed, note); }
        var answer = c?.Answer ?? "";
        var size = Math.Clamp(app.Settings.AnswerSize, 14, 22);
        // A new answer starts at its top; the same one keeps its place while the rest changes.
        var ak = (answer.Length > 0 ? $"{answer}|{c?.AnswerPt}" : $"|{s.Status}|{app.Listen.Listening}") + $"|{size}";
        if (ak != answerKey) { answerKey = ak; answerScroll.Content = AnswerBody(answer, c?.AnswerPt, s.Status, size); answerScroll.ScrollToTop(); }
        var said = Details(s, c);
        var fk = $"{details}|{said}";
        if (fk != footKey) { footKey = fk; suggestFoot.Content = SuggestFoot(said); }
    }

    static (string Word, Brush Bg, Brush Fg) SuggestState(SuggestEngine.State status, Suggestion? c) => status switch
    {
        SuggestEngine.State.Thinking => ("pensando…", Palette.AccentPale, Palette.AccentText),
        SuggestEngine.State.Failed => ("falhou", Palette.ErrorBg, Palette.Danger),
        SuggestEngine.State.Ready when c is { OutsideProfile: true } => ("fora do perfil", Palette.WarnBg, Palette.WarnIcon),
        SuggestEngine.State.Ready when c is not null => ("pronta", Palette.SuccessBg, Palette.Success),
        _ => ("esperando uma pergunta", Palette.Subtle, Palette.Secondary),
    };

    /// "Sugestão" with its state, the button, who asked what on one line, and what failed (the
    /// button is "Tentar de novo" then) or why F9 does nothing.
    FrameworkElement SuggestHead(string word, Brush bg, Brush fg, string asked, bool again, bool failed, string note)
    {
        var label = failed ? "Tentar de novo" : again ? "Sugerir de novo" : "Sugerir agora";
        var button = Ui.Button(label, app.Suggest.SuggestNow, failed ? Ui.Kind.Primary : Ui.Kind.Standard, height: 36);
        button.MinWidth = 0;
        Snug(button);
        if (app.SuggestKeyReady && !failed && button.Content is StackPanel inside)
        {
            var key = Ui.Keycap("F9");
            key.Margin = new Thickness(8, 0, 0, 0);
            inside.Children.Add(key);
        }
        System.Windows.Automation.AutomationProperties.SetName(button, label + (app.SuggestKeyReady ? " (F9)" : ""));
        var title = Ui.Row(10, Ui.Heading("Sugestão", 16), Ui.Badge(word, bg, fg));
        title.VerticalAlignment = VerticalAlignment.Center;
        var row = Ui.Spread(title, button);
        var stack = new StackPanel { Children = { row } };
        if (asked.Length > 0)
        {
            var q = Ui.Text(asked, 13, Palette.Secondary, wrap: false);
            q.TextTrimming = TextTrimming.CharacterEllipsis;
            q.ToolTip = asked;
            stack.Children.Add(Gap(q, 8, top: true));
        }
        if (note.Length > 0) stack.Children.Add(Gap(Ui.Text(note, 13, failed ? Palette.Danger : Palette.Secondary), 8, top: true));
        return stack;
    }

    /// Spec 015: the whole answer (008) in sentences, one under the other. Only the screen splits
    /// it: the text the AI sent is the same. Spec 027: at the size Configurações says, and, when the
    /// answer is in the call's language, the same in Portuguese below it, smaller.
    FrameworkElement AnswerBody(string answer, string? answerPt, SuggestEngine.State status, int size)
    {
        var body = new StackPanel();
        var sentences = CallWindowText.Sentences(answer);
        if (sentences.Count == 0)
        {
            var wait = status switch
            {
                SuggestEngine.State.Thinking => "Escrevendo a resposta com base nas suas notas…",
                SuggestEngine.State.Failed => "",
                _ when app.Listen.Listening => "Quando alguém terminar uma pergunta, a resposta sugerida aparece aqui, com base nas suas notas.",
                _ => "A resposta sugerida aparece aqui durante a chamada.",
            };
            if (wait.Length > 0) body.Children.Add(Ui.Text(wait, 14, Palette.Secondary));
            return body;
        }
        foreach (var sentence in sentences)
        {
            var t = Ui.Text(sentence, size, Palette.Ink);
            t.LineHeight = size + 9;
            t.Margin = new Thickness(0, 0, 0, 12);
            body.Children.Add(t);
        }
        if (answerPt is { Length: > 0 } && answerPt != answer)
        {
            var pt = Ui.Text(answerPt, Math.Max(13, size - 3), Palette.Body);
            pt.LineHeight = Math.Max(13, size - 3) + 7;
            body.Children.Add(new Border
            {
                Background = Palette.Subtle, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 10), Margin = new Thickness(0, 0, 0, 10),
                Child = Ui.Stack(4, Ui.Text("Em português", 12, Palette.Secondary, FontWeights.SemiBold), pt),
            });
        }
        return body;
    }

    /// "Detalhes" with the technical line the suggestion window used to show on top.
    FrameworkElement SuggestFoot(string said)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        if (said.Length == 0) return stack;
        var label = Ui.Text(details ? "Esconder detalhes" : "Detalhes", 13, Palette.Secondary, wrap: false);
        var link = Pressable(label, () => SetDetails(!details));
        System.Windows.Automation.AutomationProperties.SetName(link, label.Text);
        stack.Children.Add(link);
        if (details)
        {
            var line = Ui.Text(said, 12, Palette.Secondary);
            line.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(line);
        }
        return stack;
    }

    /// The technical line: how long it took, from how many pieces of the notes, which service
    /// wrote it (and when the reserve did), and the language the user's voice goes out in.
    string Details(SuggestEngine s, Suggestion? c)
    {
        var parts = new List<string>();
        if (s.Status == SuggestEngine.State.Ready && c is not null)
        {
            parts.Add($"Pronta em {c.Seconds.ToString("0.0", Pt)} s");
            parts.Add(s.NotesUsed switch { 0 => "sem trechos das suas notas", 1 => "1 trecho das suas notas", var n => $"{n} trechos das suas notas" });
        }
        // Who wrote the answer on screen (spec 006); before one, who the next question goes to.
        var route = app.Services.Suggest;
        var by = s.Status == SuggestEngine.State.Ready && c?.By is { } wrote ? wrote : route.InUse;
        var reserve = route.Chain() is [var principal, ..] && by is not null && by != principal.Provider.Id;
        if (AIProvider.Find(by) is { } service) parts.Add($"{service.Name}{(reserve ? " (reserva)" : "")}");
        if (app.Settings.Speak) parts.Add($"sua voz: {Ui.SpokenName(app.Speak.Target)}");
        return string.Join(" · ", parts);
    }

    // MARK: Resumo and Transcrição, folded along the bottom

    /// The row Resumo / Transcrição take: their tabs and one line while folded; open, a share of
    /// the window under the suggestion, at most 300 px.
    readonly RowDefinition panelRow = new() { Height = GridLength.Auto };

    FrameworkElement BottomPanel()
    {
        var dock = new DockPanel();
        DockPanel.SetDock(tabs, Dock.Top);
        dock.Children.Add(tabs);
        peek.Margin = new Thickness(0, 2, 0, 8);
        DockPanel.SetDock(peek, Dock.Top);
        dock.Children.Add(peek);
        dock.Children.Add(scroll);
        return new Border { BorderBrush = Palette.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 0, 14, 0), Child = dock };
    }

    /// Resumo and Transcrição, and Roteiro (spec 027) while an interview with a roadmap is in use.
    FrameworkElement TabRow(int count, int topics)
    {
        var row = new DockPanel();
        var label = Ui.Text(open ? "Recolher" : "Mostrar", 13, Palette.Secondary, wrap: false);
        var toggle = Pressable(label, () => SetPanel(open ? "closed" : tab));
        toggle.VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(toggle, open ? "Recolher o painel" : "Mostrar o painel");
        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        // A tab opens the panel on it.
        (string, string)[] all = [("notes", "Resumo"), ("transcript", count > 0 ? $"Transcrição {count}" : "Transcrição")];
        if (topics > 0) all = [.. all, ("prep", "Roteiro")];
        row.Children.Add(Ui.Tabs(all, tab, SetPanel, size: 14));
        return row;
    }

    /// The folded panel's one line: the last sentence with who said it, the topic being discussed,
    /// or the roadmap's topic of the last question.
    string Peek(IReadOnlyList<RoadTopic> road, int focus)
    {
        if (tab == "prep")
            return focus >= 0 ? $"Agora: {road[focus].Title}" : $"{road.Count} tópicos da vaga · o da pergunta fica em destaque";
        if (tab == "notes")
        {
            var notes = app.Notes.Notes;
            if (notes.Topics.Count > 0) return $"Agora: {notes.Topics[^1].Title}";
            if (notes.Title is { Length: > 0 } title) return title;
            return app.Listen.Listening ? "O resumo aparece cerca de meio minuto depois que alguém falar." : "Sem resumo ainda.";
        }
        var session = app.Listen.SessionId is { } id ? app.Store.Get(id) : null;
        var last = session?.Lines.OrderBy(l => l.T).LastOrDefault();
        if (last is null) return app.Listen.Listening ? L("等有人说话") : "Sem falas ainda.";
        var who = last.Speaker == "me" ? L("你")
            : app.Settings.SpeakerVoices ? app.Store.Read(session!.Id, s => SpeakerNames.Lines(s.Lines, SpeakerNames.Of(s)).GetValueOrDefault(last.Id)) : null;
        var said = last.Dst ?? last.Shown;
        return who is null ? $"{Languages.Clock(last.T)}: {said}" : $"{who}, {Languages.Clock(last.T)}: {said}";
    }

    string? Due()
    {
        if (app.Notes.Status == NotesEngine.State.Updating && !app.Notes.Notes.IsEmpty) return L("正在整理纪要…");
        if (app.Notes.NextUpdate is { } next && app.Listen.Listening)
            return LF("%@ 秒后更新", Math.Max(1, (int)Math.Ceiling((next - DateTime.UtcNow).TotalSeconds)));
        return null;
    }

    /// Spec 027: the job's roadmap, one card a topic: what it is, its title, and "agora" on the topic
    /// of the last question. A click opens a topic's detail (how the notes meet it, the draft, what
    /// to study) and a second click closes it; with none clicked, the question's topic is the open one.
    FrameworkElement RoadBody(IReadOnlyList<RoadTopic> road, int focus)
    {
        var body = new StackPanel();
        focusCard = null;
        // "" after closing one by a click: none open, not even the question's.
        var shown = road.FirstOrDefault(t => t.Title == opened) ?? (opened is null && focus >= 0 ? road[focus] : null);
        for (int i = 0; i < road.Count; i++)
        {
            var topic = road[i];
            var now = i == focus;
            var head = new DockPanel();
            if (now)
            {
                var badge = Ui.Badge("agora", Palette.AccentPale, Palette.AccentText);
                badge.Margin = new Thickness(8, 0, 0, 0); badge.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(badge, Dock.Right);
                head.Children.Add(badge);
            }
            head.Children.Add(Ui.Text(topic.Title, 14, Palette.Ink, now ? FontWeights.Bold : FontWeights.SemiBold));
            var stack = new StackPanel { Children = { Ui.Text(topic.Kind, 12, Palette.Secondary, wrap: false), Gap(head, 2, top: true) } };
            if (ReferenceEquals(topic, shown))
            {
                if (topic.Detail.Length > 0) { var d = Ui.Text(topic.Detail, 13, Palette.Body); d.LineHeight = 20; stack.Children.Add(Gap(d, 6, top: true)); }
                if (topic.Notes.Count > 0) stack.Children.Add(Gap(Ui.Text("Notas: " + string.Join(", ", topic.Notes), 12, Palette.Secondary), 4, top: true));
            }
            var card = new Border
            {
                Background = now ? Palette.AccentWash : Palette.Subtle, BorderBrush = now ? Palette.AccentFill : Brushes.Transparent, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 9), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand, Child = stack,
            };
            var title = topic.Title;
            card.MouseLeftButtonDown += (_, e) => { e.Handled = true; opened = ReferenceEquals(topic, shown) ? "" : title; Render(); };
            System.Windows.Automation.AutomationProperties.SetName(card, $"{topic.Kind}: {topic.Title}{(now ? ", agora" : "")}");
            body.Children.Add(card);
            if (now) focusCard = card;
        }
        return body;
    }

    FrameworkElement NotesBody()
    {
        var notes = app.Notes.Notes;
        var body = new StackPanel();
        if (notes.IsEmpty)
        {
            var heard = app.Listen.SessionId is { } id ? app.Store.Get(id)?.Lines.Count ?? 0 : 0;
            var status = app.Notes.Status;
            // NotesWindow.swift › notesPane: while listening the placeholder stays up after lines
            // arrive, until a request is actually out (the first waits for a few lines or 20 s);
            // a key problem says so instead.
            var keyProblem = status is NotesEngine.State.NoKey or NotesEngine.State.InvalidKey;
            if (app.Listen.Listening && !keyProblem && !(status == NotesEngine.State.Updating && heard > 0)) return Listening(heard);
            var (title, hint) = status switch
            {
                NotesEngine.State.Updating => (L("正在整理纪要…"), ""),
                NotesEngine.State.NoKey => (L("生成纪要需要 API key"), ""),
                NotesEngine.State.InvalidKey => (L("这个 key 无效，请检查是否复制完整，或重新创建一个"), ""),
                _ => ("", ""),
            };
            var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 48, 0, 0) };
            if (title.Length > 0) { var t = Ui.Text(title, 14, Palette.Body); t.TextAlignment = TextAlignment.Center; empty.Children.Add(t); }
            if (hint.Length > 0) { var h = Ui.Text(hint, 13, Palette.Secondary); h.TextAlignment = TextAlignment.Center; empty.Children.Add(Gap(h, 4, top: true)); }
            body.Children.Add(empty);
            return body;
        }
        if (notes.Title is { Length: > 0 } title2) body.Children.Add(Ui.Text(title2, 18, Palette.Ink, FontWeights.Bold));
        if (notes.Summary.Length > 0) { var sum = Ui.Text(notes.Summary, 14, Palette.Body); sum.LineHeight = 24; body.Children.Add(Gap(sum, 8, top: true)); }
        for (int i = 0; i < notes.Topics.Count; i++)
        {
            var topic = notes.Topics[i];
            var time = Ui.Text(Languages.Clock(topic.Start), 12, Palette.AccentText, wrap: false);
            time.Width = 40; time.Margin = new Thickness(0, 2, 0, 0); time.VerticalAlignment = VerticalAlignment.Top;
            var head = Ui.Row(8, Ui.Text(topic.Title, 15, Palette.Ink));
            if (app.Listen.Listening && i == notes.Topics.Count - 1) head.Children.Add(Gap(Ui.Badge(L("正在讲")), 8));
            var points = new StackPanel { Children = { head } };
            foreach (var p in topic.Points) points.Children.Add(Gap(Ui.Text(p, 13, Palette.Secondary), 4, top: true));
            var dock = new DockPanel();
            DockPanel.SetDock(time, Dock.Left);
            dock.Children.Add(time); dock.Children.Add(points);
            body.Children.Add(Gap(dock, 18, top: true));
        }
        if (notes.Conclusions.Count > 0)
        {
            body.Children.Add(Gap(Ui.Text(L("结论"), 13, Palette.Secondary), 18, top: true));
            foreach (var c in notes.Conclusions) body.Children.Add(Gap(Bullet(c.Text), 4, top: true));
        }
        if (notes.Todos.Count > 0)
        {
            body.Children.Add(Gap(Ui.Text(L("待办"), 13, Palette.Secondary), 18, top: true));
            foreach (var todo in notes.Todos) body.Children.Add(Gap(Todo(todo), 6, top: true));
        }
        return body;
    }

    // MARK: Listening, no notes asked for yet (NotesViews.swift › NotesListeningView)

    // Stepped once a second by the clock, like Ui.LiveDot: this window is redrawn in software, so a
    // WPF animation would redraw it every frame. Holds only what the current render shows.
    readonly List<ScaleTransform> soundBars = [];
    readonly SolidColorBrush skeleton = new(SkeletonBase);
    int beat;
    static Color SkeletonBase => Palette.IsDark ? Color.FromRgb(0x2E, 0x31, 0x38) : Color.FromRgb(0xEE, 0xF0, 0xF3);
    static Color SkeletonLight => Palette.IsDark ? Color.FromRgb(0x36, 0x39, 0x40) : Color.FromRgb(0xF7, 0xF8, 0xFA);
    // The Mac's placeholder grey, its accentPale at 70% on white, and its chip fill.
    static SolidColorBrush Placeholder => Palette.Placeholder;
    static SolidColorBrush ListeningRow => Palette.Playing;
    static SolidColorBrush ChipFill => Palette.Subtle;
    // How tall each sound bar stands, step by step; each bar runs two steps ahead of the one before.
    static readonly double[] levels = [0.35, 0.7, 1, 0.6, 0.3, 0.85, 0.5];


    void Pulse()
    {
        if (soundBars.Count == 0) return;
        beat++;
        for (int i = 0; i < soundBars.Count; i++) soundBars[i].ScaleY = levels[(beat + i * 2) % levels.Length];
        skeleton.Color = beat % 2 == 0 ? SkeletonBase : SkeletonLight;
    }

    /// One quiet status row, then the notes' own shape waiting to be filled, so the first version
    /// lands where the reader is already looking.
    FrameworkElement Listening(int heard)
    {
        var body = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Height = 22, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 4; i++)
        {
            var scale = new ScaleTransform(1, levels[(beat + i * 2) % levels.Length]);
            soundBars.Add(scale);
            bars.Children.Add(new System.Windows.Shapes.Rectangle
            {
                Width = 3, Height = 22, RadiusX = 1.5, RadiusY = 1.5, Fill = Palette.Live, Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0),
                RenderTransform = scale, RenderTransformOrigin = new Point(0.5, 0.5),
            });
        }
        var status = new DockPanel();
        DockPanel.SetDock(bars, Dock.Left);
        status.Children.Add(bars);
        if (heard > 0)
        {
            var count = Ui.Text(LF("已听到 %lld 句", heard), 12, Palette.Tertiary, wrap: false);
            count.VerticalAlignment = VerticalAlignment.Center; count.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(count, Dock.Right);
            status.Children.Add(count);
        }
        var say = Ui.Text(L("有人开口后，约半分钟出第一版"), 13, Palette.Ink);
        say.VerticalAlignment = VerticalAlignment.Center; say.Margin = new Thickness(12, 0, 0, 0);
        status.Children.Add(say);
        body.Children.Add(new Border { Background = ListeningRow, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12, 14, 12), Child = status });

        var summary = Ui.Stack(10, Ui.Text(L("总结"), 15, Placeholder, FontWeights.Bold), SkeletonBar(0.94, 10), SkeletonBar(0.8, 10), SkeletonBar(0.56, 10));
        body.Children.Add(Gap(summary, 22, top: true));
        var later = TopicSlot("--:--", [0.4, 0.76]);
        later.Opacity = 0.6;
        var topics = Ui.Stack(12, Ui.Text(L("议题"), 15, Placeholder, FontWeights.Bold), TopicSlot("00:00", [0.52, 0.88, 0.7]), later);
        body.Children.Add(Gap(topics, 22, top: true));

        // Wraps: the English chips don't fit one line in a narrow window.
        var chips = new WrapPanel { Margin = new Thickness(0, 26, 0, 0) };
        var lead = Ui.Text(L("会整理出"), 12, Palette.Tertiary, wrap: false);
        lead.Margin = new Thickness(0, 4, 6, 10);
        chips.Children.Add(lead);
        foreach (var t in new[] { L("结论"), L("待办"), L("人名和术语"), L("鱼骨图") })
            chips.Children.Add(new Border { Background = ChipFill, CornerRadius = new CornerRadius(11), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6), Child = Ui.Text(t, 12, Palette.Secondary, wrap: false) });
        body.Children.Add(chips);
        return body;
    }

    /// A placeholder line `fraction` of the width across, pulsing with the clock.
    FrameworkElement SkeletonBar(double fraction, double height)
    {
        var grid = new Grid { Height = height };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - fraction, GridUnitType.Star) });
        grid.Children.Add(new Border { Background = skeleton, CornerRadius = new CornerRadius(Math.Min(6, height / 2)) });
        return grid;
    }

    /// A topic still to come: its time, then a heading and points as bars, in a dashed outline.
    FrameworkElement TopicSlot(string time, double[] lines)
    {
        var bars = new StackPanel();
        for (int i = 0; i < lines.Length; i++) bars.Children.Add(Gap(SkeletonBar(lines[i], i == 0 ? 11 : 8), i == 0 ? 0 : 8, top: true));
        var clock = Ui.Text(time, 12, Placeholder, wrap: false);
        clock.VerticalAlignment = VerticalAlignment.Top; clock.Margin = new Thickness(0, -2, 12, 0);
        clock.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        var dock = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(clock, Dock.Left);
        dock.Children.Add(clock); dock.Children.Add(bars);
        var grid = new Grid();
        // Dash lengths are in stroke widths: the Mac's 5 / 4 points at 1.5.
        grid.Children.Add(new System.Windows.Shapes.Rectangle { Stroke = Palette.Line, StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5 / 1.5, 4 / 1.5 }, RadiusX = 12, RadiusY = 12 });
        grid.Children.Add(dock);
        return grid;
    }

    FrameworkElement Transcript()
    {
        var session = app.Listen.SessionId is { } id ? app.Store.Get(id) : null;
        var lines = session?.Lines ?? [];
        var body = new StackPanel();
        // Stored as they arrive (the notes count them); shown in time order, so a sentence I said
        // sits between the other side's, which come back from Ming a little later.
        var sid = app.Listen.SessionId;
        var latest = lines.Count > 0 ? lines[^1].Id : null;
        var names = session is not null && app.Settings.SpeakerVoices ? Names(session) : [];
        foreach (var (l, who, ink, place, voice) in Speakers(lines, app.Settings.SpeakerVoices, names))
            body.Children.Add(TranscriptRow(l, who, ink, place, revert: sid is null ? null : f => app.Fixes.Revert(f, l.Id, sid), open: l.Id == latest && app.Listen.Listening,
                rename: sid is not null && voice is { } v ? () => app.RenameVoice(this, sid, v) : null));
        if (lines.Count == 0) body.Children.Add(Ui.Text(app.Listen.Listening ? L("等有人说话") : "Sem falas ainda.", 14, Palette.Secondary));
        return body;
    }

    /// Lines in time order with who said them, named only where the speaker changes (as chat apps
    /// do): 你 for what I said into the meeting, the voice's name (spec 012), else 说话人 N once
    /// voices are told apart. A meeting that heard the PC and the room says 现场 / 线上 where that
    /// changes too (`place`). `voice`: the other side's voice the line is in, to name it.
    internal static IEnumerable<(TranscriptLine line, string? who, Brush? ink, bool place, int? voice)> Speakers(IReadOnlyList<TranscriptLine> lines, bool voices, IReadOnlyDictionary<int, string>? names = null)
    {
        names ??= new Dictionary<int, string>();
        var numbers = voices ? SpeakerLabels.VoiceNumbers(lines) : [];
        var both = Places.HeardBoth(lines);
        string? last = null;
        foreach (var l in lines.OrderBy(x => x.T))
        {
            var voice = voices && l.Speaker == "them" ? l.Voice : null;
            var name = voice is { } nv && names.TryGetValue(nv, out var nn) ? nn : null;
            int? number = voice is { } kv && numbers.TryGetValue(kv, out var k) ? k : null;
            // Two voices with the same name are one person.
            var key = l.Speaker == "me" ? "me" : (name is not null ? "n:" + name : number is { } nk ? $"n{nk}" : "them") + (both ? "|" + l.Via : "");
            string? who = null; Brush? ink = null;
            var place = false;
            if (key != last)
            {
                place = both && l.Speaker != "me";
                if (key == "me") { who = L("你"); ink = Palette.AccentText; }
                else if (name is not null) { who = name; ink = number is { } c ? Palette.Speaker(c) : Palette.Secondary; }
                else if (number is { } m) { who = LF("说话人 %lld", m); ink = Palette.Speaker(m); }
                else if (numbers.Count > 0 && l.Via != "room") { who = L("未识别"); ink = Palette.Tertiary; }  // the room side tells no voices apart
            }
            last = key;
            yield return (l, who, ink, place, voice);
        }
    }

    /// One line of the transcript as on the Mac: who (in their colour) and when, the original in
    /// grey, the translation in ink. With `play` (a record with its recording) the time is a link
    /// that plays from there; it is tagged "time" so the player can light it.
    /// 改正听错的词: the fixed words are underlined; pointing at the line (or `open`, the line being
    /// said: hover in a window that never takes focus isn't to be counted on) shows what each was
    /// heard as with 改回 (`revert`), and 改这句… (`edit`, the meeting record). `editor` takes the
    /// original's place while the line is being rewritten.
    /// `rename` (spec 012): who is a link that names the voice.
    internal static FrameworkElement TranscriptRow(TranscriptLine l, string? who = null, Brush? ink = null, bool place = false, Action<double>? play = null,
        Action<LineFix>? revert = null, bool open = false, Action? edit = null, FrameworkElement? editor = null, Action? rename = null)
    {
        var text = new StackPanel { Margin = new Thickness(0, who is null && !place ? 0 : 6, 0, 12), Background = Brushes.Transparent };
        var time = Ui.Text(Languages.Clock(l.T), 12, play is null ? Palette.Tertiary : Palette.TimeLink, wrap: false);
        if (play is not null)
        {
            time.Tag = "time";
            time.Cursor = System.Windows.Input.Cursors.Hand;
            time.ToolTip = L("从这里播放");
            time.MouseLeftButtonDown += (_, e) => { e.Handled = true; play(l.T); };
            time.MouseEnter += (_, _) => time.TextDecorations = TextDecorations.Underline;
            time.MouseLeave += (_, _) => time.TextDecorations = null;
            System.Windows.Automation.AutomationProperties.SetName(time, L("从这里播放") + " " + time.Text);
        }
        var head = Ui.Row(8, time);
        if (place) head.Children.Insert(0, PlaceTag(l));
        if (who is not null)
        {
            FrameworkElement tag = l.Speaker == "me" ? MeTag(who, ink) : Ui.Text(who, 12, ink ?? Palette.Secondary, wrap: false);
            if (rename is not null && tag is TextBlock named) Renamable(named, rename);
            head.Children.Insert(0, tag);
        }
        for (int i = 1; i < head.Children.Count; i++) ((FrameworkElement)head.Children[i]).Margin = new Thickness(i == 1 && place && who is not null ? 6 : 8, 0, 0, 0);
        text.Children.Add(head);
        var translated = !string.IsNullOrEmpty(l.Dst) && l.Dst != l.Src && l.Dst != l.Shown;
        if (editor is not null)
        {
            text.Children.Add(Gap(editor, 3, top: true));
            return text;
        }
        text.Children.Add(Gap(FixViews.LineText(l, translated ? 13 : 15, translated ? Palette.Secondary : Palette.Ink), 3, top: true));
        if (translated) text.Children.Add(Gap(Ui.Text(l.Dst!, 15, Palette.Ink), 2, top: true));
        var hasFixes = revert is not null && (l.Fixes ?? []).Any(f => f.Applied);
        if (hasFixes || edit is not null)
        {
            var words = FixViews.FixedWords(l, revert ?? (_ => { }), edit);
            words.Visibility = open && hasFixes ? Visibility.Visible : Visibility.Collapsed;
            text.Children.Add(words);
            if (!open)
            {
                text.MouseEnter += (_, _) => words.Visibility = Visibility.Visible;
                text.MouseLeave += (_, _) => words.Visibility = Visibility.Collapsed;
            }
        }
        return text;
    }

    /// Your own line (SpeakerViews.swift › MeTag): said with the talk key, so what the other side
    /// heard was its translation; 你 and an outlined 同传.
    static FrameworkElement MeTag(string who, Brush? ink)
    {
        var tag = Ui.Row(5, Ui.Text(who, 12, ink ?? Palette.AccentText, FontWeights.SemiBold, wrap: false), new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x73, 0x1F, 0x4F, 0xD8)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Text(L("同传"), 10, Palette.AccentText, wrap: false),
        });
        tag.ToolTip = L("按住说话键说的，对方听到的是译文");
        return tag;
    }

    /// 现场 / 线上 (SpeakerViews.swift › PlaceTag): the room's filled, the PC's outlined.
    internal static FrameworkElement PlaceTag(TranscriptLine l)
    {
        var room = l.Via == "room";
        return new Border
        {
            Background = room ? Palette.Mica : Brushes.Transparent, BorderBrush = room ? Brushes.Transparent : Palette.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 1), VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Text(Places.Place(l), 11, Palette.Secondary, wrap: false),
            ToolTip = room ? L("会议室的麦克风听到的") : L("电脑里放出来的"),
        };
    }

    /// 这样改对吗？ for the first name waiting.
    FrameworkElement? AskCard((TranscriptLine Line, LineFix Fix, int Position, int Of)? asking)
    {
        if (asking is not { } a || app.Listen.SessionId is not { } id) return null;
        var card = FixViews.ConfirmCard(a.Line, a.Fix, a.Of, yes => app.Fixes.Answer(a.Fix, yes, id), () => app.Fixes.Later(a.Fix, id));
        card.Margin = new Thickness(14, 0, 14, 10);
        return card;
    }

    /// Spec 015: who can see this window (anyone the screen is shared with), and when the notes
    /// change next.
    FrameworkElement Footer()
    {
        var left = Ui.Row(8, Ui.Icon(Icons.Eye, 16, Palette.Secondary), Ui.Text("Esta janela aparece quando você compartilha a tela.", 12, Palette.Secondary, wrap: false));
        Detach(dueText);
        dueText.FontSize = 12; dueText.Foreground = Palette.Secondary; dueText.VerticalAlignment = VerticalAlignment.Center;
        var row = Ui.Spread(left, dueText);
        row.Height = 40;
        row.Margin = new Thickness(18, 0, 14, 2);
        return new Border { BorderBrush = Palette.StrokeSoft, BorderThickness = new Thickness(0, 1, 0, 0), Child = row };
    }

    // MARK: The subtitle bar

    FrameworkElement SubtitleFrame()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(header, 1);
        header.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(live);
        grid.Children.Add(header);
        return Ui.Floating(new Border { Padding = new Thickness(22, 14, 14, 16), Child = grid }, new SolidColorBrush(Color.FromArgb(0xF2, 0x0B, 0x1B, 0x3F)), 16, dark: true);
    }

    /// The bar as on the Mac: who and the original on one small line, the translation big and bold.
    FrameworkElement SubtitleLine()
    {
        var listen = app.Listen;
        var session = listen.SessionId is { } id ? app.Store.Get(id) : null;
        var line = session?.Lines.LastOrDefault();
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        // Asked to end: the one time the bar carries buttons, as the call window's card does.
        if (listen.Listening && app.ConfirmingEnd)
        {
            text.Children.Add(Ui.Text(L("结束这场会议？"), 15, Brushes.White, FontWeights.Bold));
            text.Children.Add(Gap(Ui.Text(ConfirmEndDetail(), 12, Palette.NightText), 2, top: true));
            // On the dark bar the ink button would vanish: 结束会议 takes the 结束 button's pale look.
            var buttons = Ui.Row(8, Ui.Button(L("继续记录"), app.CancelStop, height: 32), Ui.Button(L("结束会议"), () => _ = app.StopListening(), Ui.Kind.Pale, Icons.Stop, 32, iconFill: true));
            buttons.Margin = new Thickness(0, 8, 0, 0);
            text.Children.Add(buttons);
            return text;
        }
        // The subtitle bar has no room for buttons: it says what will happen (the Mac's notice).
        if (listen.Listening && app.Ending is not null)
        {
            Detach(endingNotice);
            endingNotice.Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xA5, 0x8C));
            endingNotice.Margin = new Thickness(0, 0, 0, 4);
            text.Children.Add(endingNotice);
            Tick();
        }
        if (line is null)
            text.Children.Add(Ui.Text(listen.Listening ? L("等有人说话") : "A legenda aparece aqui durante a chamada", 15, Palette.NightText));
        else
        {
            // Spec 012: by name where the voice has one.
            var who = line.Speaker == "me" ? L("你 · 同传")
                : app.Settings.SpeakerVoices ? app.Store.Read(session!.Id, s => SpeakerNames.Lines(s.Lines, SpeakerNames.Of(s)).GetValueOrDefault(line.Id)) : null;
            var top = new TextBlock { FontFamily = Palette.Font, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.NightText };
            if (who is not null) top.Inlines.Add(new System.Windows.Documents.Run(who + "  ") { Foreground = NightAccent });
            if (line.Dst is not null && line.Dst != line.Src) top.Inlines.Add(new System.Windows.Documents.Run(line.Shown));
            if (top.Inlines.Count > 0) text.Children.Add(top);
            text.Children.Add(Gap(Ui.Text(line.Dst ?? line.Shown, app.Settings.SubtitleSize, Brushes.White, FontWeights.Bold), 4, top: true));
        }
        return text;
    }

    // MARK: Bits

    static T Gap<T>(T e, double size, bool top = false) where T : FrameworkElement
    {
        e.Margin = top ? new Thickness(0, size, 0, 0) : new Thickness(size, 0, 0, 0);
        return e;
    }

    /// A header button at the Mac's size: 13 px label, 10 px sides.
    static Button Snug(Button b)
    {
        b.Padding = new Thickness(10, 0, 10, 0);
        if (b.Content is StackPanel { Children: var kids })
            foreach (var t in kids.OfType<TextBlock>()) { t.FontSize = 13; t.Margin = new Thickness(t.Margin.Left > 0 ? 6 : 0, 0, 0, 0); }
        return b;
    }

    /// Quiet text that acts on press, with room around it for the pointer (40 px tall): Detalhes,
    /// Mostrar / Recolher. Marked handled, so the window doesn't start a drag instead.
    static Border Pressable(TextBlock label, Action act)
    {
        var area = new Border { Background = Brushes.Transparent, Padding = new Thickness(0, 11, 4, 11), Cursor = Cursors.Hand, Child = label, HorizontalAlignment = HorizontalAlignment.Left };
        area.MouseLeftButtonDown += (_, e) => { e.Handled = true; act(); };
        area.MouseEnter += (_, _) => { label.TextDecorations = TextDecorations.Underline; label.Foreground = Palette.Ink; };
        area.MouseLeave += (_, _) => { label.TextDecorations = null; label.Foreground = Palette.Secondary; };
        return area;
    }

    static FrameworkElement Bullet(string text)
    {
        var dock = new DockPanel();
        var dot = Ui.Text("·", 14, Palette.Body, wrap: false);
        dot.Width = 12;
        DockPanel.SetDock(dot, Dock.Left);
        dock.Children.Add(dot);
        dock.Children.Add(Ui.Text(text, 14, Palette.Body));
        return dock;
    }

    /// A to-do: an empty box (notes are read-only here), the task, and who has it.
    internal static FrameworkElement Todo(NoteItem todo)
    {
        var dock = new DockPanel();
        var box = new Border { Width = 16, Height = 16, BorderBrush = Palette.Secondary, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 2, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(box, Dock.Left);
        dock.Children.Add(box);
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, FontFamily = Palette.Font, Foreground = Palette.Ink };
        text.Inlines.Add(new System.Windows.Documents.Run(todo.Text));
        if (todo.OwnerShown is { } owner) text.Inlines.Add(new System.Windows.Documents.Run($" · {owner}") { Foreground = Palette.Secondary });
        dock.Children.Add(text);
        return dock;
    }
}
