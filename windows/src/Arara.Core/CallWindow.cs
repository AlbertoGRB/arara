using System.Text.RegularExpressions;

namespace Arara;

/// Fork (spec 015): the text rules of the call window, kept off the screen so they can be tested.
public static class CallWindowText
{
    // A sentence ends at . ! ? or …, maybe closed by a quote or a bracket, before a capital, a digit
    // or an opening quote: "1.4 s" and "e-mail.com" stay whole.
    static readonly Regex End = new(@"(?<=[.!?…][""'”»)]*)\s+(?=[\p{Lu}\d""'“«(])");

    // Where a dot is not the end: "Dr. Souza", "ex. Postgres". "etc." is left out, it usually ends one.
    static readonly HashSet<string> Short = new(StringComparer.OrdinalIgnoreCase)
    {
        "sr.", "sra.", "dr.", "dra.", "prof.", "profa.", "ex.", "p.", "pág.", "vs.", "aprox.",
        "e.g.", "i.e.", "mr.", "mrs.", "ms.", "st.", "no.", "nº.",
    };

    static readonly Regex Initial = new(@"^\p{Lu}\.$");
    static readonly Regex Clock = new(@"\s·\s\d+:\d{2}(:\d{2})?$");

    /// The answer in sentences, one under the other. Only on the screen: the text the AI sent is
    /// the same, and joined back with spaces nothing of it is lost.
    public static IReadOnlyList<string> Sentences(string? text)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        foreach (var block in text.Split('\n'))
        {
            var trimmed = block.Trim();
            if (trimmed.Length == 0) continue;
            string? pending = null;
            foreach (var part in End.Split(trimmed))
            {
                if (part.Length == 0) continue;
                pending = pending is null ? part : pending + " " + part;
                var last = pending[(pending.LastIndexOf(' ') + 1)..];
                if (Short.Contains(last) || Initial.IsMatch(last)) continue;
                list.Add(pending);
                pending = null;
            }
            if (pending is not null) list.Add(pending);
        }
        return list;
    }

    /// The call line (011) without its clock: the window's header shows the time on its own.
    public static string CallLabel(string line) => Clock.Replace(line, "");
}

/// Spec 027: where the call window goes on the work area: along the right edge (as before) or the
/// left one, as wide as chosen. `shadow` is the room the window keeps around its card for the shadow.
public static class CallWindowLayout
{
    public const int MinWidth = 400, MaxWidth = 640, DefaultWidth = 480;

    public readonly record struct Box(double Left, double Top, double Width, double Height);

    public static Box Place(double areaLeft, double areaTop, double areaWidth, double areaHeight, string side, int width, double shadow)
    {
        var w = Math.Clamp(width, MinWidth, MaxWidth) + 2 * shadow;
        var h = Math.Min(900, areaHeight - 32) + 2 * shadow;
        var left = side == "left" ? areaLeft + 16 - shadow : areaLeft + areaWidth - w - 16 + shadow;
        return new Box(left, areaTop + 16 - shadow, w, h);
    }
}
