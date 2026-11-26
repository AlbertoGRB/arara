// Tests for the fork's suggestions (specs/002). Helpers here are the fork's own.
using System.Text.RegularExpressions;
using Cicada;

static partial class Tests
{
    // MARK: 002 · perfil

    public static void ProfileIsNeverVersioned()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Path.Exists(Path.Combine(dir.FullName, ".git"))) dir = dir.Parent;
        Check(dir is not null, "inside the repository");
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var found = Directory.EnumerateFiles(dir!.FullName, "profile.md", options).ToList();
        Equal(0, found.Count, $"no profile.md in the repository ({string.Join(", ", found)})");
        var ignore = File.ReadAllLines(Path.Combine(dir.FullName, ".gitignore")).Select(l => l.Trim());
        Check(ignore.Contains("profile.md"), ".gitignore blocks profile.md");
        Check(File.Exists(Path.Combine(dir.FullName, "windows", "profile.example.md")), "the template is versioned");
    }

    // MARK: 002 · fim da pergunta

    public static void TurnEndNeedsAQuestion()
    {
        Check(TurnEnd.QuestionDone("What is your main stack?", 1.2, 1.2), "a question mark and the pause");
        Check(!TurnEnd.QuestionDone("I worked on the billing team for two years.", 5, 1.2), "a statement never fires");
        Check(!TurnEnd.QuestionDone("", 5, 1.2), "nothing said");
    }

    public static void TurnEndWaitsForThePause()
    {
        Check(!TurnEnd.QuestionDone("What is your main stack?", 0.5, 1.2), "a short pause waits");
        Check(TurnEnd.QuestionDone("What is your main stack?", 0, 0), "no pause asked: at once");
    }

    public static void QuestionShapesWithoutAMark()
    {
        foreach (var q in new[] { "Tell me about your last project", "So, how did you test it", "¿Podrías contarme sobre tu experiencia",
            "Cuéntame de tu último proyecto", "Parlez-moi de votre parcours", "Est-ce que vous avez travaillé en équipe" })
            Check(TurnEnd.LooksLikeQuestion(q), $"a question: «{q}»");
        foreach (var s in new[] { "Thanks, that makes sense.", "Gracias por venir.", "Merci beaucoup.", "Quelque chose a changé." })
            Check(!TurnEnd.LooksLikeQuestion(s), $"not a question: «{s}»");
        Check(TurnEnd.LooksLikeQuestion("Great project. Tell me more about the database"), "the last sentence counts");
        Check(!TurnEnd.LooksLikeQuestion("Do you like it? I do."), "a question answered by the same person");
    }

    // MARK: 002 · janela da conversa

    static TranscriptLine Said(string id, string src, string who = "them") => new() { Id = id, Src = src, Speaker = who, SrcLang = who == "me" ? "pt" : "en" };

    public static void ConversationWindowKeepsWholeLinesInOrder()
    {
        var all = new[] { Said("h1", new string('a', 10)), Said("m1", new string('b', 10), "me"), Said("h2", new string('c', 10)) };
        Equal("m1,h2", string.Join(",", ConversationWindow.Take(all, 25).Select(l => l.Id)), "the newest that fit, in order");
        Equal("h1,m1,h2", string.Join(",", ConversationWindow.Take(all, 30).Select(l => l.Id)), "all when they fit");
        Equal("h2", string.Join(",", ConversationWindow.Take(all, 5).Select(l => l.Id)), "the newest line whole, even past the limit");
        Check(ConversationWindow.Take(all, 25).All(l => l.Src.Length == 10), "never cut");
        Equal(0, ConversationWindow.Take([], 100).Count, "nothing said");
    }
}
