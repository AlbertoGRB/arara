// Tests for the Arara fork's meeting panel (024): what a meeting spent with the AI services, how
// long each step took, whether the reserve answered, and the notes each suggestion was sent.
using System.Text.Json.Nodes;
using Arara;

static partial class Tests
{
    const string Answer024 = "{\"pergunta\": \"Você já usou Kubernetes?\", \"resposta\": \"Usei Docker no Railway.\", \"foraDoPerfil\": true}";

    public static void ARepliesUsageIsReadAsTextAudioAndCache()
    {
        var t = UsageTokens.Read(JsonNode.Parse("""
            {"prompt_tokens": 1200, "completion_tokens": 90,
             "prompt_tokens_details": {"cached_tokens": 700, "audio_tokens": 300},
             "completion_tokens_details": {"audio_tokens": 0, "reasoning_tokens": 10}}
            """));
        Equal(new UsageTokens(200, 700, 300, 90, 0), t, "text in is what is neither audio nor cached");
        Equal(default(UsageTokens), UsageTokens.Read(null), "no usage, nothing");
        Equal(new UsageTokens(5, 0, 0, 2, 0), UsageTokens.Read(JsonNode.Parse("{\"prompt_tokens\": 5, \"completion_tokens\": 2}")), "a service without details");
    }

    public static void TheMeterCountsOnlyTheMeetingOpen()
    {
        var m = new UsageMeter();
        m.Text("ouvir", "openai", "gpt-audio-1.5", 1.2, null);
        Equal<MeetingUsage?>(null, m.Snapshot("a"), "nothing open, nothing counted");

        Equal<(string, MeetingUsage)?>(null, m.Open("a", new Dictionary<string, string> { ["ouvir"] = "openai" }), "nothing before");
        var used = JsonNode.Parse("{\"prompt_tokens\": 400, \"completion_tokens\": 30, \"prompt_tokens_details\": {\"audio_tokens\": 350}}");
        m.Text("ouvir", "openai", "gpt-audio-1.5", 1.0, used, audioSeconds: 3.5);
        m.Text("ouvir", "openai", "gpt-audio-1.5", 3.0, used, audioSeconds: 2.5);
        m.Failed("ouvir", "openai", "gpt-audio-1.5");
        m.Voice("openai", "gpt-4o-mini-tts", 40, 3, 0.6);
        var u = m.Snapshot("a")!;
        var hear = u.Entries.Single(e => e.Step == "ouvir");
        Equal("2|1|4|3|100|700|60|6", $"{hear.Calls}|{hear.Failed}|{hear.Seconds}|{hear.Slowest}|{hear.TextIn}|{hear.AudioIn}|{hear.TextOut}|{hear.AudioSeconds}", "two answers, one failure, summed");
        var voice = u.Entries.Single(e => e.Step == "voz");
        Equal("40|3|10|60|True", $"{voice.Chars}|{voice.VoiceSeconds}|{voice.TextIn}|{voice.AudioOut}|{voice.Estimated}", "the voice counted from its text and audio");
        Equal<MeetingUsage?>(null, m.Close("b"), "another meeting's close takes nothing");

        var before = m.Open("b", new Dictionary<string, string>());
        Equal("a", before?.Id, "a meeting still open is handed back when the next begins");
        Equal(2, before?.Usage.Entries.Count, "with what it spent");
        Check(m.Close("b") is not null && m.Snapshot("b") is null, "closed: nothing more");
    }

    public static void EachCallGoesUnderItsStep()
    {
        Equal("sua fala|ouvir|notas|tradução", string.Join("|",
            UsageMeter.StepOf(Priority.Speak, true), UsageMeter.StepOf(Priority.Translate, true),
            UsageMeter.StepOf(Priority.Notes, false), UsageMeter.StepOf(Priority.Translate, false)), "what the user says, the heard speech, the notes, a line's translation");
        Equal("sugestões|sugestões|ouvir|ouvir|voz", string.Join("|",
            UsageMeter.FunctionOf("sugestões"), UsageMeter.FunctionOf("nomes"), UsageMeter.FunctionOf("notas"), UsageMeter.FunctionOf("sua fala"), UsageMeter.FunctionOf("voz")), "the route each step's service came from");
    }

    public static void OpenAIsPricesGiveTheCost()
    {
        Check(UsagePrices.For("openai", "gpt-4o-mini-tts-2025-12-15") is { AudioOut: 12.00 }, "a dated snapshot takes its family's price");
        Equal<UsagePrices.Price?>(null, UsagePrices.For("ling", "gpt-5.4-mini"), "another service's price isn't OpenAI's");
        var text = new UsageEntry { Provider = "openai", Model = "gpt-5.4-mini", TextIn = 1_000_000, CachedIn = 1_000_000, TextOut = 100_000 };
        Equal(0.75 + 0.075 + 0.45, UsagePrices.Cost(text)!.Value, 1e-9, "text, cache and output");
        var hear = new UsageEntry { Provider = "openai", Model = "gpt-audio-1.5", AudioIn = 1_000_000, TextOut = 100_000, CachedIn = 1_000_000 };
        Equal(32.0 + 1.0 + 2.5, UsagePrices.Cost(hear)!.Value, 1e-9, "audio in, text out; a cache without a price counts at the full one");
        Equal<double?>(null, UsagePrices.Cost(new UsageEntry { Provider = "elevenlabs", Model = "eleven_flash_v2_5", Chars = 900 }), "by plan: no cost");
    }

