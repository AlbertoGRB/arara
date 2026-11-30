// Tests for spec 017 of the Arara fork: ElevenLabs as the voice's principal, with OpenAI's marin as
// the reserve, then the user's own voice cloned through Ling, then Windows'.
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Arara;

static partial class Tests
{
    const string ElevenVoices = "{\"voices\":[{\"voice_id\":\"p1\",\"name\":\"Rachel\",\"category\":\"premade\"},{\"voice_id\":\"c1\",\"name\":\"Alberto\",\"category\":\"cloned\"}]}";

    /// Four bytes of raw 24 kHz PCM, the way ElevenLabs streams `pcm_24000`.
    static HttpResponseMessage Pcm()
    {
        var content = new ByteArrayContent([1, 0, 2, 0]);
        content.Headers.ContentType = new MediaTypeHeaderValue("audio/pcm");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    /// ElevenLabs: the account's voices at `voices`, and `tts()` for every sentence.
    static Service Eleven(Func<HttpResponseMessage> tts) => new((url, _) => url.EndsWith("/voices") ? Status(200, ElevenVoices) : tts());

    /// OpenAI is the service in use (its marin is the reserve) and ElevenLabs the voice's principal.
    static (LingClient Openai, LingClient Eleven, AppSettings Settings, SpeakEngine Engine, Service OpenaiService, NoVoice Windows) ElevenFirst(
        Service eleven, Func<HttpResponseMessage>? openaiSays = null)
    {
        var openaiService = new Service((_, _) => (openaiSays ?? Pcm)());
        var (openai, s) = Using(openaiService, "openai");
        s.VoiceMain = VoiceCatalog.ElevenPrefix + "c1";
        s.VoiceBackup = "openai:marin";
        var el = Serving(eleven, "elevenlabs", s: s);
        var windows = new NoVoice();
        var engine = new SpeakEngine(openai, new Translator(openai), new SessionStore(), s, () => "en", () => null, windows)
        {
            Eleven = () => el,
            VoiceReserve = () => (openai, "marin"),
        };
        return (openai, el, s, engine, openaiService, windows);
    }

    public static void ElevenLabsIsAVoiceOnlyService()
    {
        var p = AIProvider.Find("elevenlabs");
        Check(p is { VoiceOnly: true, HasVoices: true }, "ElevenLabs is found for a function, and only speaks");
        Check(!AIProvider.All.Contains(p!) && !AIProvider.Thinkers.Contains(p!), "never the service that hears, nor one that writes");
        Equal("ling", AIProvider.Named("elevenlabs").Id, "saved as the service in use, it falls back to Ling");
        Check(!AIServices.Hearers.Contains("elevenlabs") && !AIServices.Writers.Contains("elevenlabs"), "not offered in Ouvir nor in Sugestões");
        var s = new AppSettings();
        var c = AIConfig.For(s, "elevenlabs");
        Equal("eleven_flash_v2_5", c.VoiceModel, "Flash v2.5 by default, the fastest");
        Check(c.HasVoices && c.HearModel.Length == 0 && c.TextModel.Length == 0, "a voice and nothing else");
        s.AiVoiceModels["elevenlabs"] = "eleven_v4_turbo";
        Equal("eleven_v4_turbo", AIConfig.For(s, "elevenlabs").VoiceModel, "the model chosen is the one used");
    }

    public static async Task ElevenLabsSpeechGoesInItsShape()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var svc = Eleven(Pcm);
            var c = Serving(svc, "elevenlabs", key: "xi-test-0000000000");
            var got = new List<byte>();
            await foreach (var pcm in c.Speech("Good morning.", "c1", "en-US")) got.AddRange(pcm);
            Equal(4, got.Count, "the raw PCM arrives");
            Equal("https://api.elevenlabs.io/v1/text-to-speech/c1/stream?output_format=pcm_24000", svc.Sent[0].url, "the voice's streaming address, PCM at 24 kHz");
            Equal("xi-test-0000000000", svc.Xi[0], "the key goes in xi-api-key");
            Equal(null, svc.Auth[0], "and never as a Bearer");
            var body = JsonNode.Parse(svc.Sent[0].body)!.AsObject();
            Equal("Good morning.", body["text"]?.GetValue<string>(), "the text");
            Equal("eleven_flash_v2_5", body["model_id"]?.GetValue<string>(), "the model");
            Equal("en", body["language_code"]?.GetValue<string>(), "the room's language in two letters");
            Equal("language_code,model_id,text", string.Join(",", body.Select(kv => kv.Key).Order()), "nothing else: no voice_settings tuning the voice to pass as spontaneous");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task ElevenLabsOutOfCreditIsNotARefusedKey()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var c = Serving(Eleven(() => Status(401, "{\"detail\":{\"status\":\"quota_exceeded\",\"message\":\"This request exceeds your quota.\"}}")), "elevenlabs");
            var e = await SpeechFails(c);
            Check(e is { Failure: LingException.Kind.Http, Status: 402 }, "out of credit");
            Check(c.KeyState != KeyState.Invalid && c.Speaks, "the key isn't marked refused");
            Equal(AICheck.Reason.NoCredit, c.Health.Failure?.Why, "Conexões says why");
            var wrong = Serving(Eleven(() => Status(401, "{\"detail\":{\"status\":\"invalid_api_key\"}}")), "elevenlabs");
            Equal(LingException.Kind.InvalidKey, (await SpeechFails(wrong))?.Failure, "a wrong key is refused");
            Check(wrong.KeyState == KeyState.Invalid && !wrong.Speaks, "and stops speaking");
        }
        finally { LingClient.Spacing = old; }
    }

    static async Task<LingException?> SpeechFails(LingClient c)
    {
        try { await foreach (var _ in c.Speech("Hi.", "c1", "en")) { } return null; }
        catch (LingException e) { return e; }
    }

    public static async Task TheCheckReadsTheAccountsVoicesOwnFirst()
    {
        var svc = Eleven(Pcm);
        var c = Serving(svc, "elevenlabs");
        Equal(KeyState.Ok, (await c.Check()).state, "the voices list proves the key");
        Equal("c1 p1", string.Join(" ", c.AccountVoices.Select(v => v.Id)), "the cloned voice first, then ElevenLabs' ready ones");
        Check(c.AccountVoices[0] is { Name: "Alberto", Own: true } && !c.AccountVoices[1].Own, "with their names and whose they are");
        Equal("https://api.elevenlabs.io/v1/voices", svc.Sent.Single().url, "one GET, no chat request");
        Equal("sk-test-0000000000", svc.Xi[0], "with the key in xi-api-key");
        var refused = Serving(new Service((_, _) => Status(401, "{\"detail\":{\"status\":\"invalid_api_key\"}}")), "elevenlabs");
        Equal(KeyState.Invalid, (await refused.Check()).state, "a refused key shows in the check");
    }

    public static async Task TheVoiceGoesThroughElevenLabsThenTheReserve()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var down = false;
            var eleven = Eleven(() => down ? Status(500) : Pcm());
            var (_, _, _, engine, openaiService, _) = ElevenFirst(eleven);
            var at = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            engine.Now = () => at;
            Equal("elevenlabs:c1", engine.ChosenVoice("en"), "the principal is ElevenLabs' voice");
            Check(await engine.Voice("Good morning.", "en", new Sink()), "spoken");
            Equal("elevenlabs", engine.LastVoice, "by ElevenLabs");
            Check(eleven.Sent[^1].url.Contains("/text-to-speech/c1/"), "in the chosen voice");
            Equal(0, openaiService.Sent.Count, "the reserve isn't asked");
            down = true;
            Check(await engine.Voice("Next one.", "en", new Sink()), "spoken");
            Equal("reserve", engine.LastVoice, "by the reserve once ElevenLabs failed");
            Equal("marin", JsonNode.Parse(openaiService.Sent[^1].body)!["voice"]!.GetValue<string>(), "OpenAI's marin");
            var asked = eleven.Sent.Count;
            Check(await engine.Voice("And another.", "en", new Sink()), "spoken");
            Equal("reserve", engine.LastVoice, "the reserve first while ElevenLabs rests");
            Equal(asked, eleven.Sent.Count, "ElevenLabs isn't asked during its minute");
            at = at.AddSeconds(AIRoute.Rest + 1);
            down = false;
            Check(await engine.Voice("A minute later.", "en", new Sink()), "spoken");
            Equal("elevenlabs", engine.LastVoice, "ElevenLabs again after the minute");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task ElevenLabsWithoutAVoiceUsesTheAccountsClonedOne()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var eleven = Eleven(Pcm);
            var (_, _, s, engine, _, _) = ElevenFirst(eleven);
            s.VoiceMain = VoiceCatalog.ElevenPrefix;
            Check(await engine.Voice("Good morning.", "en", new Sink()), "spoken");
            Equal("elevenlabs", engine.LastVoice, "by ElevenLabs");
            Check(eleven.Sent[^1].url.Contains("/text-to-speech/c1/"), "in the account's cloned voice, listed after a ready one");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task MyOwnVoiceComesAfterTheReserveAndBeforeWindows()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        var folder = Path.Combine(Paths.Root, "voice-017-test");
        try
        {
            var (_, _, s, engine, _, windows) = ElevenFirst(Eleven(() => Status(500)), () => Status(500));
            var sse = new Service((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("data: {\"audio\":\"AQACAA==\"}\n\ndata: {\"type\":\"speech.audio.done\"}\n\n", System.Text.Encoding.UTF8, "text/event-stream"),
            });
            var ling = Serving(sse, "ling", s: s);
            var reference = new VoiceReference(new PlainProtector(), folder);
            reference.Save(Wav.Bytes(new short[16000 * 11]), "Bom dia a todos.");
            engine.Reference = reference;
            engine.Cloner = () => ling;
            Check(await engine.Voice("Good morning.", "en", new Sink()), "spoken");
            Equal("clone", engine.LastVoice, "by my own voice, once ElevenLabs and marin failed");
            Equal(0, windows.Calls, "Windows' voice wasn't needed");
            Equal(1, sse.Sent.Count, "Ling was asked once");
        }
        finally { LingClient.Spacing = old; try { Directory.Delete(folder, true); } catch { } }
    }

    public static async Task ARefusedElevenLabsKeyGivesTheServicesVoiceBack()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var eleven = Eleven(() => Status(401, "{\"detail\":{\"status\":\"invalid_api_key\"}}"));
            var (_, el, _, engine, _, _) = ElevenFirst(eleven);
            Check(await engine.Voice("Good morning.", "en", new Sink()), "spoken");
            Equal("reserve", engine.LastVoice, "marin, as the reserve, the first time");
            Check(!el.Speaks, "ElevenLabs' key is known to be refused now");
            Equal("cloud:marin", engine.ChosenVoice("en"), "the principal is the service's voice again");
            var asked = eleven.Sent.Count;
            Check(await engine.Voice("Next one.", "en", new Sink()), "spoken");
            Equal("cloud", engine.LastVoice, "by the service in use's voice, as before ElevenLabs");
            Equal(asked, eleven.Sent.Count, "ElevenLabs isn't asked with its key refused");
        }
        finally { LingClient.Spacing = old; }
    }
}
