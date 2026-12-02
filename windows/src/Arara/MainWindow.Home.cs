using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using static Arara.Strings;

namespace Arara.App;

// Fork (spec 015, parte B): the main window's menu and its Início. The menu stays on the left on
// every page; at its foot, the way to start listening (or back to the call window while listening)
// and how the Conexões stand. The Início says whether the call can start and what needs a look,
// with the interview in use and the last meetings. Texts are the fork's Portuguese, not L() keys.
sealed partial class MainWindow
{
    /// "inicio", "preparar", "reunioes", "estudar" or "configuracoes".
    string page;
    string filter = MeetingList.All;
    readonly ContentControl pageHost = new();
    readonly ContentControl filterHost = new();
    readonly Grid meetings = new();
    readonly StackPanel navItems = new();
    readonly ContentControl navFoot = new();
    // Rebuilt only when what they say changes: a rebuild between press and release loses the click.
    string? navKey, footKey, homeKey;
    TextBlock? footClock, homeClock, homeCall;
    FrameworkElement? homeView;
    // Made the first time Configurações opens; it keeps its section and what is being typed.
    SettingsView? settingsView;
    // The Conexões read devices, keys and the vault: at most once every few seconds.
    List<Connections.Row>? links;
    DateTime rowsAt;

    static readonly (string Id, string Icon, string Label)[] Pages =
        [("inicio", Icons.Home, "Início"), ("preparar", Icons.Clipboard, "Preparar entrevista"), ("reunioes", Icons.Notes, "Reuniões"), ("estudar", Icons.Bulb, "Estudar"), ("configuracoes", Icons.Gear, "Configurações")];

    /// The page the menu shows, for the debug pipe.
    public string Page => page;

    static string PageOf(string to) => Pages.Any(p => p.Id == to) ? to : "inicio";

    /// A page of the menu, with a meeting chosen on Reuniões or a preparation on Preparar.
    public void ShowPage(string to, string? id = null)
    {
        page = PageOf(to);
        if (id is not null && page == "reunioes") Choose(id);
        if (id is not null && page == "preparar") ChoosePrep(id);
        Fill();
    }

    /// Configurações at one of its sections (Conexões is "start").
    public void SettingsAt(string id)
    {
        ShowPage("configuracoes");
        settingsView?.Show(id);
    }

    /// The settings page once it was opened (the debug pipe's preview and talkkey).
    public SettingsView? OpenSettings => settingsView;

    void ShowSettingsPage()
    {
        settingsView ??= new SettingsView(app);
        if (pageHost.Content != settingsView) pageHost.Content = settingsView;
    }

    List<Connections.Row> Rows(bool fresh = false)
    {
        if (fresh || links is null || (DateTime.UtcNow - rowsAt).TotalSeconds >= 5)
        {
            links = Connections.Build(app.ConnectionFacts());
            rowsAt = DateTime.UtcNow;
        }
        return links;
    }

    void Tick()
    {
        var listening = app.Listen.Listening && app.Listen.SessionId is { } id ? app.Store.Get(id) : null;
        var clock = listening is null ? null : "Ouvindo · " + Languages.Clock((DateTimeOffset.Now - listening.StartedAt).TotalSeconds);
        if (clock is not null && footClock is not null) footClock.Text = clock;
        if (clock is not null && homeClock is not null) homeClock.Text = clock;
        // The call line's words ("sem som da chamada há 12 s") change every second: set in place.
        if (listening is not null && homeCall is not null) homeCall.Text = CallWindowText.CallLabel(app.LiveLine().Text);
        // A device or a key that changed shows within a few seconds, without a store change.
        if ((DateTime.UtcNow - rowsAt).TotalSeconds >= 5) { Rows(fresh: true); Nav(); if (page == "inicio") ShowHome(); }
    }

    // MARK: The menu

    FrameworkElement NavPane()
    {
        var brand = Ui.Row(10, AppIcon.Small(32), Ui.Text(L("Arara"), 15, Palette.Ink, FontWeights.Bold, wrap: false));
        brand.Margin = new Thickness(8, 4, 8, 20);
        var dock = new DockPanel { Margin = new Thickness(14, 20, 14, 16) };
        DockPanel.SetDock(brand, Dock.Top);
        DockPanel.SetDock(navFoot, Dock.Bottom);
        dock.Children.Add(brand); dock.Children.Add(navFoot); dock.Children.Add(navItems);
        AutomationProperties.SetName(navItems, "Menu principal");
        return new Border { Background = Palette.Subtle, Child = dock };
    }

