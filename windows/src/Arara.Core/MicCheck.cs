namespace Arara;

/// Spec 021: a microphone that stopped sending sound is said, not left silent. A press held long
/// enough that got almost none of its samples used to end as a tap, with no word.
public static class MicCheck
{
    /// Shorter is a tap, and a stream still opening may not have sent anything yet.
    public const double HeldAtLeast = 0.6;

    /// Held `held` seconds, the mic gave `samples` at `rate`: under a quarter is a mic not sending.
    public static bool Dead(double held, int samples, int rate) => held >= HeldAtLeast && samples < held * rate * 0.25;

    /// For the press's report, with where another mic is chosen.
    public static string Said(string? mic) =>
        $"O microfone {(mic is { Length: > 0 } ? mic + " " : "")}não mandou som. Reconecte o fone ou escolha outro em Configurações › Interpretação.";
}

/// Spec 021: when the relay's mic last sent a packet. While a mic works its packets come every
/// 10 ms, silent ones too (a muted mic still sends them); none for 3 s is a mic gone quiet without
/// an error, and the meeting hears nothing from you.
public sealed class MicWatch
{
    public const double DeadAfter = 3;

    readonly Func<long> now;
    long last;

    /// `clock` in milliseconds; Environment.TickCount64 when not given.
    public MicWatch(Func<long>? clock = null)
    {
        now = clock ?? (() => Environment.TickCount64);
        last = now();
    }

    public void Packet() => Interlocked.Exchange(ref last, now());

    public bool Dead => (now() - Interlocked.Read(ref last)) / 1000.0 >= DeadAfter;
}
