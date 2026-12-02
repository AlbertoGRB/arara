// Tests for the talk bar's bars while the key is held: they follow the voice, flat when nothing
// is heard.
using Arara;

static partial class Tests
{
    static short[] Steady(short amplitude, int n = 160) => Enumerable.Repeat(amplitude, n).ToArray();

    public static void LoudnessFollowsTheVoice()
    {
        Equal(0f, VoiceMeter.Loudness([]), "no samples");
        Equal(0f, VoiceMeter.Loudness(new short[160]), "silence");
        Equal(0f, VoiceMeter.Loudness(Steady(100)), "a quiet room (-50 dBFS)");
        Equal(1f, VoiceMeter.Loudness(Steady(short.MaxValue)), "full scale");
        Equal(1f, VoiceMeter.Loudness(Steady(short.MinValue)), "full scale, negative");
        var speaking = VoiceMeter.Loudness(Steady(3277));
        Check(speaking > 0.7f && speaking < 0.85f, $"speaking at a normal distance (-20 dBFS): {speaking}");
        Check(VoiceMeter.Loudness(Steady(1000)) < VoiceMeter.Loudness(Steady(3000)) && VoiceMeter.Loudness(Steady(3000)) < VoiceMeter.Loudness(Steady(10000)), "louder is higher");
    }

    public static void TheFakeMicMovesTheBarsAsItIsSaid()
    {
        // A second of silence, then a second of voice: the dev pipe's fake mic, at 16 kHz.
        var pcm = new short[32000];
        Array.Fill(pcm, (short)3277, 16000, 16000);
        Equal(0f, VoiceMeter.At(pcm, 16000, 0.5), "the silence");
        Equal(VoiceMeter.Loudness(Steady(3277)), VoiceMeter.At(pcm, 16000, 1.5), "the voice, as the mic would give it");
        Equal(0f, VoiceMeter.At(pcm, 16000, 2.5), "past its end");
        Equal(0f, VoiceMeter.At(pcm, 16000, -1), "before it");
        Check(VoiceMeter.At(pcm, 16000, 1.999) > 0, "the last packet, shorter");
    }

    public static void TheBarsStayFlatWhenNothingIsHeard()
    {
        var meter = new VoiceMeter();
        for (int f = 0; f < 10; f++)
            foreach (var h in meter.Next(0)) Equal(VoiceMeter.Low, h, $"frame {f}: a bar at rest");
        Equal(VoiceMeter.Bars, meter.Next(0).Length, "one height per bar");
    }

    public static void TheBarsMoveWithTheVoice()
    {
        var meter = new VoiceMeter();
        double tallest = 0;
        double[] last = [];
        for (int f = 0; f < 25; f++)
        {
            var heights = meter.Next(1);
            foreach (var h in heights) Check(h <= VoiceMeter.High && h >= VoiceMeter.Low, $"frame {f}: {h} within the bar");
            if (f >= 2) foreach (var h in heights) Check(h > VoiceMeter.Low + 1, $"frame {f}: every bar up while speaking ({h})");
            if (f >= 2) Check(heights.Distinct().Count() > 1, $"frame {f}: the bars don't move as one block");
            if (f >= 2) Check(!heights.SequenceEqual(last), $"frame {f}: still voice, the bars still move");
            tallest = Math.Max(tallest, heights.Max());
            last = heights;
        }
        Check(tallest >= VoiceMeter.High - 1, $"full voice reaches the top ({tallest})");
        Check(new VoiceMeter().Next(2).Max() <= VoiceMeter.High && new VoiceMeter().Next(-1).Max() == VoiceMeter.Low, "a level out of 0–1 is held to it");
    }

    public static void TheBarsFallWhenTheVoiceStops()
    {
        var meter = new VoiceMeter();
        for (int f = 0; f < 25; f++) meter.Next(1);
        Check(meter.Next(0).Max() > VoiceMeter.Low + 3, "not at once: a pause between words still shows");
        for (int f = 0; f < 20; f++) meter.Next(0);
        foreach (var h in meter.Next(0)) Equal(VoiceMeter.Low, h, "back at rest");
    }
}
