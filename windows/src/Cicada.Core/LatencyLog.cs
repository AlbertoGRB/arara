using System.Text.RegularExpressions;

namespace Cicada;

/// The fork's speed log (spec 001): %APPDATA%\Cicada\latency.log, one line per stage,
/// `latency stage=<hear|suggest|speak> ms=<n> lang=<code>`. Never words from the conversation:
/// the stage is one of three names and the language is a code or "und".
public static class LatencyLog
{
    static readonly object gate = new();
    static readonly string[] Stages = ["hear", "suggest", "speak"];

    public static string File_ => Path.Combine(Paths.Root, "latency.log");

    public static string Line(string stage, double ms, string? lang)
    {
        if (!Stages.Contains(stage)) throw new ArgumentException("stage");
        var code = lang is not null && Regex.IsMatch(lang, @"^[a-z]{2,3}(-[A-Za-z0-9]{2,8})?\z") ? lang : "und";
        return $"latency stage={stage} ms={(int)Math.Round(Math.Max(0, ms))} lang={code}";
    }

    /// Best effort: a full disk never stops listening.
    public static void Write(string stage, double ms, string? lang)
    {
        var line = Line(stage, ms, lang);
        lock (gate)
        {
            try { Directory.CreateDirectory(Paths.Root); System.IO.File.AppendAllText(File_, line + "\n"); }
            catch (Exception e) { Log.Debug($"latency: write failed {e.GetType().Name}"); }
        }
    }

    /// Nearest rank: with 15 clips, p50 is the 8th and p95 the slowest.
    public static double Percentile(IReadOnlyList<double> values, double p)
    {
        if (values.Count == 0) return 0;
        var sorted = values.Order().ToList();
        var rank = (int)Math.Ceiling(p / 100 * sorted.Count);
        return sorted[Math.Clamp(rank, 1, sorted.Count) - 1];
    }
}
