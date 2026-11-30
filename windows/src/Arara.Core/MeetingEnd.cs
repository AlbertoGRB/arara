namespace Arara;

/// When a meeting is over (MeetingEnd.swift), so one nobody ended doesn't run on for hours and pull
/// the next video or meeting into its notes.
///
/// Two signals, as on the Mac. The main one: a meeting app (Zoom, 腾讯会议…) that was reading a
/// microphone during this meeting lets go of it, which is what hanging up looks like from outside; a
/// short grace covers switching devices. The fallback, for meetings in a browser or in the room:
/// nothing was recognised for a while ("nothing recognised" counts words, not sound, so background
/// music doesn't keep a meeting alive). While a meeting app is still in a call, silence doesn't
/// count. Pure: the controller ticks it with the clock and `MicUse.Calls`.
public sealed class MeetingEndWatch
{
    public enum Silence { Prompt, End, Off }

    /// `LateWords`: words this long after a browser let go are new talk (fork, 010); sooner, they
    /// can be the last sentence still on its way from the AI service.
    public sealed record Config(bool FollowApps = true, Silence Silence = Silence.Prompt, double SilenceAfter = 600,
                                double Countdown = 60, double AppGrace = 30, double LateWords = 8);

    /// Why the meeting ends: an app hung up (its name), silence, or nobody spoke at all (nothing to
    /// keep, so it just stops, without a countdown).
    public sealed record Reason(string Kind, string Name = "")
    {
        public static readonly Reason SilenceEnd = new("silence");
        public static readonly Reason Nobody = new("nobody");
        public static Reason AppLeft(string name) => new("app", name);
        /// Fork (010): only browsers were in the call (Meet, Zoom or Teams on the web) and let go of
        /// the mic. A hang-up unless the talk goes on, since a browser can let go for other reasons.
        public static Reason BrowserLeft(string name) => new("browser", name);
        public override string ToString() => Name.Length > 0 ? $"{Kind}({Name})" : Kind;
    }

    public sealed record Pending(Reason Reason, DateTimeOffset Deadline);

    public Config Settings;
    public Pending? Waiting { get; private set; }
    public DateTimeOffset LastSpeech { get; private set; }
    /// Meeting apps seen in a call during this meeting (id → name).
    public Dictionary<string, string> InCall { get; private set; } = [];
    // Messengers that took the mic once a browser had been on it in this meeting, or with it (fork,
    // 010): a voice message or a clip in the middle of a Meet call, not the call. One that took it
    // before any browser is a call. When it can't be told, it is a clip: ending a Meet call in the
    // middle is worse than a WhatsApp call ending by silence. A browser once seen counts for the
    // whole meeting, even once it is forgotten or after 继续记录 (Meet may only have muted), and
    // clips alone are no call.
    readonly HashSet<string> clips = [];
    bool browserSeen;

    void Add(IReadOnlyDictionary<string, string> calls)
    {
        browserSeen |= calls.Keys.Any(MicUse.IsBrowser);
        foreach (var (id, name) in calls)
        {
            if (browserSeen && MicUse.IsMessenger(id) && !InCall.ContainsKey(id)) clips.Add(id);
            InCall[id] = name;
        }
    }

    void ForgetBrowsers()
    {
        InCall = InCall.Where(c => App(c.Key)).ToDictionary();
        clips.Clear();
    }

    bool App(string id) => !MicUse.IsBrowser(id) && !clips.Contains(id);

    public MeetingEndWatch(Config config, DateTimeOffset start)
    {
        Settings = config;
        LastSpeech = start;
    }

    /// Words were recognised (theirs or mine): a silence countdown stops. A hang-up doesn't: the
    /// next video would talk over it. A browser's does, once the words are new (fork, 010): the call
    /// goes on, so the browser is forgotten until it reads a mic again.
    public void Heard(DateTimeOffset now)
    {
        LastSpeech = now;
        if (Waiting?.Reason.Kind == "silence") Waiting = null;
        else if (Waiting is { Reason.Kind: "browser" } p && now >= p.Deadline.AddSeconds(Settings.LateWords - Settings.AppGrace))
        {
            Waiting = null;
            ForgetBrowsers();
        }
    }

    /// 继续记录: forget the hang-up and start counting silence again.
    public void KeepGoing(DateTimeOffset now)
    {
        Waiting = null;
        LastSpeech = now;
        InCall = [];
        clips.Clear();
    }

