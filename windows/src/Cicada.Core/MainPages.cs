using System.Globalization;
using System.Text.RegularExpressions;

namespace Cicada;

// Fork (spec 015, parte B): what the main window's pages say, kept off the screen so the rules are
// tested: each meeting's line in the list, the filter of prepared interviews, the questions a call
// left without base, and the Início's title and state. Portuguese only, as the fork's own screens.

public static class MeetingList
{
    public const string All = "todas";
    public const string Prepared = "preparadas";

    /// The other side by name: the meeting app's list (013) first, then the names the voices got
    /// (012); each once. With speaker recognition off (`voices`), only the meeting app's list.
    public static List<string> Names(Session s, bool voices = true)
    {
        var names = new List<string>();
        void Add(string n)
        {
            var t = n.Trim();
            if (t.Length > 0 && !names.Contains(t, StringComparer.OrdinalIgnoreCase)) names.Add(t);
        }
        foreach (var p in s.Participants ?? []) Add(p);
        if (voices) foreach (var (_, n) in SpeakerNames.Of(s).OrderBy(kv => kv.Key)) Add(n);
        return names;
    }

    /// Voices told apart on the other side (two at least), for when nobody has a name.
    static int Voices(Session s, bool voices) => voices ? SpeakerLabels.VoiceNumbers(s.Lines).Count : 0;

    /// "Maria Silva, João Souza", "… e mais 2", "3 pessoas", or "" when nothing tells.
    public static string Who(Session s, bool voices = true)
    {
        var names = Names(s, voices);
        if (names.Count > 0) return names.Count <= 3 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(2))} e mais {names.Count - 2}";
        return Voices(s, voices) is > 0 and var n ? $"{n} pessoas" : "";
    }

    /// "12:24" today and yesterday (the list's groups say the day), "03/11, 09:30" before. With
    /// `day` (the Início, with no groups): "Hoje, 12:24" and "Ontem, 17:47".
    public static string When(DateTimeOffset at, DateTimeOffset now, bool day = false, TimeZoneInfo? zone = null)
    {
        var z = zone ?? TimeZoneInfo.Local;
        var local = TimeZoneInfo.ConvertTime(at, z);
        var today = TimeZoneInfo.ConvertTime(now, z).Date;
        var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (local.Date == today) return day ? $"Hoje, {time}" : time;
        if (local.Date == today.AddDays(-1)) return day ? $"Ontem, {time}" : time;
        return $"{local.ToString("dd'/'MM", CultureInfo.InvariantCulture)}, {time}";
    }

    /// "32 min", "1 h 30 min", "2 h".
    public static string Length(TimeSpan d)
    {
        var m = Math.Max(1, (int)Math.Round(d.TotalMinutes));
        return m < 60 ? $"{m} min" : m % 60 == 0 ? $"{m / 60} h" : $"{m / 60} h {m % 60:00} min";
    }

    /// A meeting in the list: "12:24 · 32 min · Maria Silva, João Souza".
    public static string Line(Session s, DateTimeOffset now, bool live = false, bool voices = true, bool day = false, TimeZoneInfo? zone = null)
    {
        var parts = new List<string> { When(s.StartedAt, now, day, zone), live ? "ouvindo agora" : Length((s.EndedAt ?? now) - s.StartedAt) };
        if (Who(s, voices) is { Length: > 0 } who) parts.Add(who);
        return string.Join(" · ", parts);
    }

    /// The company of the preparation the meeting had, for its label; null when it had none.
    public static string? Company(Session s) => s.Prep?.Company?.Trim() is { Length: > 0 } c ? c : null;

    public static bool Shows(Session s, string filter) => filter != Prepared || Company(s) is not null;

    public static List<Session> Filter(IEnumerable<Session> all, string filter) => all.Where(s => Shows(s, filter)).ToList();

    /// "Com Maria Silva e João Souza" (or "Com 3 pessoas"); null when nobody is known.
    public static string? People(Session s, bool voices = true)
    {
        var names = Names(s, voices);
        if (names.Count > 0) return "Com " + Join(names);
        return Voices(s, voices) is > 0 and var n ? $"Com {n} pessoas" : null;
    }

    /// The detail's line under the title: "Com Maria Silva e João Souza · preparação Acme".
    public static string? With(Session s, bool voices = true)
    {
        var people = People(s, voices);
        var prep = Company(s) is { } c ? $"preparação {c}" : null;
        if (people is null) return prep is null ? null : char.ToUpperInvariant(prep[0]) + prep[1..];
        return prep is null ? people : $"{people} · {prep}";
    }

    /// "A", "A e B", "A, B e C".
    public static string Join(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Concat(items) : $"{string.Join(", ", items.Take(items.Count - 1))} e {items[^1]}";

    /// Spec 009: the answers outside the profile, once per question, the first time it was asked.
    /// The same questions the vault's "Perguntas sem base" gets (FolderExportFormat.Gaps).
    public static List<SuggestionRecord> Unanswered(Session s) =>
        (s.Suggestions ?? []).Where(a => a.Outside && a.Answer is { Length: > 0 })
            .DistinctBy(Asked, StringComparer.OrdinalIgnoreCase).ToList();

    /// The question as it was put to the user, on one line.
    public static string Asked(SuggestionRecord a) => FolderExportFormat.OneLine(a.Question.Length > 0 ? a.Question : a.Heard);
}

