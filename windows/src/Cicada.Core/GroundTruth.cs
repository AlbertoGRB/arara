using System.Globalization;

namespace Cicada;

/// The fork's per-session ground truth (spec 002): %APPDATA%\Cicada\gabarito.log, one line per
/// event, `gabarito t=<UTC ISO 8601 ms> evento=<name>`. For measuring a fraud detector against what
/// actually happened. NEVER words from the conversation: the event is one of a fixed set, and only
/// the time is written. A delivered suggestion, not a discarded one, is what counts as `sugestao`.
public static class GroundTruth
{
    static readonly object gate = new();
    static readonly string[] Events = ["pergunta_fim", "sugestao", "f9", "fala_inicio", "voz"];

    public static string File_ => Path.Combine(Paths.Root, "gabarito.log");

    public static string Line(string evento, DateTime utc)
    {
        if (!Events.Contains(evento)) throw new ArgumentException("evento");
        var t = utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        return $"gabarito t={t} evento={evento}";
    }

    /// Best effort: a full disk never stops the call.
    public static void Write(string evento)
    {
        var line = Line(evento, DateTime.UtcNow);
        lock (gate)
        {
            try { Directory.CreateDirectory(Paths.Root); System.IO.File.AppendAllText(File_, line + "\n"); }
            catch (Exception e) { Log.Debug($"gabarito: write failed {e.GetType().Name}"); }
        }
    }
}
