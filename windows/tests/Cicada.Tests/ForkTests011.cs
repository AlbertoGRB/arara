// Tests for the Copiloto de Conversa fork's call line (011): what the suggestion window says about
// the call while listening, and the notice when a meeting app starts a call before listening.
using Cicada;
using static Cicada.Connections;

static partial class Tests
{
    static readonly Dictionary<string, string> Discord = new() { ["discord.exe"] = "Discord" };

    public static void TheCallLineSaysWhatIsHeard()
    {
        Equal(new LiveStatus.Line(State.Ok, "Discord · som chegando · 12:34"), LiveStatus.Of(["Discord"], silent: 2, elapsed: 754, speakersOnCable: false, ending: null), "the call, its sound, its time");
        Equal(new LiveStatus.Line(State.Ok, "Chrome (navegador) · som chegando · 00:40"), LiveStatus.Of(["Chrome (navegador)"], 0, 40, false, null), "Meet in a browser");
        Equal(new LiveStatus.Line(State.Warn, "Ouvindo o PC · nenhum app de chamada · 00:10"), LiveStatus.Of([], 2, 10, false, null), "no call app: it still hears the PC");
        Equal(State.Ok, LiveStatus.Of(["Discord"], 44, 600, false, null).State, "a pause is no warning");
        Equal(new LiveStatus.Line(State.Warn, "Discord · sem som da chamada há 50 s"), LiveStatus.Of(["Discord"], 50, 600, false, null), "nothing for a while");
        Equal("Ouvindo o PC · sem som da chamada há 2 min", LiveStatus.Of([], 130, 600, false, null).Text, "in minutes");
        Equal(new LiveStatus.Line(State.Fail, "O som do PC foi para o CABLE Input: você não ouve a chamada"), LiveStatus.Of(["Discord"], 0, 60, true, null), "the speakers went to the cable");
        Equal(new LiveStatus.Line(State.Warn, "O Chrome largou o microfone · termina em 17 s"), LiveStatus.Of(["Chrome (navegador)"], 0, 60, false, "O Chrome largou o microfone · termina em 17 s"), "ending, with the time left");
        Equal(State.Fail, LiveStatus.Of([], 0, 60, true, "Discord desligou · termina em 20 s").State, "not hearing the call says first");
    }

    public static void ACallThatStartsIsSaidOnce()
    {
        Equal("Discord", MicUse.Started(NoCalls, Discord), "a meeting app opened the mic");
        Equal(null, MicUse.Started(Discord, Discord), "said already");
        Equal(null, MicUse.Started(NoCalls, Chrome), "a browser holding the mic isn't a call");
        Equal("Zoom", MicUse.Started(Discord, new Dictionary<string, string> { ["discord.exe"] = "Discord", ["zoom.exe"] = "Zoom" }), "another app");
        Equal(null, MicUse.Started(Discord, NoCalls), "hanging up says nothing");
        Equal("Chrome (navegador),Discord", string.Join(",", MicUse.Said(new Dictionary<string, string> { ["discord.exe"] = "Discord", ["chrome.exe"] = "Chrome" })), "as the windows say them");
    }
}
