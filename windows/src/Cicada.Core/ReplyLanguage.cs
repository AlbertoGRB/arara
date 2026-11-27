namespace Cicada;

/// Fork: the language my voice answers in, from what the other side says. A real line (LongLine
/// seconds or more) moves it at once, so the first reply after a switch already goes out in the
/// new language; short ones ("ok", "sí") only two in a row, so one misheard word doesn't. Lines in
/// my own language never move it: a colleague's Portuguese in an English meeting keeps my voice in
/// English.
public sealed class ReplyLanguage
{
    public const double LongLine = 1.5;
    string? candidate;

    public string? Current { get; private set; }

    /// Takes one line of the other side; returns the language it moved from when it moved.
    public bool Heard(string? lang, double seconds, string mine, out string? from)
    {
        from = Current;
        // A line in my language (or none) between two short ones breaks the pair: "two in a row".
        if (string.IsNullOrEmpty(lang) || Same(lang, mine)) { candidate = null; return false; }
        if (Current is not null && Same(lang, Current)) { candidate = null; return false; }
        if (Current is null || seconds >= LongLine || (candidate is { } c && Same(c, lang))) { Current = lang; candidate = null; return true; }
        candidate = lang;
        return false;
    }

    public void Reset() { Current = null; candidate = null; }

    static bool Same(string a, string b) => VoiceCatalog.Key(a) == VoiceCatalog.Key(b);
}
