// Tests for the Copiloto de Conversa fork's faster voice: the service's voice first (OpenAI's
// started in 0.5–0.65 s, the user's own cloned on Ling in 3.4–7.7 s), the user's own behind it
// (Alberto's choice: "OpenAI ouve e fala").
using System.Net;
using System.Text.Json.Nodes;
using Cicada;

static partial class Tests
{
    public static void TheFastVoiceComesFirst()
    {
        var openai = new AppSettings { AiProvider = "openai" }.AIConfig();
        Equal("cloud:marin", VoiceCatalog.Chosen(new AppSettings(), "en", openai, true, clone: true), "OpenAI's first voice, even with the user's own ready");
        Equal("cloud:cedar", VoiceCatalog.Chosen(new AppSettings { VoiceMain = "cloud:cedar" }, "es", openai, true, clone: true), "the principal picked, in every language");
        Equal("clone", VoiceCatalog.Chosen(new AppSettings { VoiceMain = "cloud:cedar", SpeakVoices = { ["es"] = "clone" } }, "es", openai, true, clone: true), "a language set on its own still wins");
        Equal("cloud:marin", VoiceCatalog.Chosen(new AppSettings { VoiceMain = "clone" }, "en", openai, true, clone: false), "the user's own as principal without its recording: the service's");
        Equal("cloud:marin", VoiceCatalog.Chosen(new AppSettings { VoiceMain = "ming:US_Emma" }, "en", openai, true), "another service's voice: the service's first");
    }

    /// A principal (openai) and a reserve (ling) whose answers the test writes, and what each was asked.
    static (AIRoute route, List<string> asked) Racing()
    {
        var ok = new Service((_, _) => Reply("x"));
        var principal = Serving(ok, "openai");
        var reserve = Serving(ok, "ling");
        return (new AIRoute("ouvir", () => [principal, reserve]), []);
    }

