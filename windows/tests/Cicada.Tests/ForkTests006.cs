// Tests for spec 006 of the Copiloto de Conversa fork: the services by function, each with a
// reserve that takes over when the principal is out, and the text-only services (Gemini, Claude,
// DeepSeek) the suggestions can use.
using System.Net;
using System.Text.Json.Nodes;
using Cicada;

static partial class Tests
{
    /// A client for any service a function can name (text-only ones too), its own key file.
    static LingClient Serving(Service fake, string id, string? key = "sk-test-0000000000", AppSettings? s = null)
    {
        s ??= new AppSettings();
        var k = new AIKey(new PlainProtector(), service: () => id);
        k.Remove();
        if (key is not null) k.Save(key);
        return new LingClient(k, fake, () => AIConfig.For(s, id));
    }

    sealed class Now { public DateTime At = new(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc); }

    // MARK: 006 · os serviços só de texto

    public static void TextOnlyServicesAreForFunctionsOnly()
    {
        foreach (var p in AIProvider.Thinkers)
        {
            Check(!AIProvider.All.Contains(p), p.Id + " is never the service that hears");
            Equal("ling", AIProvider.Named(p.Id).Id, p.Id + " saved as the service in use falls back to Ling");
            Equal(p, AIProvider.Find(p.Id), p.Id + " found for a function");
            var c = AIConfig.For(new AppSettings(), p.Id);
            Equal(p.TextModels[0].Id, c.TextModel, p.Id + ": the recommended model by default");
            Equal("", c.HearModel, p.Id + " hears nothing");
            Check(!c.HasVoices, p.Id + " speaks nothing");
        }
        Equal("gemini-3.5-flash-lite", AIConfig.For(new AppSettings(), "gemini").TextModel, "Gemini's fastest stable model");
        Equal("gemini-3.8-flash", AIConfig.For(new AppSettings { AiModels = { ["gemini"] = "gemini-3.8-flash" } }, "gemini").TextModel, "a chosen model");
        Equal<AIProvider?>(null, AIProvider.Find("nobody"), "an unknown id is no service");
        Equal("openai", AIConfig.For(new AppSettings(), "openai").Provider.Id, "the full services too");
    }

    public static void EachTextServiceGetsItsOwnShape()
    {
        JsonObject Shaped(string id, string model)
        {
            var body = new JsonObject { ["model"] = model };
            AIConfig.For(new AppSettings(), id).Shape(body, 500);
            return body;
        }
        var haiku = Shaped("claude", "claude-haiku-5-5");
        Equal(500, haiku["max_tokens"]!.GetValue<int>(), "Claude: max_tokens");
        Check(!haiku.ContainsKey("temperature"), "Claude: no temperature (400 below 1 on 5.x)");
        Equal("disabled", haiku["thinking"]?["type"]?.GetValue<string>(), "Haiku 5.5 answers without thinking");
        Equal("disabled", Shaped("claude", "claude-sonnet-5")["thinking"]?["type"]?.GetValue<string>(), "Sonnet 5 too");
        Check(!Shaped("claude", "claude-sonnet-5-5").ContainsKey("thinking"), "Sonnet 5.5 refuses disabled: not sent");
        Check(!Shaped("claude", "claude-opus-5-5").ContainsKey("thinking"), "Opus 5.5 can't stop thinking: not sent");
        Check(!haiku.ContainsKey("reasoning_effort") && !haiku.ContainsKey("store"), "nothing OpenAI's");

        var gemini = Shaped("gemini", "gemini-3.5-flash-lite");
        Equal("minimal", gemini["reasoning_effort"]?.GetValue<string>(), "Gemini 3.x: reasoning kept minimal");
        Equal(0.2, gemini["temperature"]!.GetValue<double>(), "Gemini: low temperature");
        Equal("none", Shaped("gemini", "gemini-2.5-flash")["reasoning_effort"]?.GetValue<string>(), "Gemini 2.5 Flash turns it off");
        Check(!gemini.ContainsKey("thinking"), "no thinking field on Gemini");

        var deepseek = Shaped("deepseek", "deepseek-flash");
        Equal("disabled", deepseek["thinking"]?["type"]?.GetValue<string>(), "DeepSeek: thinking off (on by default)");
        Equal(500, deepseek["max_tokens"]!.GetValue<int>(), "DeepSeek: max_tokens");
        Check(!deepseek.ContainsKey("reasoning_effort"), "the thinking field alone");
    }

