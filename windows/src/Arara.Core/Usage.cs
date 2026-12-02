using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Arara;

/// Spec 024: what one step of a meeting spent with one service and model. Tokens are the
/// service's own count when it sends one (`usage` in its reply); the voice's are counted from the
/// text and the audio (`Estimated`).
public sealed class UsageEntry
{
    /// "ouvir", "sua fala", "tradução", "sugestões", "nomes", "notas" or "voz".
    [JsonPropertyName("step")] public string Step { get; set; } = "";
    [JsonPropertyName("provider")] public string Provider { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("calls")] public int Calls { get; set; }
    [JsonPropertyName("failed")] public int Failed { get; set; }
    /// The answered calls' time, summed (the voice's: until its first audio).
    [JsonPropertyName("seconds")] public double Seconds { get; set; }
    [JsonPropertyName("slowest")] public double Slowest { get; set; }
    [JsonPropertyName("textIn")] public long TextIn { get; set; }
    [JsonPropertyName("cachedIn")] public long CachedIn { get; set; }
    [JsonPropertyName("audioIn")] public long AudioIn { get; set; }
    [JsonPropertyName("textOut")] public long TextOut { get; set; }
    [JsonPropertyName("audioOut")] public long AudioOut { get; set; }
    /// Seconds of speech sent to be heard.
    [JsonPropertyName("audioSeconds")] public double AudioSeconds { get; set; }
    /// The voice: characters read out and seconds of voice made.
    [JsonPropertyName("chars")] public long Chars { get; set; }
    [JsonPropertyName("voiceSeconds")] public double VoiceSeconds { get; set; }
    [JsonPropertyName("estimated")] public bool Estimated { get; set; }
}

/// Spec 024: a meeting's use of the AI services, kept in its record ("usage"). Meetings from
/// before it have none.
public sealed class MeetingUsage
{
    [JsonPropertyName("entries")] public List<UsageEntry> Entries { get; set; } = [];
    /// The principal of each function when the meeting began ("ouvir" → "openai"): a call another
    /// service answered was the reserve's.
    [JsonPropertyName("principal")] public Dictionary<string, string> Principal { get; set; } = [];
}

/// Spec 024: counts the meeting being heard. One meeting at a time: what any service does while it
/// is open is the meeting's (the room side, the user's own speech and the final notes included).
public sealed class UsageMeter
{
    /// The app's; null in tests and tools, where nothing is counted.
    public static UsageMeter? Shared { get; set; }

    readonly object gate = new();
    string? open;
    MeetingUsage? usage;

    /// A meeting begins: the one before, if still open (its final notes not yet written), is
    /// handed back to be kept.
    public (string Id, MeetingUsage Usage)? Open(string sessionId, IReadOnlyDictionary<string, string> principal)
    {
        lock (gate)
        {
            (string, MeetingUsage)? before = open is { } id && usage is { } u ? (id, u) : null;
            open = sessionId;
            usage = new MeetingUsage { Principal = new Dictionary<string, string>(principal) };
            return before;
        }
    }

    /// What the meeting has spent so far, as a copy; null when it isn't the one open.
    public MeetingUsage? Snapshot(string sessionId)
    {
        lock (gate) return open == sessionId && usage is { } u ? Json.Read<MeetingUsage>(Json.Write(u)) : null;
    }

    /// The meeting is over (its final notes written): what it spent, and nothing counted after.
    public MeetingUsage? Close(string sessionId)
    {
        lock (gate)
        {
            if (open != sessionId) return null;
            var u = usage;
            open = null; usage = null;
            return u;
        }
    }

    UsageEntry? Entry(string step, string provider, string model)
    {
        if (usage is null) return null;
        var e = usage.Entries.Find(x => x.Step == step && x.Provider == provider && x.Model == model);
        if (e is null) usage.Entries.Add(e = new UsageEntry { Step = step, Provider = provider, Model = model });
        return e;
    }

    /// One chat completion answered: its time, the reply's `usage`, and the seconds of speech it was sent.
    public void Text(string step, string provider, string model, double seconds, JsonNode? used, double audioSeconds = 0)
    {
        var t = UsageTokens.Read(used);
        lock (gate)
        {
            if (Entry(step, provider, model) is not { } e) return;
            e.Calls++;
            e.Seconds += seconds; e.Slowest = Math.Max(e.Slowest, seconds);
            e.TextIn += t.TextIn; e.CachedIn += t.CachedIn; e.AudioIn += t.AudioIn;
            e.TextOut += t.TextOut; e.AudioOut += t.AudioOut;
            e.AudioSeconds += audioSeconds;
        }
    }

