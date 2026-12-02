using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Arara.App;

/// Spec 023: "Estudar". The questions every call left without base, the most asked first, each
/// with how many times and when it last came. The answer is written here, in the app: "Escrever a
/// resposta" opens a box in the card, and "Salvar no Obsidian" writes it as a note with the
/// question in the answers folder, from where it goes into the base, so the next time the
/// suggestion comes from it. Obsidian is never opened. The answer is the user's: the AI never
/// writes in that folder. Texts are Portuguese, not L() keys.
sealed partial class MainWindow
{
    string? studyKey;
    FrameworkElement? studyView;
    // The question being answered (its Study.Key) and what is typed, kept across redraws; one
    // answer at a time, so nothing typed is lost to another card.
    string? studyEditing;
    string studyDraft = "";
    string? studySaved;
    string? studyProblem;

    void ShowStudyPage()
    {
        var skip = app.Listen.Listening ? app.Listen.SessionId : null;
        var items = Study.Items(app.Store.All(), skip);
        var folder = app.AnswersFolder;
        var answers = items.Select(i => folder is null ? "" : ReadAnswer(folder, i)).ToList();
        var key = string.Join("|", folder, studyEditing, studySaved, studyProblem, string.Join("\n", items.Select((i, n) => $"{i.Question}:{i.Times}:{i.Last.Ticks}:{answers[n]}")));
        if (key == studyKey && studyView is not null && pageHost.Content == studyView) return;
        studyKey = key;

        var body = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(40, 44, 40, 40) };
        body.Children.Add(Ui.Text("Estudar", 28, Palette.Ink, FontWeights.Bold));
        body.Children.Add(Spaced(Ui.Text("As perguntas das chamadas que o seu perfil e as suas notas não cobriram, a mais repetida primeiro. Escreva aqui a resposta verdadeira, só com fatos seus: o Arara guarda no Obsidian e, da próxima vez, a sugestão já sai dela.", 14, Palette.Body), 8, top: true));

        if (items.Count == 0)
        {
            body.Children.Add(Spaced(Ui.Text("Nenhuma pergunta sem base até agora. Quando uma sugestão sair \"fora do perfil\", a pergunta aparece aqui.", 14, Palette.Secondary), 20, top: true));
        }
        else
        {
            var done = answers.Count(Study.HasAnswer);
            body.Children.Add(Spaced(Ui.Text($"{items.Count} {(items.Count == 1 ? "pergunta" : "perguntas")} · {done} {(done == 1 ? "respondida" : "respondidas")}", 13, Palette.Secondary), 14, top: true));
            if (folder is null)
            {
                var off = Ui.Stack(10,
                    Ui.Text("Para escrever as respostas, escolha a pasta do Obsidian em Configurações › Privacidade e inicialização › Salvar em pasta. As respostas ficam numa pasta Respostas, ao lado das notas das reuniões.", 14, Palette.Body),
                    Ui.Button("Abrir Configurações", () => SettingsAt("privacy"), height: 36));
                body.Children.Add(Spaced(Sheet(off), 16, top: true));
            }
            for (int i = 0; i < items.Count; i++) body.Children.Add(Spaced(StudyCard(items[i], answers[i], folder), 12, top: true));
        }

