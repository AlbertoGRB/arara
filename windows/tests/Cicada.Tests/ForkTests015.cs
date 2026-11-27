// Tests for the Copiloto de Conversa fork's new interface (015): the call window's text rules, and
// that no window of the app asks to stay out of screen captures.
using Cicada;

static partial class Tests
{
    public static void TheSuggestionIsReadInSentences()
    {
        Equal("Trabalhei com Postgres.|Usei RLS em todas as tabelas.", string.Join("|", CallWindowText.Sentences("Trabalhei com Postgres. Usei RLS em todas as tabelas.")), "two sentences");
        Equal("Isso funcionou?|Sim!|Ficou em produção.", string.Join("|", CallWindowText.Sentences("Isso funcionou? Sim! Ficou em produção.")), "question and exclamation marks");
        Equal("Falei com o Dr. Souza sobre a fila.", string.Join("|", CallWindowText.Sentences("Falei com o Dr. Souza sobre a fila.")), "an abbreviation is not an end");
        Equal("Uso filas, ex. RabbitMQ, em dois projetos.", string.Join("|", CallWindowText.Sentences("Uso filas, ex. RabbitMQ, em dois projetos.")), "ex. before a capital");
        Equal("A versão 1.4 saiu em 1,4 s.|Depois veio a 2.0.", string.Join("|", CallWindowText.Sentences("A versão 1.4 saiu em 1,4 s. Depois veio a 2.0.")), "numbers with a dot or a comma stay whole");
        Equal("Quem fez foi J. Silva.", string.Join("|", CallWindowText.Sentences("Quem fez foi J. Silva.")), "an initial");
        Equal("Ele disse \"pronto.\"|Seguimos.", string.Join("|", CallWindowText.Sentences("Ele disse \"pronto.\" Seguimos.")), "a closing quote after the dot");
        Equal("Primeiro.|Segundo sem ponto", string.Join("|", CallWindowText.Sentences("Primeiro.\nSegundo sem ponto")), "a line break ends one too");
        Equal("sem maiúscula. continua junto", string.Join("|", CallWindowText.Sentences("sem maiúscula. continua junto")), "a small letter after the dot");
        Equal(0, CallWindowText.Sentences("").Count, "empty");
        Equal(0, CallWindowText.Sentences("   \n  ").Count, "only spaces");
        Equal(0, CallWindowText.Sentences(null).Count, "nothing");
        var text = "Na Clinix montei a API com Next.js e Supabase. Ela atende 40 clínicas, e.g. a matriz. O tempo caiu para 1,9 s! Quer que eu detalhe? Posso falar das filas.";
        var parts = CallWindowText.Sentences(text);
        Equal(5, parts.Count, "five sentences");
        Equal(text, string.Join(" ", parts), "nothing of the answer is lost");
    }

    public static void TheCallLineLabelDropsTheClock()
    {
        Equal("Meet · som chegando", CallWindowText.CallLabel("Meet · som chegando · 01:48"), "minutes");
        Equal("Ouvindo o PC · nenhum app de chamada", CallWindowText.CallLabel("Ouvindo o PC · nenhum app de chamada · 1:02:03"), "hours");
        Equal("Discord · sem som da chamada há 2 min", CallWindowText.CallLabel("Discord · sem som da chamada há 2 min"), "no clock to drop");
        Equal("O som do PC foi para o CABLE Input: você não ouve a chamada", CallWindowText.CallLabel("O som do PC foi para o CABLE Input: você não ouve a chamada"), "the red line stays whole");
    }

    /// Spec 015: what the app shows during a call is seen by whoever sees the screen. No window
    /// asks Windows to leave it out of captures, and the setting that did is gone.
    public static void NoWindowStaysOutOfTheCapture()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !(File.Exists(Path.Combine(dir.FullName, ".gitignore")) && Directory.Exists(Path.Combine(dir.FullName, "windows")))) dir = dir.Parent;
        Check(dir is not null, "inside the repository");
        var src = Path.Combine(dir!.FullName, "windows", "src");
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var found = Directory.EnumerateFiles(src, "*.cs", options)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f) is var t && (t.Contains("DisplayAffinity") || t.Contains("EXCLUDEFROMCAPTURE") || t.Contains("ShowInCapture")))
            .Select(Path.GetFileName).ToList();
        Equal(0, found.Count, $"no window hidden from captures ({string.Join(", ", found)})");
    }
}