    void Nav()
    {
        if (navKey != page)
        {
            navKey = page;
            navItems.Children.Clear();
            foreach (var (id, icon, label) in Pages) navItems.Children.Add(NavItem(id, icon, label));
            navItems.Children.Add(ManualItem());
        }
        Foot();
    }

    /// Spec 018: the manual has its own line in the menu, under Configurações. It isn't a page:
    /// the click opens the PDF.
    public const string ManualLabel = "Manual de uso";

    Button ManualItem()
    {
        var b = MenuRow(Icons.Book, ManualLabel, false, app.OpenManual);
        b.ToolTip = "Instalação, ligações de áudio e uso, passo a passo (PDF)";
        return b;
    }

    Button NavItem(string id, string icon, string label)
    {
        var b = MenuRow(icon, label, id == page, () => ShowPage(id));
        if (id == page) AutomationProperties.SetItemStatus(b, "página atual");
        return b;
    }

    Button MenuRow(string icon, string label, bool on, Action click)
    {
        var b = new Button
        {
            Content = Ui.Row(12, Ui.Icon(icon, 20, on ? Palette.Ink : Palette.Body), Ui.Text(label, 15, on ? Palette.Ink : Palette.Body, on ? FontWeights.Bold : FontWeights.Normal, wrap: false)),
            Height = 44, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 0, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = on ? Palette.Surface : Brushes.Transparent, BorderBrush = on ? Palette.Stroke : Brushes.Transparent, BorderThickness = new Thickness(1),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        b.Template = RowTemplate();
        b.Click += (_, _) => click();
        AutomationProperties.SetName(b, label);
        return b;
    }

    /// The menu's foot: "Começar a ouvir" (not on the Início, which has the big one), or back to the
    /// call window while listening; then how the Conexões stand, which opens them.
    void Foot()
    {
        var listening = app.Listen.Listening;
        var r = Rows();
        var key = $"{page}|{listening}|{HomeState.Status(r)}|{HomeState.Worst(r)}|{app.Settings.Theme}|{app.ThemeWaiting}";
        if (key == footKey) return;
        footKey = key;
        footClock = null;
        var stack = new StackPanel();
        stack.Children.Add(ThemePicker());
        if (listening) stack.Children.Add(Wide(ListeningButton(44, 14, out footClock)));
        else if (page != "inicio") stack.Children.Add(Wide(StartButton(44, 15, keys: false)));
        var status = new Button
        {
            Content = Ui.Row(8, Ui.Dot(SettingsView.StateColor(HomeState.Worst(r)), 8), Ui.Text(HomeState.Status(r), 13, Palette.Body, wrap: false)),
            Height = 40, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Ver as conexões",
        };
        status.Template = RowTemplate();
        status.Click += (_, _) => OpenConnections();
        AutomationProperties.SetName(status, $"{HomeState.Status(r)}. Ver as conexões");
        stack.Children.Add(status);
        navFoot.Content = stack;
    }

    /// Spec 020: the theme at hand at the menu's foot, as in Configurações › Idioma e tema.
    FrameworkElement ThemePicker()
    {
        var label = Ui.Text(app.ThemeWaiting ? "Tema: muda quando a chamada acabar" : "Tema", 12, Palette.Secondary);
        label.Margin = new Thickness(4, 0, 0, 6);
        var choice = Ui.Segmented([(ThemeChoice.System, "Windows"), (ThemeChoice.Light, "Claro"), (ThemeChoice.Dark, "Escuro")],
            ThemeChoice.Parse(app.Settings.Theme), app.SetTheme, fill: true, height: 28, pad: 4);
        choice.ToolTip = "Windows: segue o modo claro ou escuro do Windows";
        AutomationProperties.SetName(choice, "Tema");
        return new StackPanel { Margin = new Thickness(0, 0, 0, 12), Children = { label, choice } };
    }

    /// The ink button with the live dot: "Começar a ouvir", and the shortcut on the big one.
    Button StartButton(double height, double size, bool keys)
    {
        var label = Ui.Row(10, Ui.Dot(Palette.Live, height >= 48 ? 10 : 8), Ui.Text("Começar a ouvir", size, Palette.OnPrimary, FontWeights.Bold, wrap: false));
        if (keys) label.Children.Add(Spaced(DarkKey(Hotkey.Label.Replace('+', ' ')), 10));
        return Dark(label, height, () => _ = app.ToggleListening(), "Começar a ouvir");
    }

    /// While listening: the time, and a click shows the call window.
    Button ListeningButton(double height, double size, out TextBlock clock)
    {
        clock = Ui.Text("Ouvindo", size, Palette.OnPrimary, FontWeights.Bold, wrap: false);
        System.Windows.Documents.Typography.SetNumeralAlignment(clock, FontNumeralAlignment.Tabular);
        var b = Dark(Ui.Row(10, Ui.LiveDot(8), clock), height, app.ShowNotes, "Mostrar a janela da chamada");
        b.ToolTip = "Mostrar a janela da chamada";
        return b;
    }

    static Button Wide(Button b) { b.HorizontalAlignment = HorizontalAlignment.Stretch; return b; }

    static Button Dark(UIElement content, double height, Action click, string name)
    {
        var b = new Button
        {
            Content = content, Height = height, Padding = new Thickness(height >= 48 ? 22 : 16, 0, height >= 48 ? 22 : 16, 0), Background = Palette.Primary, BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand,
        };
        b.Template = Ui.Template(plain: false, radius: 12);
        b.Click += (_, _) => click();
        AutomationProperties.SetName(b, name);
        return b;
    }

    /// The shortcut inside the ink button: a keycap in the button's text colour, a touch faded
    /// (spec 020: the button is navy on light and pale blue on dark).
    static FrameworkElement DarkKey(string keys) => new Border
    {
        BorderBrush = Palette.OnPrimary, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Opacity = 0.7,
        Padding = new Thickness(7, 1, 7, 2), Child = Ui.Text(keys, 12, Palette.OnPrimary, wrap: false), VerticalAlignment = VerticalAlignment.Center,
    };

    /// Conexões, the first section of Configurações.
    void OpenConnections() => SettingsAt("start");

    /// "Resolver": the first steps' test, or the section of Configurações that fixes it.
    void Resolve(Connections.Row r)
    {
        if (r.Page.StartsWith("onboarding:") && int.TryParse(r.Page["onboarding:".Length..], out var step)) { app.ShowOnboarding(step); return; }
        SettingsAt(r.Page);
    }

    // MARK: Início

    void ShowHome()
    {
        var listening = app.Listen.Listening;
        var r = Rows();
        var prep = app.ActivePrep;
        var now = DateTimeOffset.Now;
        var recent = app.Store.All().Take(3).ToList();
        var voices = app.Settings.SpeakerVoices;
        // The call line's colour while listening; its words are set by Tick, they change every second.
        var call = listening ? app.LiveLine().State.ToString() : "";
        var key = string.Join("|", listening, call, app.SetupLeft, prep?.Id, app.Settings.Target, app.MicOn,
            string.Join(",", r.Select(x => $"{x.Id}:{x.State}:{x.Detail}")),
            string.Join(",", recent.Select(s => $"{s.Id}:{SessionStore.DisplayTitle(s)}:{MeetingList.Company(s)}:{MeetingList.Line(s, now, IsLive(s), voices, day: true)}")));
        if (key == homeKey && homeView is not null && pageHost.Content == homeView) return;
        homeKey = key;
        homeClock = homeCall = null;
        var body = new StackPanel { MaxWidth = 960, Margin = new Thickness(48, 44, 48, 48) };
        body.Children.Add(Ui.Text(HomeState.Title(listening, r), 30, Palette.Ink, FontWeights.Bold));
        var line = new TextBlock { FontSize = 15, Foreground = Palette.Secondary, TextWrapping = TextWrapping.Wrap, FontFamily = Palette.Font, Margin = new Thickness(0, 6, 0, 0) };
        line.Inlines.Add(new Run(HomeState.Line(r) + " "));
        line.Inlines.Add(Link("Ver conexões", OpenConnections));
        body.Children.Add(line);
        // The first run with a red step (the AI key): its checklist in place of the button. With
        // only the tour left (the test sound, the sample), the button, and the steps under it.
        var firstRun = !listening && app.SetupLeft > 0;
        if (firstRun && HomeState.Blocked(r)) body.Children.Add(Spaced(Checklist(), 24, top: true));
        else
        {
            body.Children.Add(Spaced(StartCard(listening), 24, top: true));
            if (firstRun) body.Children.Add(Spaced(Checklist(), 16, top: true));
        }
        var pair = new Grid { Margin = new Thickness(0, 24, 0, 0) };
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        var attention = AttentionCard(r);
        Grid.SetColumn(attention, 2);
        pair.Children.Add(PrepCard(prep)); pair.Children.Add(attention);
        body.Children.Add(pair);
        body.Children.Add(Spaced(RecentCard(recent, now, voices), 24, top: true));
        pageHost.Content = homeView = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };
        Tick();
    }

