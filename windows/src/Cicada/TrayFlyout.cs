using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static Cicada.Strings;

namespace Cicada.App;

/// Left-click on the tray icon: a shortcut (spec 015, parte C). It rises above the notification
/// area and goes away when it loses focus. While listening it covers the call window for a moment,
/// and says so with "Mostrar a janela da chamada".
sealed class TrayFlyout : Window
{
    readonly Controller app;
    readonly ContentControl body = new();
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    DateTime hiddenAt;
    // Rebuilt only when what it shows changes: a rebuild between pressing and releasing a button
    // loses the click, and Changed fires on every line heard. The time and the countdown tick alone.
    string? shownKey;
    TextBlock? statusText, endingText;
    List<Connections.Row>? rows;
    DateTime rowsAt;

    public TrayFlyout(Controller app)
    {
        this.app = app;
        // The Mac panel's 16-point corners and soft shadow (Ui.Floating), so a transparent window.
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize;
        Width = 360 + 2 * Ui.ShadowRoom; SizeToContent = SizeToContent.Height; FontFamily = Palette.Font; Title = L("知了");
        Content = Ui.Floating(body, Palette.Surface);
        Deactivated += (_, _) => { Hide(); hiddenAt = DateTime.UtcNow; };
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Hide(); };
        SizeChanged += (_, _) => Anchor();
        clock.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) => { if (IsVisible) clock.Start(); else clock.Stop(); };
    }

    /// Opens, or closes when it is already open (a second click on the icon). A click that just
    /// closed it by taking focus away doesn't reopen it straight away.
    public void Toggle()
    {
        if (IsVisible) { Hide(); return; }
        if ((DateTime.UtcNow - hiddenAt).TotalMilliseconds < 300) return;
        app.PanelOpened();
        Rows(fresh: true);
        shownKey = null;
        Refresh();
        Show();
        Anchor();
        Activate();
    }

    /// Next to the notification area, on whichever edge the taskbar is.
    void Anchor()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left > 0 ? area.Left + 12 - Ui.ShadowRoom : area.Right - ActualWidth - 12 + Ui.ShadowRoom;
        Top = area.Top > 0 ? area.Top + 12 - Ui.ShadowRoom : area.Bottom - ActualHeight - 12 + Ui.ShadowRoom;
    }

    /// The Conexões, again every few seconds: a device or a key that changed shows without a store change.
    List<Connections.Row> Rows(bool fresh = false)
    {
        if (fresh || rows is null || (DateTime.UtcNow - rowsAt).TotalSeconds >= 5)
        {
            rows = Connections.Build(app.ConnectionFacts());
            rowsAt = DateTime.UtcNow;
        }
        return rows;
    }

    public void Refresh()
    {
        var key = Key();
        if (key != shownKey || body.Content is null)
        {
            shownKey = key;
            body.Content = Build();
        }
        Tick();
    }

    string Key()
    {
        var r = Rows();
        var s = app.Settings;
        var u = app.Updates.Available;
        return string.Join("|", app.Listen.Listening, app.Listen.SessionId, app.AutoEnded, app.Ending is not null, app.NotesVisible,
            u?.Version, u?.Setup is null, app.UpdateProgress is { } p ? (int)(p * 100) : -1, app.UpdateFailure, app.UpdatePageOpened,
            app.AIProblem()?.Title, app.AIProblem()?.Detail, s.Target, app.ActivePrep?.Id, s.Speak, Endpoints.Cable() is not null, app.Ling.HasKey,
            PushToTalk.Label, app.Speak.Target, app.HybridMicDenied, app.SetupLeft, HomeState.Worst(r), r.Any(x => x.State == Connections.State.Fail));
    }

    /// The time under the name and the meeting's countdown, without a rebuild.
    void Tick()
    {
        if (statusText is not null) statusText.Text = TrayText.Status(ListeningFor(), app.AutoEnded, app.SetupLeft, Rows());
        if (endingText is not null && app.Ending is { } p) endingText.Text = LF("%lld 秒后结束会议并整理纪要", Controller.EndingLeft(p));
    }

    double? ListeningFor() => app.Listen.Listening && app.Listen.SessionId is { } sid && app.Store.Get(sid) is { } live
        ? (DateTimeOffset.Now - live.StartedAt).TotalSeconds : null;

    void Do(Action act) { Hide(); act(); }

    // The shortcut (015, parte C): the name and how it stands, the one thing to do, the language of
    // the translation, the interview in use, the key to hold, then the main window and Sair. The
    // microphone is in the call window; what shows while listening is in Configurações › Ao ouvir.
    FrameworkElement Build()
    {
        var listen = app.Listen;
        var s = app.Settings;
        var r = Rows();
        var stack = new StackPanel { Margin = new Thickness(18, 18, 18, 18) };
        endingText = null;

        var listening = ListeningFor() is not null;
        statusText = Ui.Text(TrayText.Status(ListeningFor(), app.AutoEnded, app.SetupLeft, r), 13, Palette.Secondary, wrap: false);
        System.Windows.Documents.Typography.SetNumeralAlignment(statusText, FontNumeralAlignment.Tabular);
        var worst = app.SetupLeft > 0 ? Connections.State.Fail : HomeState.Worst(r);
        var status = Ui.Row(6, listening ? Ui.LiveDot(6) : Ui.Dot(SettingsView.StateColor(worst), 6), statusText);
        stack.Children.Add(Ui.Row(12, AppIcon.Small(40), Ui.Stack(1, Ui.Text(L("知了"), 17, Palette.Ink, Palette.Strong, wrap: false), status)));

        // A newer release (the Mac's UpdateBanner), right under the header: Cicada downloads the
        // installer, checks it and opens it.
        if (app.Updates.Available is { } update)
        {
            var size = update.Size > 0 ? $"{update.Size / 1_048_576.0:0} MB · " : "";
            var detail = app.UpdateProgress is { } p0 ? LF("正在下载 %@：%lld%%", update.Version, (long)(p0 * 100))
                : app.UpdateFailure is { } f ? (app.UpdatePageOpened ? LF("没能自动更新：%@。已打开下载页", f) : LF("没能自动更新：%@", f))
                : size + SettingsView.UpdateHint(update);
            var text = Ui.Stack(2, Ui.Text(LF("新版本 %@", update.Version), 13, Palette.Ink, Palette.Strong, wrap: false),
                                Ui.Text(detail, 11, Palette.Secondary),
                                Ui.LinkText(L("更新说明"), () => Do(app.OpenReleaseNotes), 11));
            var download = Ui.Button(update.Setup is null ? L("下载") : app.UpdateFailure is null ? L("安装") : L("重试"), app.InstallUpdate, Ui.Kind.Primary, height: 30);
            download.IsEnabled = app.UpdateProgress is null;
            var dock = new DockPanel();
            DockPanel.SetDock(download, Dock.Right);
            download.VerticalAlignment = VerticalAlignment.Center; download.Margin = new Thickness(10, 0, 0, 0);
            var dot = Ui.Dot(Palette.Live, 7);
            dot.Margin = new Thickness(0, 5, 8, 0); dot.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(dot, Dock.Left);
            dock.Children.Add(download); dock.Children.Add(dot); dock.Children.Add(text);
            stack.Children.Add(Strip(dock, 14));
        }

        // The AI service needs the user (can't reach it, the key, money, a model gone or deaf; the
        // Mac's AIServiceStrip). On Windows the service hears too, so it comes before Começar a ouvir.
        if (app.AIProblem() is { } ai)
            stack.Children.Add(Strip(Fix(Ui.Stack(2, Ui.Text(ai.Title, 13, Palette.AccentText, Palette.Strong), Ui.Text(ai.Detail, 11, Palette.Secondary)),
                                         L("打开设置"), app.ShowAISettings), 14));

        // The one thing to do
        var main = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
        if (listen.Listening && app.Ending is { } p)
        {
            // About to end by itself (MeetingEndingStrip, compact): the panel takes no focus either.
            endingText = Ui.Text(LF("%lld 秒后结束会议并整理纪要", Controller.EndingLeft(p)), 12, Palette.Secondary);
            var strip = Ui.Stack(3, Ui.Text(app.EndingTitle(p), 13, Palette.Ink, FontWeights.Bold), endingText);
            var keep = Ui.Row(8, Ui.Button(L("继续记录"), app.KeepRecording, Ui.Kind.Primary, height: 40),
                              Ui.Button(L("现在结束"), () => { Hide(); _ = app.StopListening(); }, height: 40));
            keep.Margin = new Thickness(0, 8, 0, 0);
            strip.Children.Add(keep);
            main.Children.Add(new Border { Background = Palette.AccentPale, CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10), Child = strip });
        }
        if (listen.Listening)
        {
            // Two lines: "Mostrar a janela da chamada" doesn't fit half the panel.
            var showing = app.NotesVisible;
            var show = Ui.Button(showing ? "Esconder a janela da chamada" : "Mostrar a janela da chamada", () => Do(app.ToggleNotes),
                                 showing ? Ui.Kind.Standard : Ui.Kind.Primary, Icons.Notes, 44);
            var end = Ui.Button("Encerrar", () => Do(app.RequestStop), Ui.Kind.Pale, Icons.Stop, 44, iconFill: true);
            show.HorizontalAlignment = end.HorizontalAlignment = HorizontalAlignment.Stretch;
            end.Margin = new Thickness(0, 8, 0, 0);
            main.Children.Add(show); main.Children.Add(end);
        }
        else
        {
            var label = Ui.Row(10, Ui.Dot(Palette.Live, 8), Ui.Text("Começar a ouvir", 15, Brushes.White, Palette.Strong, wrap: false), DarkKey(Hotkey.Label.Replace('+', ' ')));
            var start = new Button { Content = label, Height = 48, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Palette.Ink, BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Center };
            start.Template = Surface(12, dim: true);
            start.Click += (_, _) => Do(() => _ = app.ToggleListening());
            System.Windows.Automation.AutomationProperties.SetName(start, "Começar a ouvir");
            main.Children.Add(start);
        }
        stack.Children.Add(main);

        // The room mic Windows won't give: the PC's side keeps recording (the toast said so too).
        if (listen.Listening && app.HybridMicDenied)
            stack.Children.Add(Strip(Fix(Ui.Stack(2, Ui.Text(L("听会议室要先允许麦克风"), 13, Palette.AccentText, Palette.Strong), Ui.Text(L("电脑声音照常在记"), 11, Palette.Secondary)),
                                         L("去设置"), () => Controller.Open("ms-settings:privacy-microphone")), 10));

        // The choices people look at before a meeting
        var spoken = Languages.Targets.FirstOrDefault(t => t.Code == Languages.FromSystem(System.Globalization.CultureInfo.CurrentUICulture.Name))?.Code;
        var target = s.Target == "system" ? spoken ?? "zh-Hans" : s.Target;
        stack.Children.Add(Gap(ChoiceRow("Traduzir para", Ui.TargetName(target), s.Target == "system" ? L("跟随系统") : null, Ui.TargetOptions(), s.Target, app.SetTarget), 12));
        if (app.ActivePrep is { } prep)
        {
            var id = prep.Id;
            var name = prep.Role.Length > 0 ? $"{prep.Company} · {prep.Role}" : prep.Company;
            stack.Children.Add(Gap(LinkRow("Entrevista", name, "Ver a preparação", () => Do(() => app.ShowMain("preparar", id))), 8));
        }

        // The key to hold, or what the translated voice still needs
        stack.Children.Add(Rule());
        var ready = s.Speak && Endpoints.Cable() is not null && app.Ling.HasKey;
        if (ready)
        {
            // The sentence names the key, so no keycap beside it.
            var mic = Ui.Icon(Icons.Mic, 18, Palette.Secondary);
            mic.Margin = new Thickness(0, 0, 10, 0); mic.VerticalAlignment = VerticalAlignment.Center;
            var line = new DockPanel();
            DockPanel.SetDock(mic, Dock.Left);
            line.Children.Add(mic); line.Children.Add(Ui.Text(TrayText.Talk(PushToTalk.Label, app.Speak.Target), 14, Palette.Ink));
            stack.Children.Add(line);
        }
        else
        {
            var what = Ui.Text(s.Speak ? "A voz traduzida ainda não está pronta" : "A voz traduzida está desligada", 14, Palette.Body);
            what.VerticalAlignment = VerticalAlignment.Center;
            stack.Children.Add(Ui.Spread(what, Ui.LinkText(s.Speak ? "Configurar" : "Ligar", () => Do(() => { app.ShowSettings(); app.SettingsPage("speak"); }), 13)));
        }

        // Two buttons along the bottom
        stack.Children.Add(Rule());
        var foot = new Grid();
        foot.ColumnDefinitions.Add(new ColumnDefinition());
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        foot.ColumnDefinitions.Add(new ColumnDefinition());
        var open = Ui.Button("Abrir o Copiloto", () => Do(() => app.ShowMain()), Ui.Kind.Standard, Icons.Home, 44);
        var quit = Ui.Button("Sair", () => Do(() => _ = app.Quit()), Ui.Kind.Standard, Icons.Power, 44);
        open.HorizontalAlignment = quit.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(quit, 2);
        foot.Children.Add(open); foot.Children.Add(quit);
        stack.Children.Add(foot);
        return stack;
    }

    /// A pale strip under the header: what is wrong, and the button that fixes it.
    static Border Strip(UIElement child, double top) =>
        new() { Background = Palette.AccentPale, CornerRadius = new CornerRadius(9), Padding = new Thickness(10), Margin = new Thickness(0, top, 0, 0), Child = child };

    DockPanel Fix(UIElement text, string label, Action act)
    {
        var button = Ui.Button(label, () => Do(act), Ui.Kind.Primary, height: 30);
        button.VerticalAlignment = VerticalAlignment.Center; button.Margin = new Thickness(10, 0, 0, 0);
        var dock = new DockPanel();
        DockPanel.SetDock(button, Dock.Right);
        dock.Children.Add(button); dock.Children.Add(text);
        return dock;
    }

    static FrameworkElement Gap(FrameworkElement e, double top) { e.Margin = new Thickness(e.Margin.Left, top, e.Margin.Right, e.Margin.Bottom); return e; }

    static FrameworkElement Rule() => new Border { Height = 1, Background = Palette.Line, Margin = new Thickness(0, 16, 0, 16) };

    /// The shortcut inside the ink button: a keycap drawn for a dark ground.
    static FrameworkElement DarkKey(string keys) => new Border
    {
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
        Padding = new Thickness(6, 1, 6, 2), Child = Ui.Text(keys, 12, Palette.NightText, wrap: false),
    };

    /// A grey row: what it is on the left in grey, the value in ink (cut short when long), and the
    /// mark on the right.
    static Button GreyRow(string label, FrameworkElement value, FrameworkElement mark, string name)
    {
        var text = Ui.Text(label, 13, Palette.Secondary, wrap: false);
        text.MinWidth = 76; text.Margin = new Thickness(0, 0, 12, 0); text.VerticalAlignment = VerticalAlignment.Center;
        value.VerticalAlignment = VerticalAlignment.Center;
        var dock = new DockPanel();
        DockPanel.SetDock(text, Dock.Left); DockPanel.SetDock(mark, Dock.Right);
        dock.Children.Add(text); dock.Children.Add(mark); dock.Children.Add(value);
        var b = new Button { Content = dock, Height = 52, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 0, 14, 0), Background = Palette.Mica, BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        b.Template = Surface(12, dim: false);
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        return b;
    }

    /// The choice in a grey row, with maybe a pale tag; a click opens the choices.
    FrameworkElement ChoiceRow(string label, string value, string? tag, IEnumerable<(string value, string label)> options, string selected, Action<string> changed)
    {
        var shown = Ui.Row(8, Ui.Text(value, 15, Palette.Ink, wrap: false));
        if (tag is not null) shown.Children.Add(Gap2(Ui.Badge(tag)));
        Button? b = null;
        b = GreyRow(label, shown, Ui.Icon(Icons.Chevron, 14, Palette.Secondary, stroke: 1.6), $"{label} {value}");
        b.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, FontFamily = Palette.Font, MinWidth = b.ActualWidth };
            foreach (var (v, text) in options)
            {
                var item = new MenuItem { Header = text, IsCheckable = true, IsChecked = v == selected };
                item.Click += (_, _) => { changed(v); Refresh(); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        return b;
        static FrameworkElement Gap2(FrameworkElement e) { e.Margin = new Thickness(8, 0, 0, 0); return e; }
    }

    /// A grey row that opens a page: the interview in use, which opens its preparation.
    static FrameworkElement LinkRow(string label, string value, string name, Action open)
    {
        var b = GreyRow(label, Ui.Text(value, 15, Palette.Ink, wrap: false), Ui.Icon(Icons.Arrow, 14, Palette.Secondary, stroke: 1.6), $"{label} {value}. {name}");
        b.ToolTip = name;
        b.Click += (_, _) => open();
        return b;
    }

    /// A button surface with the bound background and border; hover darkens or dims it. The theme's
    /// Button style aligns left, so every button built on it says Stretch itself.
    static ControlTemplate Surface(double radius, bool dim)
    {
        var t = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "bg");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        foreach (var (dp, path) in new[] { (Border.BackgroundProperty, "Background"), (Border.BorderBrushProperty, "BorderBrush"), (Border.BorderThicknessProperty, "BorderThickness"), (Border.PaddingProperty, "Padding") })
            border.SetBinding(dp, new System.Windows.Data.Binding(path) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetBinding(ContentPresenter.HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalContentAlignment") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        t.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        if (dim) hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.9));
        else hover.Setters.Add(new Setter(Border.BackgroundProperty, Palette.Selected, "bg"));
        t.Triggers.Add(hover);
        return t;
    }
}