    public static async Task TextServicesAreAskedAtTheirOwnAddresses()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            foreach (var (id, url, jsonMode) in new[]
            {
                ("claude", "https://api.anthropic.com/v1/chat/completions", false),
                ("gemini", "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", true),
                ("deepseek", "https://api.deepseek.com/chat/completions", true),
            })
            {
                var svc = new Service((_, _) => Reply("{\"resposta\":\"a\"}"));
                var c = Serving(svc, id);
                await c.Chat("Responda só com JSON.", "Conversa.", Priority.Translate, json: true, maxTokens: 500);
                Equal(url, svc.Sent[0].url, id + ": its address");
                Equal("Bearer sk-test-0000000000", svc.Auth[0], id + ": its own key, as a bearer");
                var body = JsonNode.Parse(svc.Sent[0].body)!.AsObject();
                Equal(jsonMode, body.ContainsKey("response_format"), id + (jsonMode ? ": JSON mode" : ": no JSON mode (Claude answers 400 to json_object), the prompt asks for it"));
            }
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task TheKeyCheckOfATextOnlyService()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var svc = new Service((url, _) => url.EndsWith("/models")
                ? Status(200, "{\"data\":[{\"id\":\"models/gemini-3.5-flash-lite\"},{\"id\":\"models/gemini-3.8-flash\"}]}")
                : Reply("OK"));
            var c = Serving(svc, "gemini", "AIza-test-0000000000");
            var (state, _) = await c.Check();
            Equal(KeyState.Ok, state, "a good key checks out: " + c.Health.Summary);
            Check(svc.Sent.All(x => !x.body.Contains("input_audio")), "no hearing asked of a text-only service");
            Equal(200, JsonNode.Parse(svc.Sent[0].body)!["max_tokens"]!.GetValue<int>(), "room for a little reasoning before OK");
            Check(c.TextCatalog.Contains("gemini-3.8-flash"), "models listed as \"models/…\" are named without it");