    bool IsLive(Session s) => app.Listen.Listening && app.Listen.SessionId == s.Id;

    static Border HomeCard(UIElement child, Thickness? padding = null) => new()
    {
        Background = Palette.Surface, BorderBrush = Palette.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
        Padding = padding ?? new Thickness(24, 22, 24, 22), Child = child,
    };

    static TextBlock CardTitle(string text) => Ui.Text(text, 13, Palette.Secondary, wrap: false);

    /// Not listening: the big button, what the app hears and the translation's language. While
    /// listening: the time, the call it hears, and the call window or Encerrar.
    FrameworkElement StartCard(bool listening)
    {
        var dock = new DockPanel { LastChildFill = true };
        if (listening)
        {
            var live = ListeningButton(52, 16, out var clock);
            homeClock = clock;
            var end = Ui.Button("Encerrar", app.RequestStop, Ui.Kind.Pale, Icons.Stop, 44);
            end.Margin = new Thickness(12, 0, 0, 0); end.VerticalAlignment = VerticalAlignment.Center;
            var said = app.LiveLine();
            homeCall = Ui.Text(CallWindowText.CallLabel(said.Text), 14, Palette.Body);
            var call = Ui.Row(8, Ui.Dot(SettingsView.StateColor(said.State), 8), homeCall);
            var hint = Ui.Text("A janela da chamada mostra o que a outra pessoa diz e a sugestão de resposta.", 13, Palette.Tertiary);
            var words = Ui.Stack(4, call, hint);
            words.Margin = new Thickness(20, 0, 0, 0); words.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(live, Dock.Left); DockPanel.SetDock(end, Dock.Right);
            live.VerticalAlignment = VerticalAlignment.Center;
            dock.Children.Add(live); dock.Children.Add(end); dock.Children.Add(words);
            return HomeCard(dock, new Thickness(24));
        }
        var start = StartButton(52, 16, keys: true);
        start.VerticalAlignment = VerticalAlignment.Center;
        var heard = app.MicOn ? "O app ouve o som do PC e o seu microfone: Meet, Teams, Zoom, Discord, WhatsApp e Slack." : "O app ouve o som do PC: Meet, Teams, Zoom, Discord, WhatsApp e Slack.";
        var text = Ui.Stack(4, Ui.Text(heard, 14, Palette.Body), Ui.Text("A janela da chamada abre sozinha quando você começa.", 13, Palette.Tertiary));
        text.Margin = new Thickness(20, 0, 20, 0); text.VerticalAlignment = VerticalAlignment.Center;
        var target = Ui.Choice(Ui.TargetOptions(), app.Settings.Target, app.SetTarget, 240);
        target.Height = 40;
        AutomationProperties.SetName(target, "Traduzir para");
        var pick = Ui.Stack(4, Ui.Text("Traduzir para", 12, Palette.Secondary, wrap: false), target);
        pick.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(start, Dock.Left); DockPanel.SetDock(pick, Dock.Right);
        dock.Children.Add(start); dock.Children.Add(pick); dock.Children.Add(text);
        return HomeCard(dock, new Thickness(24));
    }