    public static async Task ASlowPrincipalRacesTheReserve()
    {
        var (route, asked) = Racing();
        async Task<string> Call(LingClient c)
        {
            lock (asked) asked.Add(c.Provider.Id);
            await Task.Delay(c.Provider.Id == "openai" ? 600 : 20);
            return c.Provider.Id;
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Equal("ling", await route.Race(Call, _ => 0.1, _ => true), "the reserve's answer, first back");
        Check(watch.ElapsedMilliseconds < 500, $"without waiting for the slow one ({watch.ElapsedMilliseconds} ms)");
        Equal("openai,ling", string.Join(",", asked), "both asked, the principal first");

        asked.Clear();
        Equal("openai", await route.Race(async c => { lock (asked) asked.Add(c.Provider.Id); await Task.Delay(10); return c.Provider.Id; }, _ => 2, _ => true), "a quick principal answers");
        Equal("openai", string.Join(",", asked), "and the reserve isn't asked");
    }

    public static async Task AnUnreadableAnswerAsksTheReserve()
    {
        var (route, asked) = Racing();
        Task<string> Call(LingClient c) { asked.Add(c.Provider.Id); return Task.FromResult(c.Provider.Id == "openai" ? "<|nospeech|>" : "LANG: es\nORIGINAL: Perfecto.\nTRANSLATION: Perfeito."); }
        var reply = await route.Race(Call, _ => 5, Translator.Readable);
        Equal("Perfecto.", Translator.ParseHeard(reply, "pt", "en", 0.9)?.Original, "the reserve heard the short line");
        Equal("openai,ling,openai", string.Join(",", asked), "at once, the reserve and the principal again");

        Equal("bad", await route.Race(c => Task.FromResult(c.Provider.Id == "openai" ? "bad" : "worse"), _ => 5, _ => false), "neither good: the principal's");

        // The principal asked again answers right, before the slower reserve.
        var tries = 0;
        async Task<string> Again(LingClient c)
        {
            if (c.Provider.Id == "ling") { await Task.Delay(300); return "ling"; }
            return Interlocked.Increment(ref tries) == 1 ? "<|nospeech|>" : "openai";
        }
        Equal("openai", await route.Race(Again, _ => 5, r => r != "<|nospeech|>"), "the second answer of the principal");
    }

    public static async Task AFailedPrincipalStillFallsToTheReserve()
    {
        var (route, _) = Racing();
        Equal("ling", await route.Race(c => c.Provider.Id == "openai" ? throw new LingException(LingException.Kind.Network) : Task.FromResult("ling"), _ => 5, _ => true), "the reserve answered");
        Equal("ling", route.InUse, "the principal rests");
        var both = new AIRoute("ouvir", () => route.Chain());
        try
        {
            await both.Race<string>(_ => throw new LingException(LingException.Kind.Timeout), _ => 5, _ => true);
            Check(false, "both out should throw");
        }
        catch (LingException e) { Equal(LingException.Kind.Timeout, e.Failure, "the failure is said"); }
    }

    public static void AHearingWithItsLabelsOnOneLineIsTaken()
    {
        var h = Translator.ParseHeard("{LANG: es, ORIGINAL: Perfecto. Ahora vamos., TRANSLATION: Perfeito. Agora vamos.}", "pt", "en", 3);
        Equal("es", h?.Lang, "the language");
        Equal("Perfecto. Ahora vamos.", h?.Original, "the original, its last full stop kept");
        Equal("Perfeito. Agora vamos.", h?.Translation, "the translation");
        Equal("Hola.", Translator.ParseHeard("LANG: es ORIGINAL: Hola. TRANSLATION: Olá.", "pt", null, 1)?.Original, "without braces");
        Equal("Hola.", Translator.ParseHeard("{\"ORIGINAL: Hola.\", \"TRANSLATION: Olá.\", \"LANG: es\"}", "pt", null, 1)?.Original, "in another order, quoted");
        Equal("es", Translator.ParseHeard("{\"ORIGINAL: Hola.\", \"TRANSLATION: Olá.\", \"LANG: es\"}", "pt", null, 1)?.Lang, "its language last");
        Check(!Translator.Readable("{\"query\": \"Perfecto.\"}"), "a search query instead of a hearing is unreadable");
        Check(!Translator.Readable("<|nospeech|>"), "a token alone is unreadable");
        Check(Translator.Readable("LANG: en\nORIGINAL: NONE\nTRANSLATION: NONE"), "nothing said is still readable");
    }

    public static async Task TheUsersOwnVoiceIsTheReserve()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        var folder = Path.Combine(Paths.Root, "voice-reserve-test");
        try
        {
            var (openai, s) = Using(new Service((_, _) => new HttpResponseMessage(HttpStatusCode.InternalServerError)), "openai");
            var sse = new Service((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("data: {\"audio\":\"AQACAA==\"}\n\ndata: {\"type\":\"speech.audio.done\"}\n\n", System.Text.Encoding.UTF8, "text/event-stream"),
            });
            var ling = Serving(sse, "ling", s: s);
            var reference = new VoiceReference(new PlainProtector(), folder);
            reference.Save(Wav.Bytes(new short[16000 * 11]), "Bom dia a todos.");
            var windows = new NoVoice();
            var engine = new SpeakEngine(openai, new Translator(openai), new SessionStore(), s, () => "en", () => null, windows) { Reference = reference, Cloner = () => ling };
            Check(engine.CloneReady, "the user's own voice is ready");
            Equal("cloud:marin", engine.ChosenVoice("en"), "OpenAI's voice first");
            Check(await engine.Voice("Good morning.", "en", new Sink()), "spoken");
            Equal("reserve", engine.LastVoice, "OpenAI's voice out: the user's own took over");
            Check(JsonNode.Parse(sse.Sent[^1].body)!["references"] is JsonArray { Count: 1 }, "with the recording");
            Equal(0, windows.Calls, "Windows' voice wasn't needed");

            // The user's own as principal, failing: it isn't asked again as the reserve.
            s.VoiceMain = VoiceCatalog.CloneId;
            ling.SimulateFailure = LingException.Kind.Network;
            Check(await engine.Voice("Good morning.", "en", new Sink()), "still spoken");
            Equal("system", engine.LastVoice, "Windows' voice");
        }
        finally { LingClient.Spacing = old; try { Directory.Delete(folder, true); } catch { } }
    }
}