    /// A call that got no answer (it may still have cost: a timeout after the service started).
    public void Failed(string step, string provider, string model)
    {
        lock (gate) { if (Entry(step, provider, model) is { } e) e.Failed++; }
    }

    /// One sentence spoken in a voice: its text's length, the voice made, and when its first audio came.
    public void Voice(string provider, string model, int chars, double voiceSeconds, double firstSeconds)
    {
        lock (gate)
        {
            if (Entry("voz", provider, model) is not { } e) return;
            e.Calls++;
            e.Seconds += firstSeconds; e.Slowest = Math.Max(e.Slowest, firstSeconds);
            e.Chars += chars; e.VoiceSeconds += voiceSeconds;
            // OpenAI's voice bills the text read in and the audio made, about 20 tokens a second
            // (its Realtime docs: one token per 50 ms of the assistant's audio).
            e.TextIn += (chars + 3) / 4; e.AudioOut += (long)Math.Round(voiceSeconds * 20);
            e.Estimated = true;
        }
    }

    /// The step a call without one belongs to: what the user says, the heard speech, the notes
    /// (and the corrections asked at their priority), or a line's translation.
    public static string StepOf(Priority priority, bool audio) =>
        priority == Priority.Speak ? "sua fala" : audio ? "ouvir" : priority == Priority.Notes ? "notas" : "tradução";

    /// The function a step's service was chosen for (the routes of spec 006).
    public static string FunctionOf(string step) => step is "sugestões" or "nomes" ? "sugestões" : step == "voz" ? "voz" : "ouvir";
}

/// The token counts of a chat completion's `usage`: text and audio, in and out, and the cached part.
public readonly record struct UsageTokens(long TextIn, long CachedIn, long AudioIn, long TextOut, long AudioOut)
{
    public static UsageTokens Read(JsonNode? usage)
    {
        static long N(JsonNode? n) =>
            n is not JsonValue v ? 0 : v.TryGetValue<long>(out var l) ? Math.Max(0, l) : v.TryGetValue<double>(out var d) ? Math.Max(0, (long)d) : 0;
        if (usage is null) return default;
        var prompt = N(usage["prompt_tokens"]);
        var completion = N(usage["completion_tokens"]);
        var audioIn = Math.Min(prompt, N(usage["prompt_tokens_details"]?["audio_tokens"]));
        var cached = Math.Min(prompt - audioIn, N(usage["prompt_tokens_details"]?["cached_tokens"]));
        var audioOut = Math.Min(completion, N(usage["completion_tokens_details"]?["audio_tokens"]));
        return new(prompt - audioIn - cached, cached, audioIn, completion - audioOut, audioOut);
    }
}

/// Spec 024: OpenAI's prices for the models the app uses, in US$ per million tokens, from
/// developers.openai.com/api/docs/pricing and the models' pages, seen 2026-12-02. A cost from them
/// is an estimate: what the account is billed is on OpenAI's own usage page. Other services (Ling,
/// ElevenLabs, Gemini…) have prices by plan or none published here: their cost is left out.
public static class UsagePrices
{
    public const string Seen = "02/12/2026";
    public const string Source = "developers.openai.com/api/docs/pricing";

    public readonly record struct Price(double TextIn, double? CachedIn, double TextOut, double AudioIn, double AudioOut);

    // Longest name first: "gpt-4o-mini-tts" before a shorter one it starts with.
    static readonly (string Model, Price Price)[] Table =
    [
        ("gpt-4o-mini-tts", new(0.60, null, 0, 0, 12.00)),
        ("gpt-audio-1.5", new(2.50, null, 10.00, 32.00, 64.00)),
        ("gpt-5.4-mini", new(0.75, 0.075, 4.50, 0, 0)),
    ];

    /// The price of an OpenAI model (a dated snapshot takes its family's), or null.
    public static Price? For(string provider, string model) =>
        provider != "openai" ? null : Table.Where(p => model.StartsWith(p.Model, StringComparison.OrdinalIgnoreCase)).Select(p => (Price?)p.Price).FirstOrDefault();

    /// US$ for one entry, or null when the model has no price here. A cached input without a price
    /// of its own counts at the full one.
    public static double? Cost(UsageEntry e)
    {
        if (For(e.Provider, e.Model) is not { } p) return null;
        return (e.TextIn * p.TextIn + e.CachedIn * (p.CachedIn ?? p.TextIn) + e.AudioIn * p.AudioIn + e.TextOut * p.TextOut + e.AudioOut * p.AudioOut) / 1_000_000;
    }
}

