// Tests for the Copiloto de Conversa fork (specs/001 and 002). The author's tests stay in
// Program.cs; the fork's live here so upstream updates merge cleanly.
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cicada;

static partial class Tests
{
    // MARK: 001 · OpenAI como serviço

    public static void OpenAIIsAService()
    {
        var p = AIProvider.Named("openai");
        Equal("openai", p.Id, "named");
        Check(AIProvider.All.Contains(p), "offered in Settings › AI Service");
        Equal("https://api.openai.com/v1/", p.Base, "base");
        var c = new AppSettings { AiProvider = "openai" }.AIConfig();
        Equal("gpt-5.4-mini", c.TextModel, "a GPT-5.4 text model by default");
        Equal("gpt-audio-1.5", c.HearModel, "hears with gpt-audio");
        Equal("gpt-4o-mini-tts-2025-12-15", c.VoiceModel, "speaks with gpt-4o-mini-tts");
        Check(c.Voices.Any(v => v.Id == "marin"), "OpenAI's own voices");
        Check(!c.Voices.Any(v => v.Id == "Kore"), "no Gemini voices");
    }

    public static async Task OpenAIRequestShape()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var svc = new Service((_, _) => Reply("ok"));
            var (ling, _) = Using(svc, "openai", "sk-proj-test0000000000");
            await ling.Chat("the content", "Translate.", Priority.Translate, maxTokens: 64);
            await ling.Chat("the content", "Hear.", Priority.Translate, maxTokens: 64, model: "gpt-audio-1.5", audio: [1, 2, 3]);

            var (url, body) = svc.Sent[0];
            Equal("https://api.openai.com/v1/chat/completions", url, "chat completions");
            var text = JsonNode.Parse(body)!.AsObject();
            Equal(64, text["max_completion_tokens"]!.GetValue<int>(), "max_completion_tokens");
            Check(!text.ContainsKey("max_tokens"), "no max_tokens (GPT-5.x refuses it)");
            Check(!text.ContainsKey("temperature"), "no temperature (GPT-5.x takes only 1)");
            Equal(false, text["store"]!.GetValue<bool>(), "nothing stored on OpenAI's side");
            Equal("none", text["reasoning_effort"]!.GetValue<string>(), "GPT-5.x answers without thinking first");
            Check(!text.ContainsKey("thinking") && !text.ContainsKey("reasoning") && !text.ContainsKey("chat_template_kwargs"), "no other service's switches");