public static class PrepText
{
    /// "8 requisitos, 6 com base · 9 perguntas · 3 lacunas" (014's numbers, on the Início's card).
    public static string Numbers(InterviewPrep p) => string.Join(" · ", Tags(p));

    /// The same numbers as the Preparar page's three tags.
    public static string[] Tags(InterviewPrep p)
    {
        static string N(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
        var based = p.Requirements.Count(r => r.Fit != "nenhuma");
        return [$"{N(p.Requirements.Count, "requisito", "requisitos")}, {based} com base", N(p.Questions.Count, "pergunta", "perguntas"), N(p.Gaps.Count, "lacuna", "lacunas")];
    }

    /// A requirement's base in the job's map: "Forte", "Parcial" or "Sem base".
    public static string Fit(string fit) => fit switch { "forte" => "Forte", "parcial" => "Parcial", _ => "Sem base" };

    /// The company's summary (Markdown from the web search) as plain text for the page: links as
    /// their text, no bold or heading marks, bullets as dots. The vault's note keeps the Markdown.
    public static string Plain(string markdown)
    {
        var t = Regex.Replace(markdown.Replace("\r", ""), @"\[([^\]]+)\]\((https?://[^)\s]+)\)", "$1");
        t = t.Replace("**", "").Replace("__", "");
        t = Regex.Replace(t, @"(?m)^[ \t]*[-*][ \t]+", "• ");
        t = Regex.Replace(t, @"(?m)^[ \t]*#{1,6}[ \t]+", "");
        return t.Trim();
    }
}

/// The Início: how the call stands, from the Conexões (005) and the first steps.
public static class HomeState
{
    static int Count(IReadOnlyList<Connections.Row> rows, Connections.State s) => rows.Count(r => r.State == s);

    /// The one answer the Início's title, the menu's foot and the tray give: a red connection (the
    /// AI key among them) stops the call; yellow ones and the first run's tour (the test sound, the
    /// sample) don't.
    public static bool Blocked(IReadOnlyList<Connections.Row> rows) => Count(rows, Connections.State.Fail) > 0;

    public static string Title(bool listening, IReadOnlyList<Connections.Row> rows) =>
        listening ? "Ouvindo agora" : Blocked(rows) ? "Falta configurar" : "Pronto para a chamada";

    /// The line under the title: the Conexões in a sentence.
    public static string Line(IReadOnlyList<Connections.Row> rows)
    {
        var fail = rows.Where(r => r.State == Connections.State.Fail).Select(r => r.Title).ToList();
        var warn = Count(rows, Connections.State.Warn);
        if (fail.Count == 1) return $"{fail[0]} está em vermelho e impede a chamada.";
        if (fail.Count > 1) return $"{fail.Count} conexões em vermelho impedem a chamada: {string.Join(", ", fail)}.";
        if (warn == 0) return $"As {rows.Count} conexões estão em verde.";
        return $"{rows.Count - warn} de {rows.Count} conexões em verde. {(warn == 1 ? "O aviso não impede" : $"Os {warn} avisos não impedem")} a chamada.";
    }

    /// The menu's foot, on every page: "Pronto · 2 avisos".
    public static string Status(IReadOnlyList<Connections.Row> rows)
    {
        var fail = Count(rows, Connections.State.Fail);
        var warn = Count(rows, Connections.State.Warn);
        if (fail > 0) return $"Falta configurar · {fail} {(fail == 1 ? "conexão" : "conexões")}";
        return warn == 0 ? "Pronto" : $"Pronto · {warn} {(warn == 1 ? "aviso" : "avisos")}";
    }

    public static Connections.State Worst(IReadOnlyList<Connections.Row> rows) =>
        Count(rows, Connections.State.Fail) > 0 ? Connections.State.Fail : Count(rows, Connections.State.Warn) > 0 ? Connections.State.Warn : Connections.State.Ok;

    /// "Precisa de atenção": the red ones first, then the yellow, each in the Conexões' order.
    public static List<Connections.Row> Attention(IReadOnlyList<Connections.Row> rows) =>
        rows.Where(r => r.State != Connections.State.Ok).OrderBy(r => r.State == Connections.State.Fail ? 0 : 1).ToList();
}

/// The tray panel (015, parte C), a shortcut: how the app stands and the key to hold.
public static class TrayText
{
    /// Under the name: "Pronto · não está ouvindo", or "Ouvindo · 01:48" with the seconds heard.
    public static string Status(double? listeningFor, bool autoEnded, IReadOnlyList<Connections.Row> rows)
    {
        if (listeningFor is { } t) return "Ouvindo · " + Languages.Clock(t);
        var head = HomeState.Blocked(rows) ? "Falta configurar" : "Pronto";
        return head + (autoEnded ? " · a reunião encerrou sozinha" : " · não está ouvindo");
    }

    /// "Segure Ctrl direito para falar em inglês".
    public static string Talk(string key, string language) => $"Segure {key} para falar em {LanguageName(language)}";

    /// The language the room hears, as a sentence says it ("inglês").
    public static string LanguageName(string code) => code.Split('-')[0] switch
    {
        "en" => "inglês", "ja" => "japonês", "zh" => "chinês", "ko" => "coreano",
        "es" => "espanhol", "fr" => "francês", "de" => "alemão", "pt" => "português",
        _ => code,
    };
}
