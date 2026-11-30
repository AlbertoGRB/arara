// Tests for spec 019 (áudio em qualquer ligação): the meeting app keeps CABLE Output as its mic
// for the whole call, Arara passes my microphone into the cable and stops it while a sentence is
// translated, and the Conexões say when the meeting app is wired wrong.
using Arara;
using static Arara.Connections;

static partial class Tests
{
    public static void TheMicGoesIntoTheCableOnlyWhileTheMeetingHearsIt()
    {
        Check(CableRoute.Relay(cableHeard: true, outIsCable: true, hasMic: true), "the meeting app reads CABLE Output: my mic goes in");
        Check(!CableRoute.Relay(cableHeard: false, outIsCable: true, hasMic: true), "nobody reads the cable: the mic stays closed");
        Check(!CableRoute.Relay(cableHeard: true, outIsCable: false, hasMic: true), "the voice goes to speakers: never the mic there, it would howl");
        Check(!CableRoute.Relay(cableHeard: true, outIsCable: true, hasMic: false), "no mic, nothing to pass");
    }

    public static void TheMicStopsFromThePressUntilItsVoiceHasPlayed()
    {
        Equal("Idle:True|Recording:False|Translating:False|Speaking:False|Failed:True",
            string.Join("|", Enum.GetValues<SpeakEngine.Phase>().Select(p => $"{p}:{CableRoute.Open(p)}")),
            "the room hears one voice at a time");
    }

    public static void TheCableIsNeverMyMic()
    {
        (string, bool)[] inputs = [("cable", true), ("usb", false), ("bt", false)];
        Equal("bt", CableRoute.Mic("bt", "usb", inputs), "the chosen one");
        Equal("usb", CableRoute.Mic("gone", "usb", inputs), "the chosen one unplugged: Windows' default");
        Equal("usb", CableRoute.Mic("cable", "cable", inputs), "the cable chosen, and the default: the first real mic");
        Equal("usb", CableRoute.Mic("", null, inputs), "nothing chosen and no default: the first real mic");
        Check(CableRoute.Mic(null, "cable", [("cable", true)]) is null, "only the cable: no mic");
    }

    public static void TheEchoIsTakenFromWhereTheCallPlays()
    {
        Func<string, bool> cable = id => id == "cable";
        Equal("usb", CableRoute.EchoReference("usb", "realtek", "realtek", cable), "where the meeting app plays");
        Equal("realtek", CableRoute.EchoReference(null, "realtek", "hdmi", cable), "else Windows' device for calls");
        Equal("hdmi", CableRoute.EchoReference(null, "cable", "hdmi", cable), "never the cable");
        Check(CableRoute.EchoReference(null, "cable", "cable", cable) is null, "nothing else: Windows chooses");
        Check(CableRoute.Loud(1) && CableRoute.Loud(9), "speakers, and a screen's speakers");
        Check(!CableRoute.Loud(3) && !CableRoute.Loud(5) && !CableRoute.Loud(null), "headphones, headsets and unknown ones don't count");
    }

    public static void TheConnectionsSayHowTheCableIsWired()
    {
        var heard = Get005(Ready005() with { CableHeardBy = ["Chrome (navegador)"] }, "out");
        Check(heard.State == State.Ok && heard.Detail == "CABLE Input · Chrome (navegador) ouve o CABLE Output", heard.Detail);
        var deaf = Get005(Ready005() with { InCall = ["Zoom"] }, "out");
        Check(deaf.State == State.Fail && deaf.Detail.StartsWith("Zoom não está no CABLE Output"), $"in a call on another mic: {deaf.Detail}");
        Equal(State.Ok, Get005(Ready005() with { InCall = ["Zoom"], Speak = false }, "out").State, "no Interpretação: the meeting app on the real mic is right");
        Equal(State.Ok, Get005(Ready005(), "out").State, "no call yet: what to choose, in green");

        var played = Get005(Ready005() with { CablePlayedBy = ["Zoom"] }, "call");
        Check(played.State == State.Fail && played.Detail.StartsWith("Zoom toca no CABLE Input"), $"the meeting app plays into the cable: {played.Detail}");

        var bt = Get005(Ready005() with { MicBluetooth = true }, "mic");
        Check(bt.State == State.Ok && bt.Detail.Contains("viva-voz"), $"Bluetooth works, and says why it sounds like a phone: {bt.Detail}");
        var through = Get005(Ready005() with { CableHeardBy = ["Zoom"] }, "mic");
        Check(through.Detail.EndsWith("passa para a chamada pelo VB-Cable"), through.Detail);
        Equal(State.Warn, Get005(Ready005() with { RelayEchoCancelled = false, CallOnSpeakers = true }, "mic").State, "no echo cancellation and the call on speakers");
        Equal(State.Ok, Get005(Ready005() with { RelayEchoCancelled = false, CallOnSpeakers = false }, "mic").State, "on headphones the mic doesn't hear the call");
        Equal(State.Fail, Get005(Ready005() with { RelayProblem = "o microfone não abriu" }, "mic").State, "the mic couldn't go into the cable");
        Equal("hear,suggest,base,call,mic,voice,out,export", string.Join(",", Build(Ready005() with { CableHeardBy = ["Zoom"], CablePlayedBy = ["Zoom"] }).Select(r => r.Id)), "no new rows: the same eight say it");
    }

    public static void ProgramsAreNamedAsTheWindowsSayThem()
    {
        Equal("Zoom", MicUse.NameOf("Zoom.exe"), "a meeting app");
        Equal("Chrome (navegador)", MicUse.NameOf("chrome.exe"), "a browser, marked as one");
        Equal("Teams", MicUse.NameOf("ms-teams.exe"), "the new Teams");
        Equal("obs64", MicUse.NameOf("obs64.exe"), "one not known: its file name");
    }
}