            var hear = JsonNode.Parse(svc.Sent[1].body)!.AsObject();
            Equal("gpt-audio-1.5", hear["model"]!.GetValue<string>(), "the hear model");
            Check(!hear.ContainsKey("reasoning_effort"), "gpt-audio isn't a reasoning model");
            Equal(false, hear["store"]!.GetValue<bool>(), "nothing stored, audio too");
            var part = hear["messages"]![1]!["content"]![0]!;
            Equal("input_audio", part["type"]!.GetValue<string>(), "audio as input_audio");
            Equal("AQID", part["input_audio"]!["data"]!.GetValue<string>(), "plain base64, no data URL");
            Equal("wav", part["input_audio"]!["format"]!.GetValue<string>(), "wav");
        }
        finally { LingClient.Spacing = old; }
    }

    public static void OpenAISpeechBody()
    {
        var c = new AppSettings { AiProvider = "openai" }.AIConfig();
        var body = LingClient.SpeechBody(c, "Hello", "cedar", null);
        Equal("gpt-4o-mini-tts-2025-12-15", body["model"]!.GetValue<string>(), "model");
        Equal("pcm", body["response_format"]!.GetValue<string>(), "pcm, 24 kHz");
        Equal("cedar", body["voice"]!.GetValue<string>(), "the chosen voice");
        Check(!body.ContainsKey("stream"), "no stream field (OpenAI doesn't document it)");
        Equal("marin", LingClient.SpeechBody(c, "Hi", "Kore", null)["voice"]!.GetValue<string>(), "a voice OpenAI lacks falls back to the first");
    }

    public static async Task GoogleIsNeverAskedWithOpenAI()
    {
        Check(new AppSettings { AiProvider = "openai" }.GoogleOff, "GoogleOff with OpenAI");
        Check(new AppSettings { AiProvider = "zenmux" }.GoogleOff, "nor with the author's services");
        Check(new AppSettings { AiProvider = "ling" }.GoogleOff, "nor with Ling, in use for the user's own voice");
        var google = new Service((_, _) => Status(200, "[[[\"oi\",\"hi\"]]]"));
        var (ling, s) = Using(new Service((_, _) => Status(500)), "openai");
        var t = new Translator(ling, google) { GoogleOff = s.GoogleOff };
        Equal(null, await t.Translate("hi there", "en", "pt", Translator.Kind.Draft), "a draft isn't sent anywhere");
        Equal(0, google.Sent.Count, "nothing to translate.googleapis.com");
    }

    public static void RecordingIsOffUntilAsked()
    {
        Check(!new AppSettings().RecordAudio, "a new install doesn't keep meeting audio");
        Check(Json.Read<AppSettings>("{\"recordAudio\":true}")!.RecordAudio, "an old choice to record is kept");
        Check(!Json.Read<AppSettings>("{}")!.RecordAudio, "settings without the field: off");
    }

    // MARK: 001 · nada para o autor

    public static async Task UpdatesAskNobodyWithoutAFeed()
    {
        var old = Environment.GetEnvironmentVariable("CICADA_UPDATE_FEED");
        Environment.SetEnvironmentVariable("CICADA_UPDATE_FEED", null);
        try
        {
            var fake = new Service((_, _) => Status(200, "[]"));
            var u = new UpdateChecker(null, _ => { }, fake);
            Equal<string?>(null, u.Feed, "no default feed (never api.github.com/repos/wquguru)");
            Check(!await u.Check(), "nothing checked");
            await u.CheckIfDue(TimeSpan.Zero);
            Equal(0, fake.Sent.Count, "no request at all, not even when due");
        }
        finally { Environment.SetEnvironmentVariable("CICADA_UPDATE_FEED", old); }
    }

    public static async Task ShareHasNoServerOfItsOwn()
    {
        var old = Environment.GetEnvironmentVariable("CICADA_SHARE_SERVER");
        Environment.SetEnvironmentVariable("CICADA_SHARE_SERVER", null);
        try
        {
            var fake = new Service((_, _) => Status(500));
            var client = new ShareClient(new PlainProtector(), "windows", "9.9.9", fake, Path.Combine(Paths.Root, "share-none"));
            Equal<Uri?>(null, client.Base, "no default server (never cicada.indaloop.app)");
            Check(await client.Share(ShareSession(), new ShareOptions()) is ShareOutcome.Failed, "refused");
            Equal(0, fake.Sent.Count, "no request at all");
        }
        finally { Environment.SetEnvironmentVariable("CICADA_SHARE_SERVER", old); }
    }

    // MARK: 001 · nome

    public static void TheForkHasItsOwnName()
    {
        try
        {
            Strings.Load(Path.Combine(AppContext.BaseDirectory, "Resources"), "en");
            Equal("Copiloto de Conversa", Strings.L("知了"), "tray, window titles (English UI)");
        }
        finally { Strings.Load(Path.Combine(AppContext.BaseDirectory, "Resources"), "zh-Hans"); }
        Equal("Copiloto de Conversa", SetupPlan.DisplayName, "Settings › Apps");
        Equal("Copiloto de Conversa", SetupPlan.ShortcutName("en"), "Start menu");
        Check(SetupPlan.ShortcutNames.Contains("Cicada") && SetupPlan.ShortcutNames.Contains("知了"), "a reinstall still removes the old shortcuts");
        foreach (var lang in new[] { "en", "zh-Hans", "ja", "ko", "pt" })
            Check(SetupPlan.ShortcutNames.Contains(SetupPlan.ShortcutName(lang)), $"the new name is in ShortcutNames ({lang}), or a reinstall leaves two shortcuts");
    }

    // MARK: 001 · latency.log

    public static void LatencyLineCarriesNoText()
    {
        Equal("latency stage=hear ms=812 lang=en", LatencyLog.Line("hear", 812.4, "en"), "the frozen format");
        Equal("latency stage=speak ms=1500 lang=es-419", LatencyLog.Line("speak", 1499.6, "es-419"), "rounded, region kept");
        Equal("latency stage=suggest ms=0 lang=und", LatencyLog.Line("suggest", -3, "my salary is 10k"), "never text, even in the language field");
        Equal("latency stage=hear ms=5 lang=und", LatencyLog.Line("hear", 5, null), "unknown language");
        var threw = false;
        try { LatencyLog.Line("Hello, how are you?", 1, "en"); } catch (ArgumentException) { threw = true; }
        Check(threw, "only the three stages");
    }

    public static void LatencyLogAppendsLines()
    {
        var file = Path.Combine(Paths.Root, "latency.log");
        File.Delete(file);
        LatencyLog.Write("hear", 900, "fr");
        LatencyLog.Write("suggest", 1800, "fr");
        var lines = File.ReadAllLines(file);
        Equal(2, lines.Length, "one line per stage");
        Check(lines.All(l => Regex.IsMatch(l, "^latency stage=(hear|suggest|speak) ms=\\d+ lang=[a-z]{2,3}(-[A-Za-z0-9]+)?$|^latency stage=(hear|suggest|speak) ms=\\d+ lang=und$")), "every line in the format");
    }

    public static void PercentileIsNearestRank()
    {
        var ms = Enumerable.Range(1, 15).Select(i => (double)i * 100).ToList();
        Equal(800.0, LatencyLog.Percentile(ms, 50), "p50 of 15");
        Equal(1500.0, LatencyLog.Percentile(ms, 95), "p95 of 15 is the slowest");
        Equal(0.0, LatencyLog.Percentile([], 50), "nothing measured");
    }

    // MARK: 002 · gabarito
    public static void GroundTruthIsTimeAndEventOnly()
    {
        var line = GroundTruth.Line("sugestao", new DateTime(2026, 11, 26, 13, 5, 7, 123, DateTimeKind.Utc));
        Equal("gabarito t=2026-11-26T13:05:07.123Z evento=sugestao", line, "exact format, UTC with ms");
        var threw = false;
        try { GroundTruth.Line("Why do you want this job?", DateTime.UtcNow); } catch (ArgumentException) { threw = true; }
        Check(threw, "an unknown event is refused, so no conversation text can leak in");
        foreach (var e in new[] { "pergunta_fim", "sugestao", "f9", "fala_inicio", "voz" })
            Equal(true, GroundTruth.Line(e, DateTime.UtcNow).StartsWith("gabarito "), $"{e} is a known event");
    }

    // MARK: 001 · linha de comando

    public static void AKeyCanLiveOnlyInMemory()
    {
        var k = new AIKey(new PlainProtector(), Path.Combine(Paths.Root, "no-such-key"), value: "sk-proj-fromenv000000");
        Equal("sk-proj-fromenv000000", k.Read(), "the environment's key");
        Check(!File.Exists(Path.Combine(Paths.Root, "no-such-key")), "never written to disk");
        Equal(null, new AIKey(new PlainProtector(), Path.Combine(Paths.Root, "no-such-key")).Read(), "no value, no file: no key");
    }

    // MARK: 001 · achados da revisão

    public static void ReasoningEffortGoesOnlyToModelsThatTakeIt()
    {
        var c = new AppSettings { AiProvider = "openai" }.AIConfig();
        string? Effort(string model)
        {
            var body = new JsonObject { ["model"] = model };
            c.Shape(body, 10);
            return body["reasoning_effort"]?.GetValue<string>();
        }
        foreach (var m in new[] { "gpt-5.1", "gpt-5.4-mini", "gpt-5.12", "gpt-6", "gpt-6-mini" })
            Equal<string?>("none", Effort(m), m + " takes none");
        foreach (var m in new[] { "gpt-5", "gpt-5-mini", "gpt-5-nano", "gpt-5-chat-latest", "gpt-5.0", "gpt-5.0-mini", "gpt-4o-mini", "gpt-audio-1.5" })
            Equal<string?>(null, Effort(m), m + " refuses it");
    }

    public static async Task AReadySentenceIsNotAskedOfGoogleWhenItIsOff()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var google = new Service((_, _) => Status(200, "[[[\"oi\",\"hi\"]]]"));
            var (ling, s) = Using(new Service((_, _) => Status(500)), "openai");
            var t = new Translator(ling, google) { GoogleOff = s.GoogleOff };
            Equal(null, await t.Translate("Can we ship on Friday?", "en", "pt", Translator.Kind.Sentence), "OpenAI failed: no translation");
            Equal(0, google.Sent.Count, "nothing to translate.googleapis.com");
            Check(t.SentencesUntranslated, "the bar is told sentences go untranslated");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task TheKeyCheckSpeaksOpenAI()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var svc = new Service((url, body) =>
            {
                if (url.EndsWith("/models")) return Status(200, "{\"data\":[{\"id\":\"gpt-5.4-mini\"},{\"id\":\"gpt-audio-1.5\"}]}");
                var o = JsonNode.Parse(body)!.AsObject();
                if (o.ContainsKey("max_tokens") || o.ContainsKey("temperature") || o["store"]?.GetValue<bool>() != false) return Status(400, "{\"error\":{\"message\":\"Unsupported parameter\"}}");
                return Reply("ok");
            });
            var (ling, _) = Using(svc, "openai", "sk-proj-test0000000000");
            var (state, _) = await ling.Check();
            Equal(KeyState.Ok, state, "a good OpenAI key checks out: " + ling.Health.Summary);
            Check(svc.Sent.Count >= 2, "text and hearing were both asked");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task OpenAIWithoutCreditIsNotBusy()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var svc = new Service((_, _) => Status(429, "{\"error\":{\"message\":\"You exceeded your current quota\",\"type\":\"insufficient_quota\",\"code\":\"insufficient_quota\"}}"));
            var (ling, _) = Using(svc, "openai", "sk-proj-test0000000000");
            await ling.Check();
            Equal<AICheck.Reason?>(AICheck.Reason.NoCredit, ling.Health.Failure?.Why, "no credit says so: " + ling.Health.Summary);
            Check(!ling.Health.IsBusy, "not 'busy, retrying'");
            Equal(1, svc.Sent.Count, "and it isn't asked again");
        }
        finally { LingClient.Spacing = old; }
    }

    public static void NoStateOfTheCheckSendsAnyoneToTheAuthorsSite()
    {
        Equal<string?>(null, AICheck.HelpUrl, "no proxy help page of the author's");
        foreach (var why in Enum.GetValues<AICheck.Reason>())
        {
            var r = new AICheck();
            r.Fail(AICheck.StepId.Key, why, 400);
            Check(!r.Summary.Contains("indaloop"), "no state mentions the author's site: " + why);
        }
    }

    public static void ForeignLanguagesFallToEnglishNotChinese()
    {
        var res = Path.Combine(AppContext.BaseDirectory, "Resources");
        try
        {
            foreach (var ui in new[] { "es-ES", "fr", "de-DE" })
            {
                Strings.Load(res, ui);
                Equal("en", Strings.Language, ui + " reads English");
                Equal("Copiloto de Conversa", Strings.L("知了"), ui + ": the name");
                Equal("Live notes", Strings.L("实时纪要"), ui + ": English text, not Chinese");
            }
            Strings.Load(res, "pt-BR");
            Equal("pt", Strings.Language, "pt-BR reads Portuguese");
            Equal("Copiloto de Conversa", Strings.L("知了"), "pt-BR: the name");
            Strings.Load(res, "zh-Hans");
            Equal("zh-Hans", Strings.Language, "Chinese is still Chinese");
            Equal("Copiloto de Conversa", Strings.L("知了"), "the name in Chinese UI");
            Equal("实时纪要", Strings.L("实时纪要"), "the rest of the Chinese UI untouched");
            Strings.Load(res, "zh-CN");
            Equal("zh-Hans", Strings.Language, "zh-CN is Chinese too");
            Strings.Load(res, "ja");
            Equal("ja", Strings.Language, "Japanese stays");
        }
        finally { Strings.Load(res, "zh-Hans"); }
    }

    public static void ALanguageWithALineBreakIsUnknown()
    {
        var line = LatencyLog.Line("hear", 1, "en\n");
        Equal("latency stage=hear ms=1 lang=und", line, "a trailing newline is not a language");
        Check(!line.Contains('\n'), "one line, no break in it");
    }

    sealed class MuteVoice : ISystemVoice
    {
        public Task<(byte[] pcm, int rate)?> Speak(string text, string language) => Task.FromResult<(byte[], int)?>(null);
        public bool Has(string language) => false;
    }

    static string[] LatencyLines() => File.Exists(LatencyLog.File_) ? File.ReadAllLines(LatencyLog.File_) : [];

    public static async Task OnlyASpokenSentenceIsTimed()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0.01;
        File.Delete(LatencyLog.File_);
        try
        {
            const string said = "LANG: zh-CN\nORIGINAL: 我们周三能测完吗？\nTRANSLATION: Can we finish testing by Wednesday?";
            var voiced = new Fake(body => body.Contains(LingClient.AudioModel) ? Reply(said)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("data:{\"type\":\"speech.audio.delta\",\"audio\":\"AAABAA==\"}\n\ndata:{\"type\":\"speech.audio.done\"}\n\n") });
            var ok = Speaker(Client(voiced), new NoVoice(), new AppSettings { SpeakFrom = "zh-CN" });
            Check(await ok.Speak(Wav.Bytes(Tone(1)), new Sink()) is not null, "spoken");
            var after = LatencyLines();
            Equal(1, after.Length, "a spoken sentence is one line");
            Check(after[0].StartsWith("latency stage=speak ms="), "stage=speak: " + after[0]);

            // The translation came, but no voice could say it: nothing to time.
            var broken = new Fake(body => body.Contains(LingClient.AudioModel) ? Reply(said) : new HttpResponseMessage(HttpStatusCode.InternalServerError));
            var ling = Client(broken);
            var failed = new SpeakEngine(ling, new Translator(ling, new Fake(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))), new SessionStore(), new AppSettings { SpeakFrom = "zh-CN" }, () => "en", () => null, new MuteVoice());
            Check(await failed.Speak(Wav.Bytes(Tone(1)), new Sink()) is null, "not spoken");
            Equal(SpeakEngine.Phase.Failed, failed.State, "the bar says it failed");
            Equal(1, LatencyLines().Length, "a failed speech isn't logged");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task HearingWritesItsTimeToTheLog()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0.01;
        File.Delete(LatencyLog.File_);
        try
        {
            var fake = new Fake(_ => Reply("LANG: en\nORIGINAL: Can we ship on Friday?\nTRANSLATION: Podemos lançar na sexta?"));
            var ling = Client(fake);
            var store = new SessionStore();
            var engine = new ListenEngine(ling, new Translator(ling), store, new NotesEngine(ling, store), new AppSettings { Target = "pt", SpeakerVoices = false });
            var path = Path.Combine(Path.GetTempPath(), $"cicada-latency-{Environment.ProcessId}.wav");
            File.WriteAllBytes(path, Wav.Bytes([.. Tone(2), .. Silence(1)]));
            var source = new FileAudioSource(path, speed: 0);
            var ended = new TaskCompletionSource();
            source.Ended += _ => ended.TrySetResult();
            engine.Start(source);
            await ended.Task;
            await Task.Delay(1500);
            await engine.Stop();
            Check(LatencyLines().Any(l => l.StartsWith("latency stage=hear ms=")), "a heard line is timed: " + string.Join(" | ", LatencyLines()));
        }
        finally { LingClient.Spacing = old; }
    }
}