    /// The interview in use (014): its name and numbers, "Ver preparação" and "Trocar"; or none.
    FrameworkElement PrepCard(InterviewPrep? p)
    {
        var stack = new StackPanel();
        var head = new DockPanel { LastChildFill = false };
        head.Children.Add(CardTitle("Entrevista preparada"));
        if (p is not null)
        {
            var badge = Ui.Badge("Em uso", Palette.SuccessBg, Palette.Success);
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
        }
        stack.Children.Add(head);
        var all = PrepStore.All();
        if (p is not null)
        {
            stack.Children.Add(Spaced(Ui.Text(p.Company, 19, Palette.Ink, FontWeights.Bold), 12, top: true));
            if (p.Role.Length > 0) stack.Children.Add(Spaced(Ui.Text(p.Role, 14, Palette.Body), 2, top: true));
            stack.Children.Add(Spaced(Ui.Text(PrepText.Numbers(p), 13, Palette.Secondary), 10, top: true));
            Button? swap = null;
            swap = Ui.Button("Trocar", () => SwapMenu(swap!, all), height: 40);
            var id = p.Id;
            stack.Children.Add(Spaced(Ui.Row(8, Ui.Button("Ver preparação", () => ShowPage("preparar", id), height: 40), swap), 16, top: true));
        }
        else
        {
            stack.Children.Add(Spaced(Ui.Text("Nenhuma entrevista preparada", 17, Palette.Ink, FontWeights.Bold), 12, top: true));
            stack.Children.Add(Spaced(Ui.Text("Prepare a empresa e a vaga antes da chamada: a sugestão passa a conhecer a vaga.", 14, Palette.Body), 4, top: true));
            var buttons = Ui.Row(8, Ui.Button("Preparar entrevista", NewPrep, Ui.Kind.Primary, height: 40));
            if (all.Count > 0)
            {
                Button? pickOld = null;
                pickOld = Ui.Button("Usar uma anterior", () => SwapMenu(pickOld!, all), height: 40);
                buttons.Children.Add(Spaced(pickOld, 8));
            }
            stack.Children.Add(Spaced(buttons, 16, top: true));
        }
        return HomeCard(stack);
    }