/// Spec 024: the meeting's panel, worked out from its usage (the window only lays it out).
public static class UsageReport
{
    public sealed record Step(string Name, int Calls, int Failed, double Average, double Slowest);
    public sealed record Reserve(string Function, string Principal, int ByPrincipal, int ByReserve, IReadOnlyList<string> Reserves);

    /// The steps in the order a meeting goes through them; one that never ran is left out.
    public static readonly string[] Order = ["ouvir", "tradução", "sugestões", "sua fala", "voz", "nomes", "notas"];

    public static string Label(string step) => step switch
    {
        "ouvir" => "Ouvir e traduzir",
        "tradução" => "Correções da tradução",
        "sugestões" => "Sugestões",
        "sua fala" => "Ouvir a sua fala",
        "voz" => "Voz (até o primeiro som)",
        "nomes" => "Nomes de quem fala",
        "notas" => "Notas da reunião",
        _ => step,
    };

    public static List<Step> Steps(MeetingUsage u) =>
        Order.Select(name =>
        {
            var es = u.Entries.Where(e => e.Step == name).ToList();
            var calls = es.Sum(e => e.Calls);
            return new Step(name, calls, es.Sum(e => e.Failed), calls > 0 ? es.Sum(e => e.Seconds) / calls : 0, es.Select(e => e.Slowest).DefaultIfEmpty(0).Max());
        }).Where(s => s.Calls + s.Failed > 0).ToList();

    /// Who answered hearing and the suggestions: the principal, or how many times a reserve did.
    public static List<Reserve> Reserves(MeetingUsage u) =>
        new[] { "ouvir", "sugestões" }.Select(f =>
        {
            var es = u.Entries.Where(e => UsageMeter.FunctionOf(e.Step) == f && e.Calls > 0).ToList();
            var principal = u.Principal.GetValueOrDefault(f, "");
            var others = es.Where(e => e.Provider != principal).ToList();
            return new Reserve(f, principal, es.Where(e => e.Provider == principal).Sum(e => e.Calls), others.Sum(e => e.Calls), others.Select(e => e.Provider).Distinct().ToList());
        }).Where(r => r.ByPrincipal + r.ByReserve > 0).ToList();

    /// US$ of what has a price, and the services left out of it.
    public static (double Usd, IReadOnlyList<string> Unpriced) Cost(MeetingUsage u)
    {
        double usd = 0;
        var unpriced = new List<string>();
        foreach (var e in u.Entries)
        {
            if (UsagePrices.Cost(e) is { } c) usd += c;
            else if (e.Calls > 0 && !unpriced.Contains(e.Provider)) unpriced.Add(e.Provider);
        }
        return (usd, unpriced);
    }

    /// Minutes of the other side's speech, and of the user's, sent to be heard.
    public static (double Others, double Mine) Heard(MeetingUsage u) =>
        (u.Entries.Where(e => e.Step == "ouvir").Sum(e => e.AudioSeconds) / 60, u.Entries.Where(e => e.Step == "sua fala").Sum(e => e.AudioSeconds) / 60);

    /// Text tokens sent (with the cached part) and received.
    public static (long In, long Cached, long Out) Text(MeetingUsage u) =>
        (u.Entries.Where(e => e.Step != "voz").Sum(e => e.TextIn + e.CachedIn), u.Entries.Sum(e => e.CachedIn), u.Entries.Where(e => e.Step != "voz").Sum(e => e.TextOut));

    /// The voice: characters read out and minutes spoken.
    public static (long Chars, double Minutes) Voice(MeetingUsage u) =>
        (u.Entries.Where(e => e.Step == "voz").Sum(e => e.Chars), u.Entries.Where(e => e.Step == "voz").Sum(e => e.VoiceSeconds) / 60);

    /// Seconds of speech in a 16 kHz mono WAV (Wav.Bytes).
    public static double WavSeconds(byte[] wav) => Math.Max(0, wav.Length - 44) / 32000.0;

    /// The notes a suggestion was sent, as kept: at most `Kept` characters.
    public const int Kept = 6000;
    public static string? Sent(string? notes) =>
        notes is not { } n || n.Trim().Length == 0 ? null : n.Length <= Kept ? n : n[..Kept] + "…";
}
