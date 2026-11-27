using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Cicada.App;

/// Fork (spec 014): "Preparar entrevista". The company and the job's text go in; the company is
/// looked up on the internet once, now, with its sources; each requirement is linked to the user's
/// projects in the vault; the likely questions get drafts from the user's facts only, to review; what
/// has no base becomes a list to study. "Usar nesta entrevista" lets the suggestion know the job
/// during the call. Its texts are Portuguese, not L() keys.
sealed class PrepWindow : Window
{
    readonly Controller app;
    readonly TextBox company = new();
    readonly TextBox job = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 13, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent, FocusVisualStyle = null,
    };
    // Made once: the page is rebuilt on every change, the fields (and what is typed) stay.
    readonly Border companyField, jobField;
    readonly StackPanel page = new();
    string? step, problem;
    bool working;
    InterviewPrep? shown;

    public PrepWindow(Controller app)
    {
        this.app = app;
        Title = "Preparar entrevista · Copiloto de Conversa";
        Width = 660; Height = Math.Min(860, SystemParameters.WorkArea.Height - 24); MinWidth = 520; MinHeight = 480;
        Background = Palette.Page; FontFamily = Palette.Font; Icon = AppIcon.Image;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AutomationProperties.SetName(company, "Empresa");
        AutomationProperties.SetName(job, "Vaga");
        job.FontFamily = Palette.Font;
        companyField = Ui.Field(company);
        jobField = Ui.FieldFrame(job, job);
        jobField.Height = 230;
        jobField.Padding = new Thickness(8, 8, 8, 8);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(28, 16, 28, 28), Child = page } };
        Content = Ui.Frameless(this, scroll);
        shown = app.ActivePrep;
        Render();
    }

    public void Render()
    {
        page.Children.Clear();
        Add(Ui.Heading("Preparar entrevista", 20), 0);
        Add(Ui.Helper("Diga a empresa e cole a vaga. O app pesquisa a empresa na internet uma vez, agora, com as fontes. Depois liga cada requisito aos seus projetos nas notas e escreve rascunhos das perguntas prováveis só com fatos seus, para você revisar. Nada é pesquisado durante a chamada."), 6);
        Add(Ui.Text("Empresa", 13, Palette.Ink, FontWeights.SemiBold), 18);
        Add(companyField, 6);
        Add(Ui.Text("Vaga", 13, Palette.Ink, FontWeights.SemiBold), 14);
        Add(jobField, 6);
        Add(Ui.Helper("O texto da vaga, a empresa, o seu perfil e os trechos das notas que combinam com a vaga vão para a OpenAI, como nas sugestões."), 6);
        var go = Ui.Button(working ? "Preparando…" : "Preparar", () => _ = Prepare(), Ui.Kind.Primary, height: 36);
        go.IsEnabled = !working;
        // Row spaces only the children it is given.
        var buttons = new List<UIElement> { go };
        var all = PrepStore.All();
        if (all.Count > 0 && !working) buttons.Add(Ui.Button("Usar uma anterior…", () => PickOld(all), height: 36));
        Add(Ui.Row(10, [.. buttons]), 16);
        if (step is not null) Add(Ui.Helper(step), 10);
        if (problem is not null) Add(Ui.Text(problem, 13, Palette.Danger), 10);
        if (shown is { } p) Add(Result(p), 20);
    }

    void Add(UIElement e, double top)
    {
        if (e is FrameworkElement f) f.Margin = new Thickness(0, top, 0, 0);
        page.Children.Add(e);
    }

    FrameworkElement Result(InterviewPrep p)
    {
        var on = app.ActivePrep?.Id == p.Id;
        var based = p.Requirements.Count(r => r.Fit != "nenhuma");
        var stack = Ui.Stack(8, Ui.Heading(p.Name, 15),
            Ui.Helper($"{p.Requirements.Count} requisitos, {based} com base nas suas notas · {p.Questions.Count} perguntas · {p.Gaps.Count} lacunas · {(p.Sources.Count > 0 ? $"{p.Sources.Count} fontes" : "sem pesquisa da empresa")}"));
        if (p.CompanyProblem is { } why) stack.Children.Add(Ui.Helper("Pesquisa da empresa não feita: " + why));
        stack.Children.Add(Ui.Text(on
            ? "Em uso: durante a chamada, a sugestão sabe a empresa, o cargo e os requisitos. Os rascunhos ficam só na nota."
            : "Fora de uso: a sugestão não sabe desta vaga.", 13, on ? Palette.Ink : Palette.Secondary));
        var row = new List<UIElement>();
        if (p.Note is { } note && File.Exists(note)) row.Add(Ui.Button("Abrir a nota", () => Open(note), height: 32));
        row.Add(on ? Ui.Button("Parar de usar", () => app.UsePrep(null), height: 32)
                   : Ui.Button("Usar nesta entrevista", () => app.UsePrep(p), Ui.Kind.Primary, height: 32));
        stack.Children.Add(Ui.Row(8, [.. row]));
        if (p.Gaps.Count > 0)
        {
            stack.Children.Add(Ui.Text("Para estudar", 13, Palette.Ink, FontWeights.SemiBold));
            foreach (var g in p.Gaps.Take(8)) stack.Children.Add(Ui.Helper("• " + g.Topic));
        }
        return Ui.Card(stack, new Thickness(16));
    }

    async Task Prepare()
    {
        if (working) return;
        working = true; problem = null; step = "Começando…";
        Render();
        try
        {
            var p = await app.Prepare(company.Text, job.Text, s => Dispatcher.BeginInvoke(() => { step = s; Render(); }));
            shown = p;
            step = p.Note is null ? "Pronta, mas a nota não foi gravada." : $"Pronta. Nota gravada em {FolderExportFormat.ShortPath(Path.GetDirectoryName(p.Note) ?? "")}.";
            // A new preparation is the interview about to happen: it is the one in use.
            app.UsePrep(p);
        }
        catch (PrepException e) { problem = e.Message; step = null; }
        catch (Exception e) { Log.Debug($"prep: failed {e.GetType().Name}"); problem = "Não deu para preparar agora. Tente de novo."; step = null; }
        finally { working = false; Render(); }
    }

    void PickOld(List<InterviewPrep> all)
    {
        var options = all.Take(12).Select(p => (p.Name, (string?)p.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm"))).ToList();
        if (Dialogs.Pick(this, "Qual preparação?", options, "Usar") is not { } i) return;
        shown = all[i];
        app.UsePrep(all[i]);
    }

    /// In Obsidian when the note is in a vault, else selected in Explorer.
    static void Open(string file)
    {
        var folder = Path.GetDirectoryName(file) ?? "";
        if (FolderExportFormat.Vault(folder) is null) { FolderExportUi.Reveal(file); return; }
        try { Process.Start(new ProcessStartInfo("obsidian://open?path=" + Uri.EscapeDataString(file)) { UseShellExecute = true }); }
        catch (Exception e) { Log.Debug($"prep: note not opened {e.GetType().Name}"); FolderExportUi.Reveal(file); }
    }
}
