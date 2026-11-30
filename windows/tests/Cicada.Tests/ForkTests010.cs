// Tests for the Copiloto de Conversa fork's call apps (010): Discord, WhatsApp and Slack known as
// meeting apps; a browser (Meet, Zoom or Teams on the web) ends a meeting it was in, unless the
// talk goes on; the Conexões page says which call is on.
using Cicada;

static partial class Tests
{
    static readonly Dictionary<string, string> Chrome = new() { ["chrome.exe"] = "Chrome" };

    public static void TheCallAppsPeopleUseAreKnown()
    {
        (string, long)[] entries =
        [
            (@"C:#Users#me#AppData#Local#Discord#app-1.0.9200#Discord.exe", 0),
            (@"C:#Users#me#AppData#Local#Discord#app-1.0.9100#Discord.exe", 134_205_257_065_925_261), // an old version, closed
            ("5319275A.WhatsAppDesktop_cv1g1gvanyjgm", 0),
            (@"C:#Users#me#AppData#Local#slack#app-4.41.0#slack.exe", 0),
            (@"C:#Program Files#Google#Chrome#Application#chrome.exe", 0),
            (@"C:#Program Files (x86)#Microsoft#Edge#Application#msedge.exe", 0),
        ];
        Equal("Discord=discord.exe,Slack=slack.exe,WhatsApp=5319275a.whatsappdesktop", string.Join(",", MicUse.Calls(entries).OrderBy(p => p.Value).Select(p => $"{p.Value}={p.Key}")), "meeting apps, browsers left out");
        Equal("Slack=91750d7e.slack", string.Join(",", MicUse.Calls([("91750D7E.Slack_8she8kybcnzg4", 0)]).Select(p => $"{p.Value}={p.Key}")), "Slack from the Store");

        var withBrowsers = MicUse.Calls(entries, browsers: true);
        Equal("Chrome=chrome.exe,Discord=discord.exe,Edge=msedge.exe,Slack=slack.exe,WhatsApp=5319275a.whatsappdesktop", string.Join(",", withBrowsers.OrderBy(p => p.Value).Select(p => $"{p.Value}={p.Key}")), "and the browsers, when asked");
        Check(MicUse.IsBrowser("chrome.exe") && !MicUse.IsBrowser("discord.exe"), "which is a browser");
        Check(!MicUse.AnyApp(Chrome), "a browser with the mic doesn't start a meeting");
        Check(MicUse.AnyApp(withBrowsers), "a meeting app does");
    }

    public static void ABrowserThatLetsGoEndsTheCallUnlessTheTalkGoesOn()
    {
        var w = Watch();
        Equal(null, w.Tick(At(10), Chrome, true), "in Meet");
        Equal(null, w.Tick(At(20), NoCalls, true), "it lets go");
        Equal(new MeetingEndWatch.Pending(MeetingEndWatch.Reason.BrowserLeft("Chrome"), At(50)), w.Waiting, "the grace");
        w.Heard(At(24));
        Equal("browser", w.Waiting?.Reason.Kind, "the last sentence still on its way doesn't count");
        Equal(MeetingEndWatch.Reason.BrowserLeft("Chrome"), w.Tick(At(50), NoCalls, true), "hung up");

        var muted = Watch();
        muted.Tick(At(10), Chrome, true); muted.Tick(At(20), NoCalls, true);
        muted.Heard(At(35));
        Equal(null, muted.Waiting, "the other person goes on talking: muted, not hung up");
        Equal(null, muted.Tick(At(60), NoCalls, true), "and it keeps listening");
        Equal(null, muted.Waiting, "the browser is forgotten");
        Equal(null, muted.Tick(At(70), Chrome, true), "it takes the mic again");
        Equal(null, muted.Tick(At(80), NoCalls, true), "and lets go again");
        Equal(new MeetingEndWatch.Pending(MeetingEndWatch.Reason.BrowserLeft("Chrome"), At(110)), muted.Waiting, "followed again");

        var both = Watch();
        both.Tick(At(10), new Dictionary<string, string> { ["chrome.exe"] = "Chrome", ["zoom.exe"] = "Zoom" }, true);
        both.Tick(At(20), NoCalls, true);
        Equal("app", both.Waiting?.Reason.Kind, "a meeting app hung up too: speech doesn't keep it");
        both.Heard(At(35));
        Equal("app", both.Waiting?.Reason.Kind, "still ending");
    }

    public static void TheConnectionsPageSaysWhichCallIsOn()
    {
        Equal("Alto-falantes (Realtek) · o app ouve o que toca aqui · em chamada: Discord", Get005(Ready005() with { InCall = ["Discord"] }, "call").Detail, "the call on now");
        Equal("Alto-falantes (Realtek) · o app ouve o que toca aqui · em chamada: Chrome (navegador)", Get005(Ready005() with { InCall = ["Chrome (navegador)"] }, "call").Detail, "a browser");
        Check(!Get005(Ready005(), "call").Detail.Contains("em chamada"), "no call yet: nothing to say");
        Equal(Connections.State.Ok, Get005(Ready005(), "call").State, "and no call is no warning");
    }
}
