using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Arara.App;

/// Fork (spec 014, a page since 015): "Preparar entrevista". On the left the preparations, the
/// newest first, the one in use marked; on the right the chosen one, with the job's map, the likely
/// questions with their drafts, the gaps and the company in four tabs. "Nova" shows the form: the
/// company and the job's text go in; the company is looked up on the internet once, now, with its
/// sources; each requirement is linked to the user's projects in the vault; the questions get drafts
/// from the user's facts only, to review; what has no base becomes a list to study. "Usar nesta
/// entrevista" lets the suggestion know the job during the call. Texts are Portuguese, not L() keys.
sealed partial class MainWindow
{
    // The form's fields, made once: the page is rebuilt on every change, what is typed stays.
    TextBox? prepCompany, prepJob;
    Border? prepCompanyField, prepJobField;
    string? prepChosen, prepStep, prepProblem, prepKey;
    string prepTab = "mapa";
    bool prepNew, prepWorking;
    FrameworkElement? prepView;

    /// A preparation chosen from elsewhere (the Início, a meeting's line).
    void ChoosePrep(string id) { prepChosen = id; prepNew = false; prepTab = "mapa"; }

    /// "Preparar entrevista" and "Nova preparação…": the form.
    void NewPrep() { prepNew = true; prepProblem = null; ShowPage("preparar"); }

    /// The debug pipe's `preptab`: a tab of the chosen preparation, or "nova".
    public void PrepTab(string tab)
    {
        if (tab == "nova") { NewPrep(); return; }
        prepNew = false; prepTab = tab;
        ShowPage("preparar");
    }

