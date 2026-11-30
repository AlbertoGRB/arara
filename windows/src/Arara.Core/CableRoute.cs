namespace Arara;

/// Spec 019: the cable carries my own voice too. The meeting app keeps CABLE Output as its mic for
/// the whole call, and Arara passes the chosen microphone into CABLE Input (through Windows' echo
/// cancellation). From the press until its translated voice has played the mic stops, so the room
/// hears one voice at a time. Any mic works: a headset (wired, USB or Bluetooth), a desk mic, the
/// laptop's. Pure: the app reads the devices and the audio sessions.
public static class CableRoute
{
    /// Pass the mic into the cable: another program reads CABLE Output (the meeting app), the
    /// translated voice goes out on the cable, and there is a mic that isn't the cable. With the
    /// voice on speakers the mic would howl through them, so never there.
    public static bool Relay(bool cableHeard, bool outIsCable, bool hasMic) => cableHeard && outIsCable && hasMic;

    /// The mic goes through now: not from the press until its voice has played.
    public static bool Open(SpeakEngine.Phase phase) => phase is SpeakEngine.Phase.Idle or SpeakEngine.Phase.Failed;

    /// The mic for my voice, by endpoint id: the chosen one, else Windows' default, else the first;
    /// never an end of the cable (the room would hear itself).
    public static string? Mic(string? chosen, string? fallback, IReadOnlyList<(string Id, bool Cable)> inputs)
    {
        bool Usable(string? id) => id is { Length: > 0 } && inputs.Any(i => i.Id == id && !i.Cable);
        if (Usable(chosen)) return chosen;
        if (Usable(fallback)) return fallback;
        return inputs.Where(i => !i.Cable).Select(i => i.Id).FirstOrDefault();
    }

    /// The speakers the echo is taken from: where the meeting app plays, else Windows' device for
    /// calls, else for media; never the cable. Null leaves it to Windows.
    public static string? EchoReference(string? callPlaysOn, string? communications, string? multimedia, Func<string, bool> isCable) =>
        new[] { callPlaysOn, communications, multimedia }.FirstOrDefault(id => id is { Length: > 0 } && !isCable(id));

    /// Speakers the mic hears, by PKEY_AudioEndpoint_FormFactor: Speakers (1) and a screen's
    /// (DigitalAudioDisplayDevice, 9). Headphones, headsets and unknown ones don't count.
    public static bool Loud(int? formFactor) => formFactor is 1 or 9;
}
