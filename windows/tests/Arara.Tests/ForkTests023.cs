// Tests for the Arara fork's study list (023): the questions every call left without base, the
// note the user answers in, and the answers going into the base.
using Arara;

static partial class Tests
{
    static Session Session023(string id, DateTimeOffset at, params (string Question, double T, bool Outside)[] asked) => new()
    {
        Id = id, StartedAt = at,
        Suggestions = [.. asked.Select(a => new SuggestionRecord { Question = a.Question, T = a.T, Outside = a.Outside, Answer = "Não tenho isso nas notas." })],
    };

    public static void TheSameQuestionCountsOnceAcrossMeetings()
    {
        Equal("voce ja usou kubernetes em producao", Study.Key("  Você já usou   Kubernetes em produção? "), "no case, accents, punctuation or extra spaces");
        var day = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var items = Study.Items([
            Session023("a", day, ("Você já usou Kubernetes em produção?", 30, true), ("Fale de você", 10, false)),
            Session023("b", day.AddDays(1), ("você já usou kubernetes em produção", 90, true), ("Qual o seu salário esperado?", 120, true)),
            Session023("c", day.AddDays(2), ("Qual a sua experiência com Go?", 5, true)),
        ]);
        Equal(3, items.Count, "the answer from the profile is not a question to study");
        Equal("você já usou kubernetes em produção|2|b|90", $"{items[0].Question}|{items[0].Times}|{items[0].SessionId}|{items[0].T}", "the most asked first, as it was last put");
        Equal("Qual a sua experiência com Go?", items[1].Question, "then the newest");
        Equal(0, Study.Items([Session023("live", day, ("Pergunta?", 1, true))], skip: "live").Count, "the meeting being heard is left out");
    }

    public static void TheAnswersNoteIsNamedFromTheQuestion()
    {
        Equal("O que é CI CD na sua empresa", Study.FileName("O que é CI/CD na sua empresa?"), "no character a file or a link can't hold");
        Equal("Pergunta", Study.FileName("???"), "a name when nothing is left");
        var longName = Study.FileName(string.Join(' ', Enumerable.Repeat("palavra", 30)));
        Check(longName.Length <= 80 && !longName.EndsWith(' '), "at most 80 characters, cut at a space");
    }

    public static void OnlyTheUsersWordsCountAsAnAnswer()
    {
        var template = Study.Template("Você já usou Kubernetes?");
        Check(template.StartsWith("# Você já usou Kubernetes?\n"), "the question is the title");
        Check(!Study.HasAnswer(template), "the note as the app made it has no answer");
        Check(!Study.HasAnswer("---\ntags: [x]\n---\n# Título\n\n<!-- nada -->\n"), "front matter, headings and comments are not an answer");
        Check(Study.HasAnswer(template + "Usei no Clinix, com deploy pelo GitHub Actions.\n"), "a line of the user's is");
        Equal(0, VaultBase.Pieces("Você já usou Kubernetes", template).Count, "the empty note gives the base nothing");
    }

    public static void TheAnswersFolderIsReadThoughTheExportFolderIsNot()
    {
        var root = Path.Combine(Path.GetTempPath(), "arara-023-" + Guid.NewGuid().ToString("N"));
        try
        {
            var export = Path.Combine(root, "Arara");
            var answers = Path.Combine(export, Study.Folder);
            Directory.CreateDirectory(Path.Combine(root, "memory"));
            File.WriteAllText(Path.Combine(root, "memory", "perfil.md"), "# Perfil\n\nDesenvolvedor full stack.\n");
            Directory.CreateDirectory(export);
            File.WriteAllText(Path.Combine(export, "Reunião.md"), "# Reunião\n\nO que a IA respondeu.\n");
            var file = Study.Ensure(answers, "Você já usou Kubernetes?");
            Check(!Study.Answered(answers, "Você já usou Kubernetes?"), "made, not answered");
            File.AppendAllText(file, "Usei no Clinix.\n");
            Check(Study.Answered(answers, "Você já usou Kubernetes?"), "answered once the user writes");
            Study.Ensure(answers, "Você já usou Kubernetes?");
            Check(File.ReadAllText(file).Contains("Usei no Clinix."), "a note already there is never touched");

            var names = VaultBase.NoteFiles(new VaultSource(root, ["memory", "Arara"], [], export, answers)).Select(Path.GetFileNameWithoutExtension).ToList();
            Equal("perfil,Você já usou Kubernetes", string.Join(",", names), "the answers go in; the meetings' notes don't, even with their folder chosen");
            Equal("perfil", string.Join(",", VaultBase.NoteFiles(new VaultSource(root, ["memory"], [], export)).Select(Path.GetFileNameWithoutExtension)), "no answers folder, nothing more");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
