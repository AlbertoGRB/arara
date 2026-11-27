// Tests for the fixes of the review of specs 004–015 (Fase 6, 27/11/2026): each one shows a case the
// reviewers found, so the fix can't quietly come undone.
using System.Net;
using Cicada;

static partial class Tests
{
    // MARK: Serviços de IA e voz

    public static async Task AnAnswerInTheWrongShapeIsAskedAgainInTheRace()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var odd = new Service((_, _) => Status(200, "{\"choices\":[{\"message\":{}}]}"));
            var reserve = new Service((_, _) => Reply("ok"));
            var route = new AIRoute("t", () => [Serving(odd, "openai"), Serving(reserve, "ling")]);
            Equal("ok", await route.Race(c => c.Chat("x", "y", Priority.Translate), _ => 5, s => s.Length > 0), "the reserve's answer, though the principal's came back unreadable at once");
            Equal(1, reserve.Sent.Count, "the reserve was asked");
            Equal(2, odd.Sent.Count, "and the principal once more");
        }
        finally { LingClient.Spacing = old; }
    }

    public static async Task TheWindowNamesWhoWroteTheAnswer()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var route = new AIRoute("sugestões", () =>
            [
                Serving(new Service((_, _) => Status(500)), "openai"),
                Serving(new Service((_, _) => Reply("{\"pergunta\":\"Por que esta vaga?\",\"resposta\":\"Porque quero levar o que fiz para um time maior.\",\"foraDoPerfil\":false}")), "claude"),
            ]);
            var engine = new SuggestEngine((prefix, conversation, cancel) =>
                route.Run(async c => (Json: await c.Chat(prefix, conversation, Priority.Translate, json: true, maxTokens: 500, cancel: cancel), By: (string?)c.Provider.Id), cancel), () => "perfil");
            engine.Heard(new TranscriptLine { Id = "1", Speaker = "1", Src = "Why do you want this job?", SrcLang = "en" });
            engine.SuggestNow();
            for (int i = 0; i < 100 && engine.Status != SuggestEngine.State.Ready && engine.Status != SuggestEngine.State.Failed; i++) await Task.Delay(20);
            Equal("claude", engine.Current?.By, "the suggestion keeps who wrote it, whoever the next question goes to");
        }
        finally { LingClient.Spacing = old; }
    }

    static async Task WithOwnVoice(Func<Service, LingClient, AppSettings, SpeakEngine, Task> test, Func<HttpResponseMessage> openaiSays)
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        var folder = Path.Combine(Paths.Root, "voice-review-test");
        try
        {
            var openaiService = new Service((_, _) => openaiSays());
            var (openai, s) = Using(openaiService, "openai");
            var sse = new Service((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("data: {\"audio\":\"AQACAA==\"}\n\ndata: {\"type\":\"speech.audio.done\"}\n\n", System.Text.Encoding.UTF8, "text/event-stream"),
            });
            var ling = Serving(sse, "ling", s: s);
            var reference = new VoiceReference(new PlainProtector(), folder);
            reference.Save(Wav.Bytes(new short[16000 * 11]), "Bom dia a todos.");
            var engine = new SpeakEngine(openai, new Translator(openai), new SessionStore(), s, () => "en", () => null, new NoVoice()) { Reference = reference, Cloner = () => ling };
            await test(openaiService, openai, s, engine);
        }
        finally { LingClient.Spacing = old; try { Directory.Delete(folder, true); } catch { } }
    }

    public static Task TheReserveKeepsSpeakingWhileTheKeyIsRefused() => WithOwnVoice(async (_, openai, s, engine) =>
    {
        Equal(VoiceCatalog.CloneId, s.VoiceBackup, "the user's own voice is the reserve");
        Check(await engine.Voice("Good morning.", "en", new Sink()), "the first sentence is spoken");
        Equal("reserve", engine.LastVoice, "by the reserve");
        Check(!openai.Speaks, "the key is known to be refused now");
        Check(await engine.Voice("And the second one.", "en", new Sink()), "the second too");
        Equal("reserve", engine.LastVoice, "still by the reserve, not Windows' voice");
    }, () => new HttpResponseMessage(HttpStatusCode.Unauthorized));

    public static Task AVoiceThatFailedRestsForAMinute() => WithOwnVoice(async (service, _, _, engine) =>
    {
        var at = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
        engine.Now = () => at;
        Check(await engine.Voice("Good morning.", "en", new Sink()), "spoken");
        Equal("reserve", engine.LastVoice, "the reserve, after the principal failed");
        var asked = service.Sent.Count;
        Check(await engine.Voice("Next one.", "en", new Sink()), "spoken");
        Equal("reserve", engine.LastVoice, "the reserve first while the principal rests");
        Equal(asked, service.Sent.Count, "the principal isn't asked during its minute");
        at = at.AddSeconds(AIRoute.Rest + 1);
        await engine.Voice("A minute later.", "en", new Sink());
        Check(service.Sent.Count > asked, "after the minute the principal is asked again");
    }, () => new HttpResponseMessage(HttpStatusCode.InternalServerError));

    public static void AWordInMyLanguageBreaksThePairOfShortOnes()
    {
        var r = new ReplyLanguage();
        r.Heard("en", 3, "pt", out _);
        Check(!r.Heard("es", 0.6, "pt", out _), "one short Spanish word doesn't move the voice");
        r.Heard("pt", 3, "pt", out _);
        Check(!r.Heard("es", 0.6, "pt", out _), "nor another one after Portuguese in between");
        Equal("en", r.Current, "the voice stays in English");
        Check(r.Heard("es", 0.6, "pt", out _), "two short ones in a row do");
    }

    public static void TheVoiceLogKeepsNoMessage()
    {
        var note = LingClient.SpeechNote("data: {\"type\":\"error\",\"error\":{\"message\":\"Could not say: Good morning Maria\",\"code\":\"bad_request\"}}");
        Check(note is not null && !note.Contains("Maria") && !note.Contains("morning"), $"no words of the sentence: {note}");
        Check(note!.Contains("bad_request"), $"the code stays: {note}");
    }
}