    /// "Trocar": the preparations, the newest first, and "Parar de usar".
    void SwapMenu(Button anchor, List<InterviewPrep> all)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, FontFamily = Palette.Font };
        foreach (var p in all.Take(12))
        {
            var item = new MenuItem { Header = $"{p.Name} · {p.CreatedAt.ToLocalTime():dd/MM}", IsCheckable = true, IsChecked = app.ActivePrep?.Id == p.Id };
            item.Click += (_, _) => app.UsePrep(p);
            menu.Items.Add(item);
        }
        if (app.ActivePrep is not null)
        {
            menu.Items.Add(new Separator());
            var off = new MenuItem { Header = "Parar de usar" };
            off.Click += (_, _) => app.UsePrep(null);
            menu.Items.Add(off);
        }
        menu.Items.Add(new Separator());
        var fresh = new MenuItem { Header = "Nova preparação…" };
        fresh.Click += (_, _) => NewPrep();
        menu.Items.Add(fresh);
        menu.IsOpen = true;
    }

    /// The yellow and red Conexões, the red first, each with "Resolver".
    FrameworkElement AttentionCard(List<Connections.Row> r)
    {
        var stack = new StackPanel();
        stack.Children.Add(CardTitle("Precisa de atenção"));
        var off = HomeState.Attention(r);
        if (off.Count == 0)
            stack.Children.Add(Spaced(Ui.Row(10, Ui.Dot(Palette.Success, 8), Ui.Text("Nada pede atenção agora.", 15, Palette.Ink)), 14, top: true));
        foreach (var row in off)
        {
            var dot = Ui.Dot(SettingsView.StateColor(row.State), 8);
            dot.VerticalAlignment = VerticalAlignment.Top; dot.Margin = new Thickness(0, 7, 12, 0);
            AutomationProperties.SetName(dot, SettingsView.StateSaid(row.State));
            var detail = new TextBlock { FontSize = 13, Foreground = Palette.Body, TextWrapping = TextWrapping.Wrap, FontFamily = Palette.Font, Margin = new Thickness(0, 2, 0, 0) };
            detail.Inlines.Add(new Run(row.Detail + " "));
            var fix = row;
            detail.Inlines.Add(Link("Resolver", () => Resolve(fix)));
            var item = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            DockPanel.SetDock(dot, Dock.Left);
            item.Children.Add(dot);
            item.Children.Add(Ui.Stack(0, Ui.Text(row.Title, 15, Palette.Ink, FontWeights.Bold), detail));
            stack.Children.Add(item);
        }
        return HomeCard(stack);
    }

    /// The last three meetings, each opening on Reuniões.
    FrameworkElement RecentCard(List<Session> recent, DateTimeOffset now, bool voices)
    {
        var stack = new StackPanel();
        var head = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 8) };
        head.Children.Add(CardTitle("Últimas reuniões"));
        var all = Ui.LinkText("Ver todas", () => ShowPage("reunioes"), 13);
        DockPanel.SetDock(all, Dock.Right);
        head.Children.Add(all);
        stack.Children.Add(head);
        if (recent.Count == 0)
            stack.Children.Add(Spaced(Ui.Text("Nenhuma reunião ainda. Cada chamada que você ouvir fica guardada aqui.", 14, Palette.Body), 6, top: true));
        foreach (var s in recent)
        {
            var said = MeetingList.Line(s, now, IsLive(s), voices, day: true);
            var title = Ui.Text(SessionStore.DisplayTitle(s), 15, Palette.Ink, FontWeights.Bold, wrap: false);
            var row = new DockPanel();
            if (MeetingList.Company(s) is { } company)
            {
                var tag = Ui.Badge(company);
                tag.MaxWidth = 160; tag.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(tag, Dock.Right);
                row.Children.Add(tag);
            }
            row.Children.Add(Ui.Stack(2, IsLive(s) ? Ui.Row(8, Ui.LiveDot(7), title) : title, Ui.Text(said, 13, Palette.Secondary, wrap: false)));
            var id = s.Id;
            var b = new Button
            {
                Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 12, 10, 12), Margin = new Thickness(-10, 0, -10, 0),
                Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand,
            };
            b.Template = RowTemplate();
            b.Click += (_, _) => ShowPage("reunioes", id);
            AutomationProperties.SetName(b, $"{SessionStore.DisplayTitle(s)}, {said}");
            stack.Children.Add(new Border { Height = 1, Background = Palette.StrokeSoft });
            stack.Children.Add(b);
        }
        return HomeCard(stack, new Thickness(24, 22, 24, 10));
    }

    // MARK: Reuniões (the parts that are the fork's)

    /// Under the title: "Com Maria Silva e João Souza · preparação Acme", the company a link.
    FrameworkElement? WithLine(Session s)
    {
        var people = MeetingList.People(s, app.Settings.SpeakerVoices);
        var company = MeetingList.Company(s);
        if (people is null && company is null) return null;
        var t = new TextBlock { FontSize = 14, Foreground = Palette.Body, TextWrapping = TextWrapping.Wrap, FontFamily = Palette.Font, Margin = new Thickness(0, 8, 0, 0) };
        if (people is not null) t.Inlines.Add(new Run(people));
        if (company is not null)
        {
            t.Inlines.Add(new Run(people is null ? "Preparação " : " · preparação "));
            var prep = s.Prep?.Id;
            t.Inlines.Add(Link(company, () => ShowPage("preparar", prep)));
        }
        return t;
    }

    /// Sem base (009): the questions the notes didn't answer, each with when it was asked.
    FrameworkElement Gaps(Session s)
    {
        var asked = MeetingList.Unanswered(s);
        var stack = new StackPanel();
        var intro = asked.Count == 0
            ? "Nenhuma pergunta ficou sem base nesta reunião."
            : app.FolderExport.On
                ? "Perguntas que as suas notas não responderam. Elas também vão para a nota \"Perguntas sem base\" no cofre."
                : "Perguntas que as suas notas não responderam.";
        stack.Children.Add(Ui.Text(intro, 14, Palette.Secondary));
        foreach (var a in asked)
        {
            var t = a.T;
            var at = Ui.LinkText(Languages.Clock(t), () => { tab = "transcript"; jumpTo = t; ShowDetail(); }, 13);
            at.VerticalAlignment = VerticalAlignment.Top; at.Margin = new Thickness(16, 2, 0, 0);
            var row = new DockPanel();
            DockPanel.SetDock(at, Dock.Right);
            row.Children.Add(at);
            row.Children.Add(Ui.Text(MeetingList.Asked(a), 15, Palette.Ink));
            stack.Children.Add(new Border
            {
                Background = Palette.Surface, BorderBrush = Palette.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
                Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 12, 0, 0), Child = row,
            });
        }
        return stack;
    }

    /// A link inside a sentence, in the accent's text shade, underlined under the pointer.
    static Hyperlink Link(string text, Action click)
    {
        var h = new Hyperlink(new Run(text)) { Foreground = Palette.AccentText, TextDecorations = null, Cursor = System.Windows.Input.Cursors.Hand, FocusVisualStyle = null };
        h.MouseEnter += (_, _) => h.TextDecorations = TextDecorations.Underline;
        h.MouseLeave += (_, _) => h.TextDecorations = null;
        h.Click += (_, _) => click();
        return h;
    }

    static T Spaced<T>(T e, double gap, bool top) where T : FrameworkElement
    {
        e.Margin = top ? new Thickness(e.Margin.Left, gap, e.Margin.Right, e.Margin.Bottom) : new Thickness(gap, e.Margin.Top, e.Margin.Right, e.Margin.Bottom);
        return e;
    }
}