    /// `calls`: meeting apps reading a microphone now. `said`: the meeting has lines. One without
    /// keeps listening for the silence time, then stops quietly. Returns why it ends now, if it does.
    public Reason? Tick(DateTimeOffset now, IReadOnlyDictionary<string, string> calls, bool said)
    {
        var c = Settings;
        // A browser holding a mic isn't necessarily a call (fork, 010): it doesn't hold off silence.
        bool inACall = c.FollowApps && MicUse.AnyApp(calls);
        double silent = (now - LastSpeech).TotalSeconds;
        if (!said)
        {
            // Only who reads a mic now; what came first still says which messenger is a clip.
            InCall = c.FollowApps ? InCall.Where(p => calls.ContainsKey(p.Key)).ToDictionary() : [];
            if (c.FollowApps) Add(calls);
            clips.IntersectWith(InCall.Keys);
            Waiting = null;
            return c.Silence != Silence.Off && !inACall && silent >= c.SilenceAfter ? Reason.Nobody : null;
        }
        bool appWaiting = Waiting?.Reason.Kind is "app" or "browser";
        if (c.FollowApps)
        {
            Add(calls);
            // With a meeting app in the call (Zoom, Teams, a WhatsApp call…), it alone says when it is
            // over: a browser that keeps a mic open (a tab, a dictation) doesn't hold the meeting on
            // after Zoom hangs up. With only browsers and clips, all of them must let go; clips with
            // no browser beside them end by silence.
            var apps = InCall.Where(p => App(p.Key)).ToList();
            List<KeyValuePair<string, string>> watched = apps.Count > 0 ? apps : InCall.Keys.Any(MicUse.IsBrowser) ? [.. InCall] : [];
            bool hungUp = watched.Count > 0 && watched.All(p => !calls.ContainsKey(p.Key));
            if (appWaiting && !hungUp) Waiting = null; // rejoined
            if (hungUp && (Waiting is null || Waiting.Reason.Kind == "silence"))
            {
                var name = watched.OrderBy(p => p.Key, StringComparer.Ordinal).First().Value;
                // A browser's call (with a clip beside it or not) is named after the browser, and talk
                // going on keeps it.
                var browser = watched.Where(p => MicUse.IsBrowser(p.Key)).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value).FirstOrDefault();
                var why = browser is not null ? Reason.BrowserLeft(browser) : Reason.AppLeft(name);
                Waiting = new Pending(why, now.AddSeconds(c.AppGrace));
            }
        }
        else if (appWaiting) Waiting = null;
        if (Waiting is null && c.Silence != Silence.Off && !inACall && silent >= c.SilenceAfter)
        {
            if (c.Silence == Silence.End) return Reason.SilenceEnd;
            Waiting = new Pending(Reason.SilenceEnd, now.AddSeconds(c.Countdown));
        }
        if ((c.Silence == Silence.Off || inACall) && Waiting?.Reason.Kind == "silence") Waiting = null;
        if (Waiting is { } p && now >= p.Deadline)
        {
            Waiting = null;
            return p.Reason;
        }
        return null;
    }

    public static Silence ParseSilence(string s) => s switch { "end" => Silence.End, "off" => Silence.Off, _ => Silence.Prompt };
}

/// Which meeting apps are reading a microphone, from what Windows records for its privacy settings:
/// under HKCU\…\CapabilityAccessManager\ConsentStore\microphone every app that used the mic has a key
/// (desktop apps under NonPackaged, by their path with `#` for `\`; Store apps by package family)
/// whose LastUsedTimeStop is 0 while it has the mic open. The reading is in the app; this is pure.
public static class MicUse
{
    /// Dedicated meeting apps (lower case program or package family prefix) → the name shown.
    /// Browsers aren't here, as on the Mac: a browser holding a mic isn't necessarily a meeting.
    static readonly (string Key, string Name)[] Apps =
    [
        ("zoom.exe", "Zoom"), ("wemeetapp.exe", "腾讯会议"), ("feishu.exe", "飞书"), ("lark.exe", "Lark"),
        ("dingtalk.exe", "钉钉"), ("wxwork.exe", "企业微信"), ("teams.exe", "Teams"), ("ms-teams.exe", "Teams"), ("msteams_", "Teams"),
        ("ciscocollabhost.exe", "Webex"), ("webex.exe", "Webex"), ("cisco.webex", "Webex"),
        // Fork (010): the calls people here have, as Windows names them (Discord per version folder,
        // WhatsApp and Slack's Store packages).
        ("discord.exe", "Discord"), ("discordptb.exe", "Discord"), ("discordcanary.exe", "Discord"),
        ("5319275a.whatsappdesktop_", "WhatsApp"), ("whatsapp.exe", "WhatsApp"),
        ("slack.exe", "Slack"), ("91750d7e.slack_", "Slack"),
    ];