            var refused = Serving(new Service((_, _) => Status(401)), "claude");
            await refused.Check();
            Equal(KeyState.Invalid, refused.KeyState, "a refused key says so");
        }
        finally { LingClient.Spacing = old; }
    }

    public static void TheForkNeverAsksGoogle()
    {
        foreach (var id in new[] { "ling", "openai", "zenmux", "openrouter", "custom" })
            Check(new AppSettings { AiProvider = id }.GoogleOff, "Google off with " + id);
    }

    // MARK: 006 · principal e reserva

    public static async Task TheReserveAnswersWhenThePrincipalIsOut()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var down = new Service((_, _) => Status(503));
            var up = new Service((_, _) => Reply("da reserva"));
            var principal = Serving(down, "openai");
            var reserve = Serving(up, "ling");
            var now = new Now();
            var route = new AIRoute("sugestões", () => [principal, reserve], () => now.At);
            Equal("openai", route.InUse, "the principal first");
            Check(!route.OnReserve, "not on the reserve yet");

            Equal("da reserva", await route.Run(c => c.Chat("x", "y", Priority.Translate)), "the reserve answered the same call");
            Equal(1, down.Sent.Count, "the principal was asked once");
            Equal("ling", route.InUse, "the reserve goes first while the principal rests");
            Check(route.OnReserve, "on the reserve");
            Equal("openai", route.LastFailure?.Service, "who failed");

            await route.Run(c => c.Chat("x", "y", Priority.Translate));
            Equal(1, down.Sent.Count, "the next call doesn't wait for the principal to fail again");

            now.At = now.At.AddSeconds(AIRoute.Rest + 1);
            Equal("openai", route.InUse, "after a minute the principal is tried first again");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task EachKindOfOutageSwitches()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            foreach (var (why, response) in new (string, Func<HttpResponseMessage>)[]
            {
                ("a refused key", () => Status(401)),
                ("no credit", () => Status(429, "{\"error\":{\"code\":\"insufficient_quota\"}}")),
                ("a server error", () => Status(500)),
                ("a bad request (a parameter it refuses)", () => Status(400)),
            })
            {
                var reserve = new Service((_, _) => Reply("ok"));
                var route = new AIRoute("t", () => [Serving(new Service((_, _) => response()), "openai"), Serving(reserve, "ling")]);
                Equal("ok", await route.Run(c => c.Chat("x", "y", Priority.Translate)), why + " switches");
                Equal(1, reserve.Sent.Count, why + ": the reserve was asked");
            }
            var unreachable = Serving(new Service((_, _) => Status(200)), "openai");
            unreachable.SimulateFailure = LingException.Kind.Network;
            var r2 = new Service((_, _) => Reply("ok"));
            Equal("ok", await new AIRoute("t", () => [unreachable, Serving(r2, "ling")]).Run(c => c.Chat("x", "y", Priority.Translate)), "no connection switches");
            unreachable.SimulateFailure = LingException.Kind.Timeout;
            Equal("ok", await new AIRoute("t", () => [unreachable, Serving(r2, "ling")]).Run(c => c.Chat("x", "y", Priority.Translate)), "a time out switches");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task AnAnswerInTheWrongShapeDoesNotSwitch()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var odd = new Service((_, _) => Status(200, "{\"choices\":[{\"message\":{}}]}"));
            var reserve = new Service((_, _) => Reply("ok"));
            var route = new AIRoute("t", () => [Serving(odd, "openai"), Serving(reserve, "ling")]);
            var threw = false;
            try { await route.Run(c => c.Chat("x", "y", Priority.Translate)); }
            catch (LingException e) when (e.Failure == LingException.Kind.Parse) { threw = true; }
            Check(threw, "the answer's own fault comes back");
            Equal(0, reserve.Sent.Count, "the reserve isn't asked");
            Equal("openai", route.InUse, "and the principal isn't put to rest");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task AServiceWithoutAKeyIsSkipped()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var nokey = new Service((_, _) => Reply("never"));
            var reserve = new Service((_, _) => Reply("ok"));
            var route = new AIRoute("t", () => [Serving(nokey, "claude", key: null), Serving(reserve, "ling")]);
            Equal("ling", route.InUse, "the one with a key is in use");
            Equal("ok", await route.Run(c => c.Chat("x", "y", Priority.Translate)), "answered");
            Equal(0, nokey.Sent.Count, "nothing sent without a key");

            var alone = new AIRoute("t", () => [Serving(new Service((_, _) => Status(503)), "openai")]);
            var failed = false;
            try { await alone.Run(c => c.Chat("x", "y", Priority.Translate)); }
            catch (LingException e) when (e.Failure == LingException.Kind.Http && e.Status == 503) { failed = true; }
            Check(failed, "without a reserve the failure comes back as before");

            var none = new AIRoute("t", () => [Serving(new Service((_, _) => Reply("x")), "openai", key: null)]);
            var noKey = false;
            try { await none.Run(c => c.Chat("x", "y", Priority.Translate)); }
            catch (LingException e) when (e.Failure == LingException.Kind.NoKey) { noKey = true; }
            Check(noKey, "no key anywhere says so");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task TheSuggestionComesFromTheReserve()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var route = new AIRoute("sugestões", () =>
            [
                Serving(new Service((_, _) => Status(500)), "openai"),
                Serving(new Service((_, _) => Reply("{\"pergunta\":\"Por que esta vaga?\",\"resposta\":\"Porque quero levar o que fiz para um time maior.\",\"foraDoPerfil\":false}")), "claude"),
            ]);
            var engine = new SuggestEngine((prefix, conversation, cancel) => route.Run(c => c.Chat(prefix, conversation, Priority.Translate, json: true, maxTokens: 500, cancel: cancel), cancel), () => "perfil");
            engine.Heard(new TranscriptLine { Id = "1", Speaker = "1", Src = "Why do you want this job?", SrcLang = "en" });
            engine.SuggestNow();
            for (int i = 0; i < 100 && engine.Status != SuggestEngine.State.Ready && engine.Status != SuggestEngine.State.Failed; i++) await Task.Delay(20);
            Equal(SuggestEngine.State.Ready, engine.Status, "a suggestion, though the principal failed: " + engine.Problem);
            Equal("Porque quero levar o que fiz para um time maior.", engine.Current?.Answer, "the reserve's answer");
            Equal("claude", route.InUse, "the window says who wrote it");
        }
        finally { LingClient.Spacing = old; }
    }

    // MARK: 006 · a voz

    public static async Task TheVoiceFallsToTheReserveBeforeWindows()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var ling = Client(new Fake(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)));
            var openai = new Service((_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 0, 2, 0]) });
            var reserve = Serving(openai, "openai");
            var windows = new NoVoice();
            var engine = Speaker(ling, windows, new AppSettings { VoiceBackup = "openai:cedar" });
            engine.VoiceReserve = () => (reserve, "cedar");
            var sink = new Sink();
            Check(await engine.Voice("Hello there.", "en", sink), "something was said");
            Equal("reserve", engine.LastVoice, "Ming failed, the reserve voice spoke");
            Equal(0, windows.Calls, "Windows' voice wasn't needed");
            Equal(24000, sink.Rate, "the reserve's 24 kHz PCM");
            Equal("cedar", JsonNode.Parse(openai.Sent[0].body)!["voice"]!.GetValue<string>(), "the chosen reserve voice");

            reserve.SimulateFailure = LingException.Kind.Network;
            Check(await engine.Voice("Hello there.", "en", new Sink()), "still said");
            Equal("system", engine.LastVoice, "both out: Windows' voice, as before");

            var chosen = Speaker(ling, windows, new AppSettings { SpeakVoices = { ["en"] = VoiceCatalog.SystemId }, VoiceBackup = "openai:cedar" });
            chosen.VoiceReserve = () => (Serving(openai, "openai"), "cedar");
            var sent = openai.Sent.Count;
            await chosen.Voice("Hello.", "en", new Sink());
            Equal("system", chosen.LastVoice, "Windows' voice chosen by the user is never replaced");
            Equal(sent, openai.Sent.Count, "the reserve wasn't asked");
        }
        finally { LingClient.Spacing = old; }
    }

    // MARK: 006 · o registro

    public static void ServicesKeepOneClientEach()
    {
        var s = new AppSettings { AiProvider = "ling", HearBackup = "openai", SuggestMain = "claude", SuggestBackup = "ling", VoiceBackup = "openai:cedar" };
        var main = Serving(new Service((_, _) => Reply("x")), "ling", s: s);
        var made = new List<string>();
        var services = new AIServices(main, s, id => { made.Add(id); return Serving(new Service((_, _) => Reply("x")), id, s: s); });
        Check(services.For("ling") == main, "the service in use is the main client");
        Check(services.For("claude") == services.For("claude"), "one client per service");
        Equal("claude", string.Join(",", made), "made once, when first asked");
        Equal("ling,openai", string.Join(",", services.Hear.Chain().Select(c => c.Provider.Id)), "hearing: the service in use, then its reserve");
        Equal("claude,ling", string.Join(",", services.Suggest.Chain().Select(c => c.Provider.Id)), "suggestions");
        Check(services.Cloner == main, "the own voice through Ling's client");
        Equal("openai:cedar", services.VoiceReserve is { } v ? $"{v.Client.Provider.Id}:{v.Voice}" : null, "the reserve voice");

        s.HearBackup = "ling";
        Equal(1, services.Hear.Chain().Count, "a principal is never its own reserve");
        s.HearBackup = "";
        Equal(1, services.Hear.Chain().Count, "no reserve");
        s.VoiceBackup = "";
        Equal<(LingClient, string)?>(null, services.VoiceReserve, "no reserve voice: Windows'");
        s.VoiceBackup = "claude:x";
        Equal<(LingClient, string)?>(null, services.VoiceReserve, "a service without voices can't be one");
    }

    public static void OldSettingsGetTheFunctionsDefaults()
    {
        var s = Json.Read<AppSettings>("{\"aiProvider\":\"ling\"}")!;
        Equal(("openai", "openai", "ling"), (s.HearBackup, s.SuggestMain, s.SuggestBackup), "OpenAI behind Ling for hearing, first for suggestions");
        Equal(("", "clone"), (s.VoiceMain, s.VoiceBackup), "the service's voice first, the user's own behind it");
        var back = Json.Read<AppSettings>(Json.Write(new AppSettings { SuggestMain = "deepseek", SuggestBackup = "" }))!;
        Equal(("deepseek", ""), (back.SuggestMain, back.SuggestBackup), "saved and read back");
    }
}
