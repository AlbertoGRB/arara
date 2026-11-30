namespace Arara;

/// Fork (011): the line in the call window while listening (spec 015; before, the suggestion window), so a glance says the call is
/// heard: which call, whether its sound is coming, for how long. Green, yellow or red as on the
/// Conexões page.
public static class LiveStatus
{
    public sealed record Line(Connections.State State, string Text);

    /// Longer than a pause in a talk (the other side listening while you answer).
    public const double QuietAfter = 45;

    /// `calls`: as said ("Discord", "Chrome (navegador)"). `silent`: seconds without the call's sound
    /// or anyone's words. `ending`: the meeting's ending line with its time left, while one is pending.
    /// `mic` (spec 021): why my mic isn't reaching the call through the cable (MicRelay.Error), or null.
    public static Line Of(IReadOnlyList<string> calls, double silent, double elapsed, bool speakersOnCable, string? ending, string? mic = null)
    {
        if (speakersOnCable) return new(Connections.State.Fail, "O som do PC foi para o CABLE Input: você não ouve a chamada");
        if (mic is not null) return new(Connections.State.Fail, $"Sua voz não chega à chamada: {mic}");
        if (ending is not null) return new(Connections.State.Warn, ending);
        var who = calls.Count > 0 ? string.Join(", ", calls) : "Ouvindo o PC";
        if (silent >= QuietAfter) return new(Connections.State.Warn, $"{who} · sem som da chamada há {Ago(silent)}");
        if (calls.Count == 0) return new(Connections.State.Warn, $"{who} · nenhum app de chamada · {Languages.Clock(elapsed)}");
        return new(Connections.State.Ok, $"{who} · som chegando · {Languages.Clock(elapsed)}");
    }

    static string Ago(double s) => s < 60 ? $"{(int)s} s" : $"{(int)(s / 60)} min";
}