    /// Fork (010): browsers, for a meeting already on (Meet, Zoom or Teams on the web). Never to
    /// start one: a browser holding a mic isn't necessarily a meeting.
    static readonly (string Key, string Name)[] Browsers =
    [
        ("chrome.exe", "Chrome"), ("msedge.exe", "Edge"), ("firefox.exe", "Firefox"),
        ("brave.exe", "Brave"), ("opera.exe", "Opera"), ("vivaldi.exe", "Vivaldi"),
    ];

    public static bool IsBrowser(string program) => Browsers.Any(b => b.Key == program);

    // Apps whose mic also records voice messages and clips (WhatsApp, Slack): in a call they keep
    // the meeting on and end it, but they never start one nor say a call began.
    static readonly string[] Messengers = ["5319275a.whatsappdesktop", "whatsapp.exe", "slack.exe", "91750d7e.slack"];

    public static bool IsMessenger(string program) => Messengers.Contains(program);

    /// A meeting app, not only a browser: in a call now.
    public static bool AnyApp(IReadOnlyDictionary<string, string> calls) => calls.Keys.Any(k => !IsBrowser(k));

    /// A meeting app that may start the next meeting: neither a browser nor a messenger.
    public static bool Starts(IReadOnlyDictionary<string, string> calls) => calls.Keys.Any(k => !IsBrowser(k) && !IsMessenger(k));

    /// Fork (011): a meeting app that opened the mic since the last reading (its name), to say so
    /// once. Browsers and messengers never: a mic held there isn't necessarily a call.
    public static string? Started(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> now) =>
        now.Where(p => !IsBrowser(p.Key) && !IsMessenger(p.Key) && !before.ContainsKey(p.Key)).Select(p => p.Value).Order(StringComparer.Ordinal).FirstOrDefault();

    /// Spec 019: a program by the name the windows say ("chrome.exe" → "Chrome (navegador)"); one not
    /// known, by its file name.
    public static string NameOf(string program)
    {
        var p = program.ToLowerInvariant();
        foreach (var (k, name) in Apps) if (k.EndsWith('_') ? p.StartsWith(k, StringComparison.Ordinal) : p == k) return name;
        foreach (var (k, name) in Browsers) if (p == k) return $"{name} (navegador)";
        return Path.GetFileNameWithoutExtension(program);
    }

    /// The calls as the windows say them: by name, a browser marked as one.
    public static List<string> Said(IReadOnlyDictionary<string, string> calls) =>
        [.. calls.OrderBy(p => p.Value, StringComparer.Ordinal).Select(p => IsBrowser(p.Key) ? $"{p.Value} (navegador)" : p.Value)];

    /// `entries`: each key's name (a path like "C:#Program Files#Zoom#bin#Zoom.exe" or a package family)
    /// and its LastUsedTimeStop. → {program: name} for the meeting apps using a mic now, and the
    /// browsers too when asked.
    public static Dictionary<string, string> Calls(IEnumerable<(string Key, long LastUsedTimeStop)> entries, bool browsers = false)
    {
        var byName = new SortedDictionary<string, string>(StringComparer.Ordinal); // one entry per app
        (string Key, string Name)[] known = browsers ? [.. Apps, .. Browsers] : Apps;
        foreach (var (key, stop) in entries)
        {
            if (stop != 0) continue;
            var program = key.Split('#', '\\').Last().ToLowerInvariant();
            foreach (var (k, name) in known)
            {
                if (k.EndsWith('_') ? program.StartsWith(k, StringComparison.Ordinal) : program == k)
                {
                    if (!byName.ContainsKey(name)) byName[name] = k.TrimEnd('_');
                    break;
                }
            }
        }
        return byName.ToDictionary(p => p.Value, p => p.Key);
    }
}