        pageHost.Content = studyView = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body, Background = Palette.Surface };
    }

    static string ReadAnswer(string folder, StudyItem item)
    {
        try { return Study.Read(folder, item); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    FrameworkElement StudyCard(StudyItem item, string answer, string? folder)
    {
        var question = item.Question;
        var key = Study.Key(question);
        var answered = Study.HasAnswer(answer);

        var head = new DockPanel { LastChildFill = true };
        var badge = answered ? Ui.Badge("Respondida", Palette.SuccessBg, Palette.Success) : Ui.Badge("Sem resposta", Palette.WarnBg, Palette.WarnIcon);
        badge.Margin = new Thickness(16, 0, 0, 0); badge.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(badge, Dock.Right);
        head.Children.Add(badge);
        head.Children.Add(Ui.Text(question, 15, Palette.Ink, FontWeights.Bold));

        var times = item.Times == 1 ? "Perguntada 1 vez" : $"Perguntada {item.Times} vezes";
        var when = MeetingList.When(item.Last, DateTimeOffset.Now, day: true);
        var card = Ui.Stack(8, head, Ui.Text($"{times} · a última em {char.ToLowerInvariant(when[0])}{when[1..]}", 13, Palette.Secondary));

        if (folder is not null && studyEditing == key)
        {
            card.Children.Add(Spaced(AnswerBox(folder, item), 4, top: true));
            return Sheet(card);
        }
        if (answered) card.Children.Add(Spaced(Ui.Text(answer, 14, Palette.Body), 4, top: true));
        if (folder is not null && studySaved == key) card.Children.Add(Ui.Text($"Salvo no Obsidian, em {FolderExportFormat.ShortPath(folder)}.", 13, Palette.Success));

        // Row spaces only the children it is given.
        var buttons = new List<UIElement>();
        if (folder is not null)
        {
            var label = answered ? "Editar a resposta" : "Escrever a resposta";
            var write = Ui.Button(label, () => { studyEditing = key; studyDraft = answer; studySaved = null; studyProblem = null; ShowStudyPage(); }, answered ? Ui.Kind.Standard : Ui.Kind.Primary, height: 36);
            write.IsEnabled = studyEditing is null;
            AutomationProperties.SetName(write, $"{label}: {question}");
            buttons.Add(write);
        }
        var id = item.SessionId;
        if (app.Store.Get(id) is not null) buttons.Add(Ui.Button("Ver na reunião", () => Select(id, "gaps"), height: 36));
        if (buttons.Count > 0) card.Children.Add(Spaced(Ui.Row(8, [.. buttons]), 4, top: true));
        return Sheet(card);
    }

    /// The box the answer is typed in, with where it goes.
    FrameworkElement AnswerBox(string folder, StudyItem item)
    {
        var question = item.Question;
        var box = new TextBox
        {
            Text = studyDraft, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null, FontFamily = Palette.Font,
        };
        AutomationProperties.SetName(box, $"Sua resposta: {question}");
        box.TextChanged += (_, _) => studyDraft = box.Text;
        var field = Ui.FieldFrame(box, box);
        field.Height = 180;
        field.Padding = new Thickness(8);

        var stack = Ui.Stack(8,
            Ui.Text($"Só fatos seus, como você contaria. Ao salvar, a resposta vai para uma nota com a pergunta em {FolderExportFormat.ShortPath(folder)}, e a base das sugestões passa a usá-la.", 13, Palette.Secondary),
            field,
            Ui.Row(8,
                Ui.Button("Salvar no Obsidian", () => SaveAnswer(folder, item), Ui.Kind.Primary, height: 36),
                Ui.Button("Cancelar", () => { studyEditing = null; studyDraft = ""; studyProblem = null; ShowStudyPage(); }, height: 36)));
        if (studyProblem is not null) stack.Children.Add(Ui.Text(studyProblem, 13, Palette.Danger));
        Dispatcher.BeginInvoke(() => { box.Focus(); box.CaretIndex = box.Text.Length; }, DispatcherPriority.Input);
        return stack;
    }

    void SaveAnswer(string folder, StudyItem item)
    {
        try
        {
            var file = Study.Save(folder, item, studyDraft);
            studySaved = file is null ? null : Study.Key(item.Question);
            studyEditing = null; studyDraft = ""; studyProblem = null;
            Log.Debug($"study: answer {(file is null ? "empty, no note" : "saved")}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"study: answer not saved {e.GetType().Name}");
            studyProblem = $"O Arara não conseguiu gravar em {FolderExportFormat.ShortPath(folder)}. A resposta continua aqui; confira a pasta em Configurações › Privacidade e inicialização.";
        }
        ShowStudyPage();
    }
}
