namespace Arara;

/// The talk bar's bars while the key is held: they follow the voice, so a press that hears you
/// shows it, and one that hears nothing (a quiet room, a mic that sends no sound) stays flat.
public sealed class VoiceMeter
{
    public const int Bars = 6;
    /// Heights in pixels: a bar at rest, and the tallest at full voice.
    public const double Low = 4, High = 18;
    // The still mark's outline (6, 11, 16, 12, 16, 8 px) as a share of the tallest bar.
    static readonly double[] shape = [0.4, 0.7, 1, 0.75, 1, 0.5];
    double shown;
    int frame;

    /// A packet's loudness, 0–1 on a decibel scale: -50 dBFS (a quiet room) and below is 0,
    /// -12 dBFS (speaking up close) and above is 1.
    public static float Loudness(ReadOnlySpan<short> pcm)
    {
        if (pcm.IsEmpty) return 0;
        double sum = 0;
        foreach (var s in pcm) sum += (double)s * s;
        var rms = Math.Sqrt(sum / pcm.Length) / 32768;
        if (rms <= 0) return 0;
        return (float)Math.Clamp((20 * Math.Log10(rms) + 50) / 38, 0, 1);
    }

    /// A recording's loudness `seconds` into it, over a packet's 20 ms, as if it were being said
    /// now; 0 past its end. For the dev pipe's fake mic, which stands in for the microphone.
    public static float At(short[] pcm, int rate, double seconds)
    {
        var start = (long)(seconds * rate);
        if (start < 0 || start >= pcm.Length) return 0;
        return Loudness(pcm.AsSpan((int)start, (int)Math.Min(rate / 50, pcm.Length - start)));
    }

    /// One frame: the latest loudness in, each bar's height out. Up at once and down over a few
    /// frames, so a pause between words doesn't drop the bars; each bar sways on its own beat so
    /// they don't move as one block.
    public double[] Next(float level)
    {
        var l = Math.Clamp(level, 0, 1);
        shown = l > shown ? shown + (l - shown) * 0.7 : shown * 0.75 + l * 0.25;
        if (shown < 0.01) shown = 0;
        frame++;
        var heights = new double[Bars];
        for (int i = 0; i < Bars; i++)
        {
            var sway = 0.7 + 0.3 * Math.Sin(frame * 0.9 + i * 1.9);
            heights[i] = Low + (High - Low) * Math.Clamp(shown * shape[i] * sway, 0, 1);
        }
        return heights;
    }
}