    static void Equal(double expected, double actual, double within, string what) =>
        Check(Math.Abs(expected - actual) <= within, $"{what}: expected {expected}, got {actual}");

    public static void ThePanelSaysTimeReserveAndCost()
    {
        var u = new MeetingUsage
        {
            Principal = new() { ["ouvir"] = "openai", ["sugestões"] = "openai" },
            Entries =
            [
                new() { Step = "sugestões", Provider = "openai", Model = "gpt-5.4-mini", Calls = 3, Seconds = 6, Slowest = 3, TextIn = 3000, TextOut = 300 },
                new() { Step = "ouvir", Provider = "openai", Model = "gpt-audio-1.5", Calls = 10, Failed = 1, Seconds = 15, Slowest = 4, AudioSeconds = 90 },
                new() { Step = "ouvir", Provider = "ling", Model = "ling-audio", Calls = 2, Seconds = 6, Slowest = 3.5, AudioSeconds = 30 },
                new() { Step = "voz", Provider = "elevenlabs", Model = "eleven_flash_v2_5", Calls = 4, Seconds = 2, Slowest = 0.7, Chars = 400, VoiceSeconds = 30 },
                new() { Step = "sua fala", Provider = "openai", Model = "gpt-audio-1.5", Calls = 1, Seconds = 1, Slowest = 1, AudioSeconds = 12 },
            ],
        };
        var steps = UsageReport.Steps(u);
        Equal("ouvir,sugestões,sua fala,voz", string.Join(",", steps.Select(s => s.Name)), "in the order a meeting goes, the ones that ran");
        Equal("12|1|1.75|4", FormattableString.Invariant($"{steps[0].Calls}|{steps[0].Failed}|{steps[0].Average}|{steps[0].Slowest}"), "both services' calls, averaged");
        var reserves = UsageReport.Reserves(u);
        Equal("ouvir:openai 11/2 ling|sugestões:openai 3/0 ", string.Join("|", reserves.Select(r => $"{r.Function}:{r.Principal} {r.ByPrincipal}/{r.ByReserve} {string.Join(",", r.Reserves)}")), "who answered: the principal, and the reserve how many times");
        var (usd, unpriced) = UsageReport.Cost(u);
        Check(usd > 0, "OpenAI's part has a price");
        Equal("ling,elevenlabs", string.Join(",", unpriced), "the services left out of it");
        Equal((1.5 + 0.5, 0.2), UsageReport.Heard(u), "minutes of the other side and of the user");
        Equal((400L, 0.5), UsageReport.Voice(u), "characters read out and minutes spoken");
        Equal(1.0, UsageReport.WavSeconds(Wav.Bytes(new short[16000])), 1e-9, "a WAV's seconds");
    }

    public static void WhatASuggestionWasSentIsKept()
    {
        Equal<string?>(null, UsageReport.Sent("  "), "no notes, nothing kept");
        var many = new string('a', UsageReport.Kept + 50);
        Equal(UsageReport.Kept + 1, UsageReport.Sent(many)!.Length, "at most Kept characters, and a mark that it was cut");

        var r = new SuggestionRecord { Question = "Você já usou Kubernetes?", By = "ling", Sent = "### agenda › Deploy\nRailway." };
        var s = new Session { Id = "x", Suggestions = [r], Usage = new MeetingUsage { Principal = new() { ["ouvir"] = "openai" } } };
        var json = Json.Write(s);
        Check(json.Contains("\"usage\"") && json.Contains("\"by\": \"ling\"") && json.Contains("\"sent\""), "kept in the record");
        var back = Json.Read<Session>(json)!;
        Equal("ling|Railway.|openai", $"{back.Suggestions![0].By}|{back.Suggestions[0].Sent!.Split('\n')[1]}|{back.Usage!.Principal["ouvir"]}", "read back");
        Equal<MeetingUsage?>(null, Json.Read<Session>("{\"id\": \"old\"}")!.Usage, "a meeting from before has none");
    }

    public static async Task TheSuggestionKeepsItsNotesAndWhoWroteIt()
    {
        var e = new SuggestEngine((_, _, _) => Task.FromResult((Answer024, (string?)"ling")), () => "perfil",
            notes: _ => ("### agenda › Deploy\nRailway.", 1, ["agenda"])) { CallId = () => "20261202-100000" };
        var (_, r) = await Kept009(e, () => e.Heard(Kubernetes009()));
        Equal("ling", r.By, "the service that wrote it");
        Equal("### agenda › Deploy\nRailway.", r.Sent, "the notes' pieces, as sent");

        var failing = new SuggestEngine((_, _, _) => Task.FromResult(("not json", (string?)"openai")), () => "perfil",
            notes: _ => ("### agenda › Deploy\nRailway.", 1, ["agenda"])) { CallId = () => "20261202-100000" };
        var (_, f) = await Kept009(failing, () => failing.Heard(Kubernetes009()));
        Check(f.Problem is not null && f.Sent is not null, "sent even when no answer came");
    }
}