    void ShowPrepPage()
    {
        var all = PrepStore.All();
        var form = prepNew || prepWorking || all.Count == 0;
        var chosen = form ? null : all.FirstOrDefault(p => p.Id == prepChosen) ?? all.FirstOrDefault(p => p.Id == app.ActivePrep?.Id) ?? all[0];
        var key = string.Join("|", form, chosen?.Id, prepTab, prepWorking, prepStep, prepProblem, app.ActivePrep?.Id, string.Join(",", all.Select(p => p.Id)),
            form && app.Listen.Listening, form ? string.Join(",", app.Services.Suggest.Chain().Select(c => c.Provider.Id)) : "",
            !form && prepTab == "treino" ? TrainKey() : "");
        if (key == prepKey && prepView is not null && pageHost.Content == prepView) return;
        prepKey = key;
        if (chosen is not null) prepChosen = chosen.Id;

        var body = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(40, 44, 40, 40) };
        if (chosen is null) PrepForm(body, all.Count > 0);
        else PrepDetail(body, chosen);
        var right = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body, Background = Palette.Surface };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(all.Count == 0 ? 0 : 300) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        if (all.Count > 0) grid.Children.Add(PrepList(all, chosen?.Id));
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        pageHost.Content = prepView = grid;
    }

    /// The preparations, the newest first, with "Nova" over them.
    FrameworkElement PrepList(List<InterviewPrep> all, string? chosen)
    {
        var fresh = Ui.Button("Nova", NewPrep, Ui.Kind.Standard, Icons.Plus, 40);
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(fresh, true);
        var head = Ui.Spread(Ui.Text("Preparações", 13, Palette.Secondary, wrap: false), fresh);
        head.Margin = new Thickness(24, 24, 14, 10);
        var items = new StackPanel { Margin = new Thickness(10, 0, 10, 12) };
        foreach (var p in all) items.Children.Add(PrepItem(p, p.Id == chosen));
        var dock = new DockPanel { Background = Palette.Page };
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        dock.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = items });
        return new Border { BorderBrush = Palette.Stroke, BorderThickness = new Thickness(0, 0, 1, 0), Child = dock };
    }

    Button PrepItem(InterviewPrep p, bool on)
    {
        var head = new DockPanel();
        if (app.ActivePrep?.Id == p.Id)
        {
            var badge = Ui.Badge("Em uso", Palette.SuccessBg, Palette.Success);
            badge.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
        }
        head.Children.Add(Ui.Text(p.Company, 15, Palette.Ink, FontWeights.Bold, wrap: false));
        var stack = Ui.Stack(3, head);
        if (p.Role.Length > 0) stack.Children.Add(Ui.Text(p.Role, 13, Palette.Body, wrap: false));
        var when = p.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy, HH:mm");
        stack.Children.Add(Ui.Text(when, 13, Palette.Secondary, wrap: false));
        var b = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 11, 14, 11),
            BorderThickness = new Thickness(1), BorderBrush = on ? Palette.Stroke : Brushes.Transparent, Background = on ? Palette.Surface : Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 0, 0, 2), Content = stack, ToolTip = p.Name,
        };
        b.Template = RowTemplate();
        var id = p.Id;
        b.Click += (_, _) => { ChoosePrep(id); ShowPrepPage(); };
        AutomationProperties.SetName(b, $"{p.Name}, {when}");
        if (on) AutomationProperties.SetItemStatus(b, "escolhida");
        return b;
    }

    /// The chosen preparation: its name, where its note is, using it, its numbers and four tabs.
    void PrepDetail(StackPanel body, InterviewPrep p)
    {
        var on = app.ActivePrep?.Id == p.Id;
        var head = new DockPanel { LastChildFill = true };
        if (on)
        {
            var badge = Ui.Badge("Em uso", Palette.SuccessBg, Palette.Success);
            badge.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
        }
        head.Children.Add(Ui.Text(p.Company, 28, Palette.Ink, FontWeights.Bold));
        body.Children.Add(head);
        if (p.Role.Length > 0) body.Children.Add(Spaced(Ui.Text(p.Role, 16, Palette.Body), 4, top: true));
        var note = p.Note is { } n && File.Exists(n) ? n : null;
        var where = note is null ? "nota não gravada" : "nota em " + FolderExportFormat.ShortPath(Path.GetDirectoryName(note) ?? "");
        body.Children.Add(Spaced(Ui.Text($"Preparada em {p.CreatedAt.ToLocalTime():dd/MM/yyyy} às {p.CreatedAt.ToLocalTime():HH:mm} · {where}", 13, Palette.Secondary), 8, top: true));

        // Row spaces only the children it is given.
        var buttons = new List<UIElement> { on
            ? Ui.Button("Parar de usar", () => app.UsePrep(null), height: 40)
            : Ui.Button("Usar nesta entrevista", () => app.UsePrep(p), Ui.Kind.Primary, height: 40) };
        if (note is not null) buttons.Add(Ui.Button("Abrir a nota", () => OpenNote(note), height: 40));
        body.Children.Add(Spaced(Ui.Row(8, [.. buttons]), 18, top: true));
        body.Children.Add(Spaced(Ui.Text(on
            ? "Em uso: durante a chamada, a sugestão sabe a empresa, o cargo e os requisitos. Os rascunhos ficam só na nota."
            : "Fora de uso: a sugestão não sabe desta vaga.", 14, on ? Palette.Body : Palette.Secondary), 10, top: true));

        var tags = new WrapPanel();
        foreach (var t in PrepText.Tags(p))
        {
            var tag = Ui.Badge(t, Palette.Subtle, Palette.Body);
            tag.Margin = new Thickness(0, 0, 8, 0);
            tags.Children.Add(tag);
        }
        body.Children.Add(Spaced(tags, 20, top: true));

        body.Children.Add(Spaced(Ui.Tabs([("mapa", "Mapa da vaga"), ("perguntas", "Perguntas"), ("lacunas", "Lacunas"), ("empresa", "A empresa"), ("treino", "Treinar")],
            prepTab, v => { prepTab = v; ShowPrepPage(); }, 15), 24, top: true));
        body.Children.Add(Spaced(prepTab switch
        {
            "perguntas" => Questions(p),
            "lacunas" => PrepGaps(p),
            "empresa" => Company(p),
            "treino" => Training(p),
            _ => JobMap(p),
        }, 16, top: true));
    }

    static Border Sheet(UIElement child, Thickness? padding = null) => new()
    {
        Background = Palette.Surface, BorderBrush = Palette.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
        Padding = padding ?? new Thickness(20, 16, 20, 16), Child = child,
    };

    static TextBlock NotesLine(IReadOnlyList<string> notes) => Ui.Text("Notas: " + string.Join(", ", notes), 12, Palette.Secondary);

    /// Mapa da vaga: each requirement, its base as a colored tag, and what the user has for it.
    static FrameworkElement JobMap(InterviewPrep p)
    {
        if (p.Requirements.Count == 0) return Ui.Text("A vaga não trouxe requisitos.", 14, Palette.Secondary);
        Grid Row(UIElement need, UIElement fit, UIElement have, bool first)
        {
            var g = new Grid { Margin = new Thickness(0, first ? 0 : 12, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            if (need is FrameworkElement n) n.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(fit, 1); Grid.SetColumn(have, 2);
            g.Children.Add(need); g.Children.Add(fit); g.Children.Add(have);
            return g;
        }
        var stack = new StackPanel();
        stack.Children.Add(Row(Ui.Text("Requisito", 12, Palette.Secondary), Ui.Text("Base", 12, Palette.Secondary), Ui.Text("O que você tem", 12, Palette.Secondary), true));
        foreach (var r in p.Requirements)
        {
            var (bg, fg) = r.Fit switch { "forte" => (Palette.SuccessBg, Palette.Success), "parcial" => (Palette.WarnBg, Palette.WarnIcon), _ => (Palette.ErrorBg, Palette.Danger) };
            var fit = Ui.Badge(PrepText.Fit(r.Fit), bg, fg);
            fit.HorizontalAlignment = HorizontalAlignment.Left; fit.VerticalAlignment = VerticalAlignment.Top;
            var have = Ui.Stack(4, Ui.Text(r.How.Length > 0 ? r.How : "Nada nas suas notas.", 14, r.How.Length > 0 ? Palette.Body : Palette.Secondary));
            if (r.Notes.Count > 0) have.Children.Add(NotesLine(r.Notes));
            stack.Children.Add(new Border { Height = 1, Background = Palette.StrokeSoft, Margin = new Thickness(0, 12, 0, 0) });
            stack.Children.Add(Row(Ui.Text(r.Text, 14, Palette.Ink), fit, have, false));
        }
        return Sheet(stack, new Thickness(20, 16, 20, 18));
    }

    /// Perguntas: each with its draft from the user's facts, or none when the notes have no base.
    static FrameworkElement Questions(InterviewPrep p)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text("Os rascunhos foram feitos só com fatos das suas notas. Revise antes da entrevista.", 14, Palette.Secondary));
        if (p.Questions.Count == 0) stack.Children.Add(Spaced(Ui.Text("Nenhuma pergunta provável.", 14, Palette.Secondary), 12, top: true));
        for (int i = 0; i < p.Questions.Count; i++)
        {
            var q = p.Questions[i];
            var card = Ui.Stack(6, Ui.Text($"{i + 1}. {q.Question}", 15, Palette.Ink, FontWeights.Bold),
                q.Draft.Length > 0 ? Ui.Text(q.Draft, 14, Palette.Body) : Ui.Text("Sem base nas suas notas: veja Lacunas.", 14, Palette.Secondary));
            if (q.Notes.Count > 0) card.Children.Add(NotesLine(q.Notes));
            stack.Children.Add(Spaced(Sheet(card), 12, top: true));
        }
        return stack;
    }

    /// Lacunas: what to study, each in a sentence.
    static FrameworkElement PrepGaps(InterviewPrep p)
    {
        var stack = new StackPanel();
        if (p.Gaps.Count == 0) { stack.Children.Add(Ui.Text("Nenhuma lacuna: os requisitos têm base nas suas notas.", 14, Palette.Secondary)); return stack; }
        foreach (var g in p.Gaps)
        {
            var card = Ui.Stack(4, Ui.Text(g.Topic, 15, Palette.Ink, FontWeights.Bold));
            if (g.Study.Length > 0) card.Children.Add(Ui.Text(g.Study, 14, Palette.Body));
            stack.Children.Add(Spaced(Sheet(card), stack.Children.Count == 0 ? 0 : 12, top: true));
        }
        return stack;
    }

    /// A empresa: what the one search found, and its sources.
    static FrameworkElement Company(InterviewPrep p)
    {
        var stack = new StackPanel();
        stack.Children.Add(p.CompanySummary.Length > 0
            ? Ui.Text(PrepText.Plain(p.CompanySummary), 15, Palette.Body)
            : Ui.Text("Pesquisa da empresa não feita: " + (p.CompanyProblem ?? "sem resposta."), 14, Palette.Secondary));
        if (p.Sources.Count > 0)
        {
            stack.Children.Add(Spaced(Ui.Text("Fontes", 13, Palette.Secondary), 20, top: true));
            foreach (var s in p.Sources)
            {
                var url = s.Url;
                var link = Ui.LinkText(s.Title.Length > 0 ? s.Title : url, () => OpenWeb(url), 14);
                link.ToolTip = url;
                stack.Children.Add(Spaced(link, 8, top: true));
            }
        }
        return Sheet(stack, new Thickness(20, 18, 20, 18));
    }

    /// Nova: the company and the job, with what goes to the service; the steps while it works.
    void PrepForm(StackPanel body, bool cancel)
    {
        if (prepCompany is null)
        {
            prepCompany = new TextBox();
            AutomationProperties.SetName(prepCompany, "Empresa");
            prepCompanyField = Ui.Field(prepCompany);
            prepCompanyField.Height = 42;
            prepJob = new TextBox
            {
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null, FontFamily = Palette.Font,
            };
            AutomationProperties.SetName(prepJob, "Vaga");
            prepJobField = Ui.FieldFrame(prepJob, prepJob);
            prepJobField.Height = 260;
            prepJobField.Padding = new Thickness(8);
        }
        body.Children.Add(Ui.Text("Nova preparação", 28, Palette.Ink, FontWeights.Bold));
        body.Children.Add(Spaced(Ui.Text("Diga a empresa e cole a vaga. O app pesquisa a empresa na internet uma vez, agora, com as fontes. Depois liga cada requisito aos seus projetos nas notas e escreve rascunhos das perguntas prováveis só com fatos seus, para você revisar. Nada é pesquisado durante a chamada.", 14, Palette.Body), 8, top: true));
        body.Children.Add(Spaced(Ui.Text("Empresa", 14, Palette.Ink, FontWeights.SemiBold), 22, top: true));
        body.Children.Add(Spaced(Free(prepCompanyField!), 6, top: true));
        body.Children.Add(Spaced(Ui.Text("Vaga", 14, Palette.Ink, FontWeights.SemiBold), 16, top: true));
        body.Children.Add(Spaced(Free(prepJobField!), 6, top: true));
        // The services that write it, as they are now: the suggestions' principal and reserve.
        var writes = app.Services.Suggest.Chain().Select(c => c.Provider.Id == "custom" ? Strings.L(c.Provider.Name) : c.Provider.Name).ToList();
        var where = writes switch { [] => "o serviço de IA das sugestões", [var one] => one, [var main, var reserve, ..] => $"{main} (reserva: {reserve})" };
        var research = app.Services.For("openai").Usable ? " Para a pesquisa, a empresa e o começo do texto da vaga vão para a OpenAI." : "";
        body.Children.Add(Spaced(Ui.Text($"O texto da vaga, a empresa, o seu perfil e os trechos das notas que combinam com a vaga vão para {where}, como nas sugestões.{research}", 13, Palette.Secondary), 8, top: true));
        var go = Ui.Button(prepWorking ? "Preparando…" : "Preparar", () => _ = Prepare(), Ui.Kind.Primary, height: 40);
        // Nothing is looked up during a call (spec 014): preparing waits for the call to end.
        go.IsEnabled = !prepWorking && !app.Listen.Listening;
        var buttons = new List<UIElement> { go };
        if (cancel && !prepWorking) buttons.Add(Ui.Button("Cancelar", () => { prepNew = false; prepProblem = null; ShowPrepPage(); }, height: 40));
        body.Children.Add(Spaced(Ui.Row(8, [.. buttons]), 18, top: true));
        if (app.Listen.Listening && !prepWorking) body.Children.Add(Spaced(Ui.Text("Enquanto o app ouve uma chamada, nada é pesquisado. Prepare antes ou depois da chamada.", 13, Palette.Secondary), 12, top: true));
        if (prepStep is not null) body.Children.Add(Spaced(Ui.Text(prepStep, 13, Palette.Secondary), 12, top: true));
        if (prepProblem is not null) body.Children.Add(Spaced(Ui.Text(prepProblem, 14, Palette.Danger), 12, top: true));
    }

    async Task Prepare()
    {
        if (prepWorking || prepCompany is null || prepJob is null) return;
        prepWorking = true; prepProblem = null; prepStep = "Começando…";
        ShowPrepPage();
        try
        {
            var p = await app.Prepare(prepCompany.Text, prepJob.Text, s => Dispatcher.BeginInvoke(() => { prepStep = s; if (page == "preparar") ShowPrepPage(); }));
            ChoosePrep(p.Id);
            prepCompany.Text = ""; prepJob.Text = "";
            // A new preparation is the interview about to happen: it is the one in use.
            app.UsePrep(p);
        }
        catch (PrepException e) { prepProblem = e.Message; }
        catch (Exception e) { Log.Debug($"prep: failed {e.GetType().Name}"); prepProblem = "Não deu para preparar agora. Tente de novo."; }
        finally { prepWorking = false; prepStep = null; if (page == "preparar") ShowPrepPage(); }
    }

    /// A field kept across rebuilds leaves its old place before it takes the new one.
    static T Free<T>(T e) where T : FrameworkElement
    {
        if (e.Parent is Panel p) p.Children.Remove(e);
        return e;
    }

    /// In Obsidian when the note is in a vault, else selected in Explorer.
    static void OpenNote(string file)
    {
        var folder = Path.GetDirectoryName(file) ?? "";
        if (FolderExportFormat.Vault(folder) is null) { FolderExportUi.Reveal(file); return; }
        try { Process.Start(new ProcessStartInfo("obsidian://open?path=" + Uri.EscapeDataString(file)) { UseShellExecute = true }); }
        catch (Exception e) { Log.Debug($"prep: note not opened {e.GetType().Name}"); FolderExportUi.Reveal(file); }
    }

    /// A source in the browser: only web addresses.
    static void OpenWeb(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return;
        try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception e) { Log.Debug($"prep: source not opened {e.GetType().Name}"); }
    }
}
