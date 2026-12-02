using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Arara;

/// One question the calls left without base, however many times it came: how it was last put,
/// how many times, when last, where (the meeting and the second, for "Ver na reunião").
public sealed record StudyItem(string Question, int Times, DateTimeOffset Last, string SessionId, double T)
{
    /// The other ways it was put, so an answer already written under one of them is found.
    public IReadOnlyList<string> Also { get; init; } = [];
}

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
    /// newest. The same question put in other words counts once too (Alike), and once per meeting.
    /// `skip` leaves out the meeting still being heard.
    public static List<StudyItem> Items(IEnumerable<Session> sessions, string? skip = null)
    {
        var groups = new List<Group>();
        foreach (var s in sessions)
        {
            if (s.Id == skip) continue;
            var here = new HashSet<Group>();
            foreach (var a in MeetingList.Unanswered(s))
            {
                var question = Asked(s, a);
                var key = Key(question);
                if (key.Length == 0) continue;
                var words = VaultBase.Words(question).ToHashSet();
                var g = groups.Find(x => x.Forms.Any(f => f.Key == key || Alike(f.Words, words)));
                if (g is null) groups.Add(g = new Group());
                g.Forms.Add((key, words));
                foreach (var put in new[] { question, MeetingList.Asked(a) })
                    if (!g.Spellings.Contains(put)) g.Spellings.Add(put);
                if (!here.Add(g)) continue;
                var at = s.StartedAt.AddSeconds(a.T);
                g.Item = g.Item is null ? new StudyItem(question, 1, at, s.Id, a.T)
                    : at > g.Item.Last ? new StudyItem(question, g.Item.Times + 1, at, s.Id, a.T)
                    : g.Item with { Times = g.Item.Times + 1 };
            }
        }
        return groups.Select(g => g.Item! with { Also = g.Spellings.Where(p => p != g.Item!.Question).ToList() })
            .OrderByDescending(i => i.Times).ThenByDescending(i => i.Last).ToList();
    }

    sealed class Group
    {
        public readonly List<(string Key, HashSet<string> Words)> Forms = [];
        public readonly List<string> Spellings = [];
        public StudyItem? Item;
    }

    /// Two ways of putting one question: the same words about what it asks (VaultBase.Words, without
    /// the ones every question has), or all of one's and more, when the one has at least two:
    /// "Kubernetes em produção?" and "Kubernetes em produção? Como fez o deploy?".
    static bool Alike(HashSet<string> a, HashSet<string> b)
    {
        var (small, big) = a.Count <= b.Count ? (a, b) : (b, a);
        return small.Count > 0 && small.IsSubsetOf(big) && (small.Count >= 2 || small.Count == big.Count);
    }

    /// The question in Portuguese, as Estudar lists it. A record from before the question was
    /// checked (SuggestPrompt.QuestionInPortuguese) may have it as it was heard; then the line's
    /// translation, kept with the meeting, stands in.
    public static string Asked(Session s, SuggestionRecord a)
    {
        var line = a.Line is { } id ? s.Lines.Find(l => l.Id == id) : null;
        var pt = line is { Dst.Length: > 0 } && line.DstLang.StartsWith("pt", StringComparison.OrdinalIgnoreCase) ? line.Dst : null;
        var question = SuggestPrompt.QuestionInPortuguese(a.Question, a.Heard, line?.SrcLang, pt);
        return FolderExportFormat.OneLine(question.Length > 0 ? question : a.Heard);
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

    /// An item's note: one already written under any way the question was put, else a new one
    /// under the question as it is shown.
    public static string FileFor(string folder, StudyItem item) =>
        item.Also.Prepend(item.Question).Select(q => FileFor(folder, q)).FirstOrDefault(File.Exists) ?? FileFor(folder, item.Question);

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
    public static string Read(string folder, string question) => ReadNote(FileFor(folder, question));
    public static string Read(string folder, StudyItem item) => ReadNote(FileFor(folder, item));

    static string ReadNote(string file) => File.Exists(file) ? Answer(File.ReadAllText(file)) : "";

    /// Writes the answer typed in the app into the question's note, in the Obsidian folder. An empty
    /// answer makes no note; one already there keeps its front matter, and takes the question as
    /// it is shown now as its title.
    public static string? Save(string folder, string question, string answer) => SaveNote(folder, FileFor(folder, question), question, answer);
    public static string? Save(string folder, StudyItem item, string answer) => SaveNote(folder, FileFor(folder, item), item.Question, answer);

    static string? SaveNote(string folder, string file, string question, string answer)
    {
        var before = File.Exists(file) ? File.ReadAllText(file) : null;
        if (before is null && answer.Trim().Length == 0) return null;
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, Note(question, answer, before), new UTF8Encoding(false));
        return file;
    }
}
