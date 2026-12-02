using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Arara;

/// One question the calls left without base, however many times it came: how it was last put,
/// how many times, when last, where (the meeting and the second, for "Ver na reunião").
public sealed record StudyItem(string Question, int Times, DateTimeOffset Last, string SessionId, double T);

/// Spec 023: the questions outside the profile from every meeting, in one list to study. The
/// answer is the user's: typed in the app, it is written as a note with the question in the
/// answers folder, and from there it goes into the base (the folder is the one exception to "the
/// export folder is never read"). An empty note, or one with only the question, adds nothing.
public static class Study
{
    /// Inside the export folder, beside "Perguntas sem base".
    public const string Folder = "Respostas";

    /// The same question asked again counts once: compared without case, accents, punctuation
    /// or the spaces between words.
    public static string Key(string question)
    {
        var plain = question.Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(plain.Length);
        foreach (var ch in plain)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            b.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        }
        return string.Join(' ', b.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// Every meeting's questions outside the profile, once each: the most asked first, then the
    /// newest. `skip` leaves out the meeting still being heard.
    public static List<StudyItem> Items(IEnumerable<Session> sessions, string? skip = null)
    {
        var found = new Dictionary<string, StudyItem>();
        foreach (var s in sessions)
        {
            if (s.Id == skip) continue;
            foreach (var a in MeetingList.Unanswered(s))
            {
                var question = MeetingList.Asked(a);
                var key = Key(question);
                if (key.Length == 0) continue;
                var at = s.StartedAt.AddSeconds(a.T);
                if (found.TryGetValue(key, out var had))
                    found[key] = at > had.Last ? new StudyItem(question, had.Times + 1, at, s.Id, a.T) : had with { Times = had.Times + 1 };
                else found[key] = new StudyItem(question, 1, at, s.Id, a.T);
            }
        }
        return found.Values.OrderByDescending(i => i.Times).ThenByDescending(i => i.Last).ToList();
    }

    static readonly char[] NotInName = [.. Path.GetInvalidFileNameChars(), '\\', '/', ':', '*', '?', '"', '<', '>', '|', '[', ']', '#', '^'];

    /// The answer's note name: the question, without what a file or a link can't hold, at most
    /// 80 characters, cut at a space.
    public static string FileName(string question)
    {
        var b = new StringBuilder();
        foreach (var ch in question) b.Append(Array.IndexOf(NotInName, ch) >= 0 || char.IsControl(ch) ? ' ' : ch);
        var name = string.Join(' ', b.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > 80)
        {
            var cut = name.LastIndexOf(' ', 80);
            name = name[..(cut > 40 ? cut : 80)];
        }
        name = name.Trim().TrimEnd('.', ' ');
        return name.Length == 0 ? "Pergunta" : name;
    }

    public static string FileFor(string folder, string question) => Path.Combine(folder, FileName(question) + ".md");

    static readonly Regex Front = new(@"\A---[ \t]*\r?\n.*?\r?\n---[ \t]*(\r?\n|\z)", RegexOptions.Singleline);
    static readonly Regex Comment = new(@"<!--.*?-->|%%.*?%%", RegexOptions.Singleline);

    /// The note has an answer: something besides its front matter, comments and headings.
    public static bool HasAnswer(string text)
    {
        var t = Comment.Replace(Front.Replace(text, "", 1), "");
        return t.Replace("\r", "").Split('\n').Any(l => l.Trim() is { Length: > 0 } line && !line.StartsWith('#'));
    }

    /// The hint the first notes carried, before the answer was typed in the app: read back, it is
    /// left out.
    const string OldHint = "%% Escreva embaixo a sua resposta verdadeira, só com fatos seus. O que estiver escrito aqui entra na base das sugestões; este comentário não. %%";

    /// What the user wrote under the question: the note without its front matter, its title and the
    /// old hint. Anything else they added in Obsidian stays, so saving again keeps it.
    public static string Answer(string note)
    {
        var t = note.Replace("\r\n", "\n");
        t = t[Front.Match(t).Length..].TrimStart('\n');
        if (t.StartsWith("# ")) t = t.IndexOf('\n') is var end and >= 0 ? t[(end + 1)..] : "";
        return t.Replace(OldHint, "").Trim();
    }

    /// The note as the app writes it: the front matter the user gave it in Obsidian, the question
    /// as the title, then the answer.
    public static string Note(string question, string answer, string? before = null)
    {
        var front = before is null ? "" : Front.Match(before.Replace("\r\n", "\n")).Value;
        if (front.Length > 0 && !front.EndsWith('\n')) front += "\n";
        var body = answer.Replace("\r\n", "\n").Trim();
        return $"{front}# {FolderExportFormat.OneLine(question)}\n\n{(body.Length > 0 ? body + "\n" : "")}";
    }

    /// The answer already written for the question, "" when there is none.
    public static string Read(string folder, string question)
    {
        var file = FileFor(folder, question);
        return File.Exists(file) ? Answer(File.ReadAllText(file)) : "";
    }

    /// Writes the answer typed in the app into the question's note, in the Obsidian folder. An empty
    /// answer makes no note; one already there keeps its front matter.
    public static string? Save(string folder, string question, string answer)
    {
        var file = FileFor(folder, question);
        var before = File.Exists(file) ? File.ReadAllText(file) : null;
        if (before is null && answer.Trim().Length == 0) return null;
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, Note(question, answer, before), new UTF8Encoding(false));
        return file;
    }
}
