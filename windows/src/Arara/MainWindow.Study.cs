using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Arara.App;

/// Spec 023: "Estudar". The questions every call left without base, the most asked first, each
/// with how many times and when it last came. "Escrever a resposta" makes a note with the question
/// in the answers folder and opens it in Obsidian; what the user writes there goes into the base,
/// so the next time the suggestion comes from it. The answer is the user's: the AI never writes
/// in that folder. Texts are Portuguese, not L() keys.
sealed partial class MainWindow
{
    string? studyKey;
    FrameworkElement? studyView;

    void ShowStudyPage()
    {
        var skip = app.Listen.Listening ? app.Listen.SessionId : null;
        var items = Study.Items(app.Store.All(), skip);
        var folder = app.AnswersFolder;
        var answered = items.Select(i => folder is not null && Study.Answered(folder, i.Question)).ToList();
        var key = string.Join("|", folder, string.Join("\n", items.Select((i, n) => $"{i.Question}:{i.Times}:{i.Last.Ticks}:{answered[n]}")));
        if (key == studyKey && studyView is not null && pageHost.Content == studyView) return;
        studyKey = key;

        var body = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(40, 44, 40, 40) };
        body.Children.Add(Ui.Text("Estudar", 28, Palette.Ink, FontWeights.Bold));
        body.Children.Add(Spaced(Ui.Text("As perguntas das chamadas que o seu perfil e as suas notas não cobriram, a mais repetida primeiro. Escreva a resposta verdadeira, só com fatos seus: da próxima vez, a sugestão já sai dela.", 14, Palette.Body), 8, top: true));

        if (items.Count == 0)
        {
            body.Children.Add(Spaced(Ui.Text("Nenhuma pergunta sem base até agora. Quando uma sugestão sair \"fora do perfil\", a pergunta aparece aqui.", 14, Palette.Secondary), 20, top: true));
        }
        else
        {
            var done = answered.Count(a => a);
            body.Children.Add(Spaced(Ui.Text($"{items.Count} {(items.Count == 1 ? "pergunta" : "perguntas")} · {done} {(done == 1 ? "respondida" : "respondidas")}", 13, Palette.Secondary), 14, top: true));
            if (folder is null)
            {
                var off = Ui.Stack(10,
                    Ui.Text("Para escrever as respostas, escolha a pasta do Obsidian em Configurações › Privacidade e inicialização › Salvar em pasta. As respostas ficam numa pasta Respostas, ao lado das notas das reuniões.", 14, Palette.Body),
                    Ui.Button("Abrir Configurações", () => SettingsAt("privacy"), height: 36));
                body.Children.Add(Spaced(Sheet(off), 16, top: true));
            }
            for (int i = 0; i < items.Count; i++) body.Children.Add(Spaced(StudyCard(items[i], answered[i], folder), 12, top: true));
        }

        pageHost.Content = studyView = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body, Background = Palette.Surface };
    }

    FrameworkElement StudyCard(StudyItem item, bool answered, string? folder)
    {
        var head = new DockPanel { LastChildFill = true };
        var badge = answered ? Ui.Badge("Respondida", Palette.SuccessBg, Palette.Success) : Ui.Badge("Sem resposta", Palette.WarnBg, Palette.WarnIcon);
        badge.Margin = new Thickness(16, 0, 0, 0); badge.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(badge, Dock.Right);
        head.Children.Add(badge);
        head.Children.Add(Ui.Text(item.Question, 15, Palette.Ink, FontWeights.Bold));

        var times = item.Times == 1 ? "Perguntada 1 vez" : $"Perguntada {item.Times} vezes";
        var when = MeetingList.When(item.Last, DateTimeOffset.Now, day: true);
        var card = Ui.Stack(8, head, Ui.Text($"{times} · a última em {char.ToLowerInvariant(when[0])}{when[1..]}", 13, Palette.Secondary));

        // Row spaces only the children it is given.
        var buttons = new List<UIElement>();
        if (folder is not null)
        {
            var question = item.Question;
            var write = Ui.Button(answered ? "Abrir a resposta" : "Escrever a resposta", () => WriteAnswer(folder, question), answered ? Ui.Kind.Standard : Ui.Kind.Primary, height: 36);
            AutomationProperties.SetName(write, $"{(answered ? "Abrir a resposta" : "Escrever a resposta")}: {question}");
            buttons.Add(write);
        }
        var id = item.SessionId;
        if (app.Store.Get(id) is not null) buttons.Add(Ui.Button("Ver na reunião", () => Select(id, "gaps"), height: 36));
        if (buttons.Count > 0) card.Children.Add(Spaced(Ui.Row(8, [.. buttons]), 4, top: true));
        return Sheet(card);
    }

    /// The note with the question, made once, opened in Obsidian (or shown in Explorer).
    void WriteAnswer(string folder, string question)
    {
        try { OpenNote(Study.Ensure(folder, question)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"study: answer note not made {e.GetType().Name}");
            Dialogs.Tell(this, "Não deu para criar a nota", $"O Arara não conseguiu escrever em {FolderExportFormat.ShortPath(folder)}. Confira a pasta em Configurações › Privacidade e inicialização.");
        }
    }
}
