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

    public static Task ANewKeyOrTestEndsTheRest() => WithOwnVoice(async (service, _, _, engine) =>
    {
        engine.Now = () => new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
        await engine.Voice("Good morning.", "en", new Sink());
        var asked = service.Sent.Count;
        engine.Fresh();
        await engine.Voice("Next one.", "en", new Sink());
        Check(service.Sent.Count > asked, "after a key change or a test, the principal is asked at once");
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

    // MARK: Chamada e pessoas

    public static void TheShapeFileKeepsNoCaptionLine()
    {
        Equal(" «9 palavras»", MeetingShape.Label("How do you work with people in your team", container: false, leaf: true), "a caption line: only how many words");
        Equal(" «2 palavras»", MeetingShape.Label("Legendas ativadas", container: true, leaf: true), "a leaf, even a container's");
        Equal(" «2 palavras»", MeetingShape.Label("Maria Silva", container: true, leaf: false), "a tile named after a person");
        Equal(" «6 palavras»", MeetingShape.Label("Captions: Maria said she uses Kotlin", container: true, leaf: false), "a long name");
        Equal(" \"Participants (3)\"", MeetingShape.Label("Participants (3)", container: true, leaf: false), "the panel the reader looks for");
        Equal("", MeetingShape.Label("", container: true, leaf: false), "no name");
    }

    static Session Named015(params (int Voice, VoiceGuess Guess)[] guesses) => new()
    {
        Id = "c",
        // Two lines a voice, so each gets its number (SpeakerLabels.ShownAfter).
        Lines = [.. guesses.SelectMany(g => new[] { 1, 2 }.Select(k => new TranscriptLine { Id = $"h{g.Voice}-{k}", Speaker = "them", Src = "Hello there everyone.", Voice = g.Voice, SrcLang = "en" }))],
        VoiceGuesses = guesses.ToDictionary(g => g.Voice.ToString(System.Globalization.CultureInfo.InvariantCulture), g => g.Guess),
    };

    public static void ANameReadFromTheMeetingStaysOffTheAI()
    {
        var s = Named015(
            (2, new VoiceGuess { Name = "Maria Silva", Meeting = true }),
            (3, new VoiceGuess { Name = "João Souza", Said = "João" }),
            (4, new VoiceGuess { Name = "Ana" }));
        Equal("2=Maria Silva,3=João Souza,4=Ana", string.Join(",", SpeakerNames.Of(s).OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")), "the screens show every name");
        Equal("3=João,4=Ana", string.Join(",", SpeakerNames.Of(s, ai: true).OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")), "the AI gets only what the people said");
        Equal("João,Ana", string.Join(",", SpeakerLabels.Names(s, ai: true).OrderBy(p => p.Key).Select(p => p.Value)), "the notes' names too");
        var back = Json.Read<Session>(Json.Write(s))!.VoiceGuesses!;
        Check(back["2"].Meeting && back["3"].Said == "João" && !back["4"].Meeting, "where it came from is kept with the call");
        Check(!Json.Write(s).Contains("forAi", StringComparison.OrdinalIgnoreCase), "and what the AI may get isn't written");
    }

    public static void AnIntroductionDoesntOverrideTheMeetingsName()
    {
        var store = new SessionStore();
        var s = store.Begin();
        try
        {
            store.GuessVoice(s.Id, 2, "Maria Silva", "h1", meeting: true);
            store.GuessVoice(s.Id, 2, "Mary", "h2");
            Equal("Maria Silva", store.Get(s.Id)!.VoiceGuesses!["2"].Name, "the captions' name stays");
            store.GuessVoice(s.Id, 3, "Ana", "h3");
            store.GuessVoice(s.Id, 3, "Ana Lima", "h4", meeting: true);
            Equal("Ana Lima", store.Get(s.Id)!.VoiceGuesses!["3"].Name, "and goes over the AI's guess");
            store.GuessVoice(s.Id, 5, "João Souza", "h5", said: "João");
            store.GuessVoice(s.Id, 6, "Priya", "h6", said: "Priya");
            Check(store.Get(s.Id)!.VoiceGuesses!["5"].Said == "João" && store.Get(s.Id)!.VoiceGuesses!["6"].Said is null, "what was said, when the list wrote it longer");
            Equal(null, store.Get(s.Id)!.Participants, "a name from the captions isn't added to the meeting's list");
        }
        finally { store.Delete(s.Id); }
    }

    public static void NamesCanBeReadWhileTheyAreWritten()
    {
        var store = new SessionStore();
        var s = store.Begin();
        try
        {
            var live = store.Get(s.Id)!;
            var errors = 0;
            var writer = Task.Run(() => { for (int v = 0; v < 3000; v++) store.GuessVoice(s.Id, v, "Ana", "h"); });
            while (!writer.IsCompleted)
                try { SpeakerNames.Of(live); SpeakerLabels.Names(live); } catch (Exception) { errors++; }
            writer.Wait();
            Equal(0, errors, "a screen reading the live meeting never catches a half-written dictionary");
            Equal(3000, SpeakerNames.Of(live).Count, "and every name is there");
        }
        finally { store.Delete(s.Id); }
    }

    public static void ACaptionNameOffTheListEndsTheTurn()
    {
        string Said(List<(string Name, string Text)> pairs) => string.Join(";", pairs.Select(p => $"{p.Name}|{p.Text}"));
        Equal("Maria Silva|So what is your main stack today",
            Said(MeetingPeople.Pairs(["Maria Silva", "So what is your main stack today", "Priya Nair", "We use Kotlin mostly here", "Você", "I work with dotnet mostly"], People013)),
            "someone who came in later, and the user, aren't Maria");
        Equal("Maria Silva|What is your stack?",
            Said(MeetingPeople.Pairs(["Maria Silva: What is your stack?", "Priya Nair: We use Kotlin", "You: I work with dotnet", "and test it with xunit"], People013)),
            "on Zoom's lines too");
        Equal("Priya Nair|We use Kotlin mostly.",
            Said(MeetingPeople.Pairs(["Priya Nair", "We use Kotlin mostly.", "Alberto Gabriel (Você)", "I work with dotnet mostly."], [])),
            "without a list, the user's own tile");
        Equal("Maria Silva|So what is your main stack today;Maria Silva|Resumindo: we need dotnet and React",
            Said(MeetingPeople.Pairs(["Maria Silva", "So what is your main stack today", "Yes", "Resumindo: we need dotnet and React"], People013)),
            "a short line in her captions stays hers");
        Equal("Maria Silva|What is your stack?",
            Said(MeetingPeople.Pairs(["Maria Silva: What is your stack?", "Priya: We use Kotlin here"], People013)),
            "a one-word name off the list ends her turn");
        Equal("Maria Silva|So what is your stack today",
            Said(MeetingPeople.Pairs(["Maria Silva", "So what is your stack today", "Carlos", "We use Kotlin mostly here"], People013)),
            "and so does a one-word tile");
        Equal("Maria Silva|So what is your stack today;Maria Silva|we use dotnet and React",
            Said(MeetingPeople.Pairs(["Maria Silva", "So what is your stack today", "Yes", "we use dotnet and React"], [])),
            "without a list, \"Yes\" isn't a person");
        foreach (var word in new[] { "Correct", "Verdade", "Fechado", "Uhum", "Agreed", "Sorry", "Thank You", "Atenção: o deploy é amanhã" })
            Equal("Maria Silva", MeetingPeople.Pairs(["Maria Silva", "So what is your stack today", word, "we use dotnet and React"], []).LastOrDefault().Name, $"nor \"{word}\"");
    }

    public static void TheWordHandedByNameSkipsThanks()
    {
        Equal(null, MeetingPeople.Addressed("Maria, thanks for that.", People013), "thanking her after she spoke");
        Equal(null, MeetingPeople.Addressed("Maria, muito obrigado.", People013), "in Portuguese too");
        Equal(null, MeetingPeople.Addressed("Maria, that was great.", People013), "nor praising her");
        Equal("Maria Silva", MeetingPeople.Addressed("Maria, what do you think?", People013), "asking her is handing her the word");
        Equal("Maria Silva", MeetingPeople.Addressed("Maria, go ahead please.", People013), "and so is a hand-over");
        Equal("João Souza", MeetingPeople.Addressed("joao, can you share your screen?", People013), "without the accent nor a capital");
        Equal("João Souza", MeetingPeople.Addressed("Over to you, Joao.", People013), "handing over without the accent");
    }

    public static void ThankingThenHandingOverHandsOver()
    {
        Equal("Maria Silva", MeetingPeople.Addressed("Great, thanks. Over to you, Maria.", People013), "thanks for the last answer, then the word to her");
        Equal("Maria Silva", MeetingPeople.Addressed("Obrigado. Alguma dúvida, Maria?", People013), "in Portuguese");
        Equal("João Souza", MeetingPeople.Addressed("Obrigada pela resposta. Agora com você, João.", People013), "handing over with \"com você\"");
        Equal("João Souza", MeetingPeople.Addressed("Thanks, Maria. João, what do you think?", People013), "thanking one, asking the other");
        Equal("Maria Silva", MeetingPeople.Addressed("Maria, tell us about the team.", People013), "a request with no question mark");
        Equal("Maria Silva", MeetingPeople.Addressed("Maria, conta pra gente como foi o projeto.", People013), "in Portuguese too");
        Equal(null, MeetingPeople.Addressed("Maria, I will go ahead and share my screen.", People013), "telling her what one is about to do");
        foreach (var line in new[] { "Maria, como eu disse, o projeto atrasou.", "Maria, quando a gente fechou o contrato, foi caro.", "Maria, what I meant was the API.", "João, fala comigo depois da reunião.", "Maria, show!" })
            Equal(null, MeetingPeople.Addressed(line, People013), $"no request: {line}");
        Equal("João Souza", MeetingPeople.Addressed("João, fala um pouco do time.", People013), "\"fala um pouco\" is one");
    }

    public static void ABrowserOnTheMicDoesntHoldZoomOn()
    {
        var both = new Dictionary<string, string> { ["chrome.exe"] = "Chrome", ["zoom.exe"] = "Zoom" };
        var w = Watch();
        Equal(null, w.Tick(At(10), both, true), "in a Zoom call, a tab with the mic open");
        Equal(null, w.Tick(At(20), Chrome, true), "Zoom hangs up");
        Equal(new MeetingEndWatch.Pending(MeetingEndWatch.Reason.AppLeft("Zoom"), At(50)), w.Waiting, "Zoom's hang-up, named after Zoom");
        Equal(MeetingEndWatch.Reason.AppLeft("Zoom"), w.Tick(At(50), Chrome, true), "it ends though the browser still holds the mic");

        var quiet = Watch();
        quiet.Tick(At(10), Chrome, true);
        quiet.Tick(At(700), Chrome, true);
        Equal("silence", quiet.Waiting?.Reason.Kind, "a browser holding the mic doesn't hold off silence");
    }

    public static void AVoiceMessageStartsNothing()
    {
        var whatsapp = new Dictionary<string, string> { ["5319275a.whatsappdesktop"] = "WhatsApp" };
        var slack = new Dictionary<string, string> { ["slack.exe"] = "Slack" };
        Equal(null, MicUse.Started(NoCalls, whatsapp), "recording a voice message isn't a call");
        Equal(null, MicUse.Started(NoCalls, slack), "nor a clip");
        Check(!MicUse.Starts(whatsapp) && !MicUse.Starts(slack) && MicUse.Starts(new Dictionary<string, string> { ["zoom.exe"] = "Zoom" }), "only a meeting app starts the next meeting");
        var w = Watch();
        w.Tick(At(10), whatsapp, true);
        w.Tick(At(20), NoCalls, true);
        Equal("WhatsApp", w.Waiting?.Reason.Name, "a WhatsApp call on still ends when it hangs up");
    }

    public static void AVoiceMessageDoesntEndABrowsersCall()
    {
        var both = new Dictionary<string, string> { ["chrome.exe"] = "Chrome", ["5319275a.whatsappdesktop"] = "WhatsApp" };
        var w = Watch();
        w.Tick(At(10), Chrome, true);
        Equal(null, w.Tick(At(20), both, true), "a voice message in the middle of a Meet call");
        Equal(null, w.Tick(At(30), Chrome, true), "the message is sent");
        Equal(null, w.Waiting, "the call goes on");
        w.Tick(At(40), NoCalls, true);
        Equal(MeetingEndWatch.Reason.BrowserLeft("Chrome"), w.Waiting?.Reason, "Meet hangs up: a browser's end, so talk going on keeps it");
    }

    public static void AWhatsAppCallWithABrowserNearbyIsACall()
    {
        var whatsapp = new Dictionary<string, string> { ["5319275a.whatsappdesktop"] = "WhatsApp" };
        var both = new Dictionary<string, string> { ["chrome.exe"] = "Chrome", ["5319275a.whatsappdesktop"] = "WhatsApp" };
        var w = Watch();
        w.Tick(At(10), whatsapp, true);
        w.Tick(At(15), both, true);
        w.Tick(At(20), Chrome, true);
        Equal(MeetingEndWatch.Reason.AppLeft("WhatsApp"), w.Waiting?.Reason, "a call on WhatsApp, then a tab takes the mic: WhatsApp's hang-up ends it");
        Equal(MeetingEndWatch.Reason.AppLeft("WhatsApp"), w.Tick(At(50), Chrome, true), "after the grace");

        var together = Watch();
        together.Tick(At(10), both, true);
        together.Tick(At(20), Chrome, true);
        Equal(null, together.Tick(At(60), Chrome, true), "both at once can't be told apart: a voice message in a Meet call doesn't end it");

        var muted = Watch();
        muted.Tick(At(0), Chrome, false);
        muted.Tick(At(5), NoCalls, false);
        muted.Tick(At(8), whatsapp, false);
        muted.Tick(At(10), both, true);
        muted.Tick(At(20), Chrome, true);
        Equal(null, muted.Tick(At(60), Chrome, true), "Meet let go of the mic for a moment before the message: still the Meet call");
    }

    public static void AVoiceMessageAfterAMutedMeetIsAClip()
    {
        var whatsapp = new Dictionary<string, string> { ["5319275a.whatsappdesktop"] = "WhatsApp" };
        var after = Watch();
        after.Tick(At(10), Chrome, true);
        after.Tick(At(20), NoCalls, true);
        after.Heard(At(40));
        Equal(null, after.Waiting, "the browser let go and the talk went on");
        after.Tick(At(100), whatsapp, true);
        Equal(null, after.Tick(At(200), NoCalls, true), "Meet may only be muted: a voice message then doesn't end the call");
        Equal(null, after.Waiting, "nor starts a countdown");
        after.Tick(At(300), Chrome, true);
        after.Tick(At(310), NoCalls, true);
        Equal(MeetingEndWatch.Reason.BrowserLeft("Chrome"), after.Waiting?.Reason, "Meet back on the mic still ends as a browser");

        var kept = Watch();
        kept.Tick(At(10), Chrome, true);
        kept.Tick(At(20), NoCalls, true);
        Equal("browser", kept.Waiting?.Reason.Kind, "\"O Chrome largou o microfone\"");
        kept.KeepGoing(At(30));
        kept.Tick(At(40), NoCalls, true);
        kept.Tick(At(60), whatsapp, true);
        kept.Tick(At(80), NoCalls, true);
        Equal(null, kept.Waiting, "after 继续记录 the Meet goes on: a voice message is still a clip");
        kept.Tick(At(90), Chrome, true);
        kept.Heard(At(95));
        Equal(null, kept.Tick(At(110), Chrome, true), "Meet back on the mic, people talking: no end");

        var zoom = Watch();
        zoom.Tick(At(10), new Dictionary<string, string> { ["zoom.exe"] = "Zoom" }, true);
        zoom.Tick(At(20), NoCalls, true);
        zoom.KeepGoing(At(30));
        zoom.Tick(At(60), whatsapp, true);
        zoom.Tick(At(80), NoCalls, true);
        Equal(MeetingEndWatch.Reason.AppLeft("WhatsApp"), zoom.Waiting?.Reason, "with no browser in the meeting, a WhatsApp call is a call");
    }

    public static void AskingInOtherWordsHandsOver()
    {
        foreach (var line in new[]
        {
            "Maria, walk me through your project.", "Maria, talk to us about the migration.", "Maria, give me an overview of the stack.",
            "Maria, show us your screen.", "Maria, what do you think.", "Maria, conta como foi o projeto.", "Maria, me conta do time.",
            "Maria, fala aí.", "Maria, o que você acha.", "Maria, qual sua opinião.", "Maria, pode falar.", "Maria, pode nos contar como foi.",
            "Maria, você poderia explicar a arquitetura.", "Maria, conte um pouco do projeto.",
            "Maria, pode se apresentar.", "Maria, você poderia se apresentar.", "Maria, pode nos dar uma visão geral do projeto.",
            "Maria, você pode dar um exemplo.", "Maria, pode trazer um exemplo.", "Maria, poderia passar pra gente como foi.",
            "Maria, pode prosseguir.", "Maria, pode ir.", "Maria, pode resumir.", "Maria, pode complementar.", "Maria, pode abrir sua tela.",
            "Maria, please go ahead.", "Maria, me fala um pouco sobre você.", "Maria, conta aí.", "Maria, qual é a sua opinião.",
            "Maria, conta como foi depois da migração.", "Maria, conta mais.",
            "Maria, go ahead, we'll take questions later.", "Maria, share your screen, and we'll discuss the numbers later.",
            "Maria, pode começar, as perguntas ficam pra depois.", "Maria, pode apresentar, e a gente deixa as dúvidas pra mais tarde.",
            "Maria, pode falar o que você fez ontem e o que vai fazer amanhã.", "Maria, explica o plano para amanhã.", "Maria, conta como ficou depois.",
            "Maria, pode explicar o que acontece depois disso.", "Maria, give us a second example.",
        })
            Equal("Maria Silva", MeetingPeople.Addressed(line, People013), $"a request: {line}");
        foreach (var line in new[]
        {
            "Maria, pode deixar que eu faço.", "Maria, pode ser.", "Maria, pode crer.", "Maria, conte comigo!", "Maria, você poderia ter avisado.",
            "Maria, pode ficar tranquila.", "Maria, conta corrente é outra coisa.",
            "Maria, give me a second, I'll share my screen.", "Maria, give me a minute.", "Maria, give me one sec.", "Maria, give us a moment.",
            "Maria, talk to me after the call.", "Maria, show me later.", "Maria, tell me later.", "Maria, me conta depois.", "Maria, nos conta depois.",
            "Maria, me conta mais tarde.", "Maria, fala mais tarde comigo.", "Maria, conta mais tarde.", "Maria, conta como certo.",
            "Maria, você pode falar comigo depois.", "Maria, pode irritar o cliente.",
            "Maria, pode ir embora, a gente fecha aqui.", "Maria, pode ir almoçar.", "Maria, pode ir que eu fecho.", "Maria, pode dar certo.",
            "Maria, pode dar errado se a gente não testar.", "Maria, pode passar, eu já vi.", "Maria, pode abrir mão disso.",
        })
            Equal(null, MeetingPeople.Addressed(line, People013), $"no request: {line}");
    }

    // MARK: Base, registro e preparação

    public static void PersonalDataInOtherShapesIsCleaned()
    {
        var c = VaultBase.Clean("CPF 12345678909 e 123456789-09. Ligar 91234-5678, Tel 3123 4567. " +
            "Supabase sbp_" + "0123456789abcdef0123456789abcdef01234567, Google AIza" + "SyA1234567890abcdefghijklmnopqrstuv, " +
            "projeto 3f2b8c1e-4d5a-4b6c-9e7f-0a1b2c3d4e5f. Senha do banco: \"minha senha forte\".\n" +
            "Wi-Fi do escritório, senha: casa azul de praia. Depois ligar.");
        foreach (var gone in new[] { "12345678909", "123456789-09", "91234", "3123 4567", "sbp_", "AIzaSy", "3f2b8c1e", "minha senha forte", "casa azul de praia" })
            Check(!c.Contains(gone), $"{gone} is gone: {c}");
        Check(c.Contains("Senha do banco: [removido]") && c.Contains("senha: [removido]. Depois ligar."), $"says what was there, and the next sentence stays: {c}");
        const string work = "Entre 2025-2026 a agenda teve 1.200 clientes, na versão 10.0.404, de 26/11/2026; o plano vai de 2019 a 2026, com 40 migrações. " +
            "Atende de 2000-5000 pacientes, com chaves de 2048 4096 bits e token: JWT em cookie.";
        Equal(work, VaultBase.Clean(work), "the numbers of the work stay");
    }

    public static void PhonesWithNoLabelAndPasswordsInConfigAreCleaned()
    {
        var c = VaultBase.Clean("Telefones: 3241-5566 / 3241-5567. Dra. Ana 3241-5568. Ramal da recepção 3241 5569.\n" +
            "Senha do banco de produção: abc 123. DB_PASSWORD=xyz789. Depois api_key=supersecretvalue");
        foreach (var gone in new[] { "3241", "abc 123", "xyz789", "supersecretvalue" })
            Check(!c.Contains(gone), $"{gone} is gone: {c}");
        Check(c.Contains("Senha do banco de produção: [removido]. DB_PASSWORD=[removido]. Depois api_key=[removido]"), $"each says what was there: {c}");
        Equal("Hash de senha: [removido]. Senha forte: [removido]. Rate limit: 5 tentativas.",
            VaultBase.Clean("Hash de senha: bcrypt com custo 12. Senha forte: mínimo 12 caracteres. Rate limit: 5 tentativas."),
            "how passwords are handled loses its value too, and the next sentence stays");
    }

    public static void APasswordLabeledAnyWayIsCleaned()
    {
        foreach (var line in new[]
        {
            "Senha Wi-Fi: casa azul de praia", "Senha padrão: 123456", "Senha admin: Mudar@123", "Senha root: toor", "Senha provisória: Abc@2026",
            "Senha Supabase: zz9900", "SENHA FTP: ftp1234", "Password Wi-Fi: blue house", "Password (staging): hunter2", "Senha (produção): abc123",
            "Senha do Wi-Fi do escritório novo: casa azul", "Senha do servidor de produção nova: abc 123", "Esqueci a senha do banco: abc123",
            "Campo senha: Teste@123", "Troca senha: Nova@2025", "Storage password: minio123", "Senha de recuperação: 8F3K-22LM",
            "Senha do reset: Mudar@123", "Senha do HashiCorp Vault: root123", "Senha da rede segura: Abc12345", "Client secret do fluxo OAuth: abc123xyz",
            "Senha temporária após reset: Temp@2024", "Default password (after reset): ChangeMe123", "Senha forte gerada: K9#mPz!2xQ",
            "Senhas do servidor: abc123", "Passwords: hunter2", "Senha do servidor antigo de homologação que ficava na sala dois do prédio: abc123",
            "Senha: 'sem fim", "Hash de senha: bcrypt",
            "Senhas do servidor: abc123, def456, ghi789", "Passwords: hunter2, letmein", "Senhas: admin123; root456", "Senha: abc, def",
            "PGPASSWORD=abc123 psql -h db", "adminPassword: hunter2", "\"dbPassword\": \"s3cr3t\"", "clientSecret: abc123xyz", "senha1: abc123; senha2: def456",
            "**Senha:** abc123", "Senha do https://painel.x.com: abc123", "db_password=abc123", "PWD: abc123",
            "A senha do servidor antigo de homologação que ficava na sala dois do prédio novo, aquele perto da cantina que fechou no ano passado, " +
                "e que ninguém mais usa desde que a gente migrou tudo para a nuvem em dois mil e vinte e quatro: abc123",
        })
        {
            var c = VaultBase.Clean(line + ". Fim.");
            var last = line.Split([' ', ':', '=', '"', '\'', '`', ',', ';'], StringSplitOptions.RemoveEmptyEntries)[^1];
            Check(c.EndsWith("[removido]. Fim.") && !c.Contains(last), $"the value is gone, whatever its label: {c}");
        }
        foreach (var line in new[] { "senha1: abc123; senha2: def456", "Senhas do servidor: abc123, def456, ghi789", "Senhas: \"abc123\", \"def456\"",
            "Senhas: `abc123`, `def456`", "Senha: `abc123` ou `def456`" })
        {
            var c = VaultBase.Clean(line);
            Check(!c.Contains("abc123") && !c.Contains("def456") && !c.Contains("ghi789"), $"every value of a list: {c}");
        }
    }

    public static void APasswordOnTheNextLineOrInALinkIsCleaned()
    {
        Equal("Senha:\n[removido]\nOutra linha.", VaultBase.Clean("Senha:\nabc123\nOutra linha."), "the line under the label");
        Equal("**Senha:**\n[removido]", VaultBase.Clean("**Senha:**\nabc123"), "in bold");
        Equal("- Senha:\n  - [removido]", VaultBase.Clean("- Senha:\n  - abc123"), "in a list");
        Equal("Senha do banco:\r\n\r\n[removido]\r\nFim.", VaultBase.Clean("Senha do banco:\r\n\r\nabc123\r\nFim."), "after a blank line, with Windows line ends");
        Equal("DATABASE_URL=postgres://postgres:[removido]@localhost:5432/db", VaultBase.Clean("DATABASE_URL=postgres://postgres:abc123@localhost:5432/db"), "in a link");
        Equal("REDIS_URL=redis://:[removido]@cache:6379/0", VaultBase.Clean("REDIS_URL=redis://:s3nhaRedis@cache:6379/0"), "in a link with no user");
        Equal("Senhas:\n- [removido]\n- [removido]\n- [removido]\nDepois.", VaultBase.Clean("Senhas:\n- abc123\n- def456\n- ghi789\nDepois."), "a list under the label");
        Equal("**Senhas:**\n- [removido]\n- [removido]", VaultBase.Clean("**Senhas:**\n- Gmail: abc123\n- GitHub: def456"), "a list of accounts");
        Equal("Senha:\n1. [removido]", VaultBase.Clean("Senha:\n1. abc123"), "a numbered list");
        Equal("- Senha:\n  - [removido]\n- Usuário: alberto", VaultBase.Clean("- Senha:\n  - abc123\n- Usuário: alberto"), "under a list item, only its own items");
        Equal("## Login\nTela de troca de senha:\n## Arquitetura\nUsei Next.js.", VaultBase.Clean("## Login\nTela de troca de senha:\n## Arquitetura\nUsei Next.js."), "a heading isn't a value");
        const string work = "Resenha: ótimo livro. Secretaria: Ana Lima. Secretária executiva: Bia. " +
            "Política de senhas documentada em https://docs.supabase.com/guides/auth/passwords e no Notion.\n" +
            "Ele desenha a arquitetura: API em .NET, fila no RabbitMQ e banco Postgres. Depois revisamos.\n" +
            "Como desenhar a solução:\nComecei pelo modelo de dados.\n" +
            "O sistema foi redesenhado em 2024: telas novas. A tela foi desenhada para mobile: React Native. Desenhamos o fluxo assim: login e agenda. " +
            "Ele fez tudo secretamente: sem avisar.";
        Equal(work, VaultBase.Clean(work), "a review, a secretary, drawing and a link about passwords stay");
        var line = string.Concat(Enumerable.Repeat("senha ", 20000));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        VaultBase.Clean(line);
        Check(clock.ElapsedMilliseconds < 2000, $"a huge line with no colon stays fast: {clock.ElapsedMilliseconds} ms");
    }

    public static void APasswordInConfigOrUnderAnyLabelIsCleaned()
    {
        var leaks = new[]
        {
            // Glued to an acronym or all in lowercase, the way .NET and PHP config write it.
            "\"DBPassword\": \"hunter2\"", "FTPPassword: hunter2", "SMTPPassword=hunter2", "AWSSecretKey=hunter2", "\"JWTSecret\": \"hunter2\"",
            "userPWD=hunter2", "dbpassword=hunter2", "newpassword=hunter2", "$dbpassword = \"hunter2\";", "confirmarsenha: hunter2", "campoDeSenha: hunter2",
            // Below a label: starting with "#", decorated, after a rule, in a YAML block, an old Mac line end.
            "Senha:\n#Inova2024hunter2", "==Senha:==\nhunter2", "`Senha:`\nhunter2", "<mark>Senha:</mark>\nhunter2", "**Senha: **\nhunter2",
            "Senha: ⬇️\nhunter2", "Senha: \nhunter2", "password: |\n  hunter2\n  hunter2", "Senha:\n---\nhunter2", "Senha:\rhunter2",
            "Senha:\n```\nhunter2\n```", "Senha:\nSenha do admin:\nhunter2", "Senhas:\nGmail:\nhunter2",
            // Accounts with no list mark.
            "Senhas:\nGmail:\nabc\nGitHub:\nhunter2", "Senhas:\n\nGmail:\nabc\n\nGitHub:\n- hunter2", "Senhas:\nGmail: abc\nGitHub: hunter2\nuser=hunter2",
            // Lists: at the label's level, with blank lines, with continuations, in a callout.
            "- Senhas:\n- Gmail: hunter2\n- GitHub: hunter2", "Senhas:\n- abc\n\n- hunter2", "Senhas:\n- Gmail\n  hunter2\n- GitHub\n  hunter2",
            "> - Senhas:\n>   - hunter2\n>   - hunter2", "> Senha:\n> hunter2",
            // A link whose password has "@" or "/".
            "https://alberto:hunter2/ss@painel.x.com", "postgres://app:ss@hunter2@localhost",
        }.Select(VaultBase.Clean).Where(c => c.Contains("hunter2") || c.Contains("Inova2024")).ToList();
        Check(leaks.Count == 0, $"the value is gone ({leaks.Count}): {string.Join(" ‖ ", leaks)}");
        Equal("> Senha:\n> [removido]", VaultBase.Clean("> Senha:\n> abc123"), "a callout keeps its mark");
        Equal("postgres://app:[removido]@localhost:5432/db", VaultBase.Clean("postgres://app:p@ss@localhost:5432/db"), "the link keeps its host");
        Equal("- Senha:\n  [removido]\n- Usuário: alberto", VaultBase.Clean("- Senha:\n  abc123\n- Usuário: alberto"), "under a list item, the next item stays");
        Equal("Senha:\n[removido]\nUsuário:\nalberto", VaultBase.Clean("Senha:\nabc123\nUsuário:\nalberto"), "a label after the value stays");
        Equal("Senhas:\n[removido]\n[removido]\nComprar pão.", VaultBase.Clean("Senhas:\nGmail: abc\nGitHub: def\nComprar pão."), "the accounts go, the next line stays");
        const string work = "Secretário: João Lima. RESENHA: boa. Ele DESENHA: telas novas.\n## Senhas\nTroca a cada 90 dias.";
        Equal(work, VaultBase.Clean(work), "a secretary, a review, drawing and a heading stay");
    }

    public static void PhonesInAListAreCleaned()
    {
        var c = VaultBase.Clean("Telefones: 3241-5566/5567. Recepção 3241-5566/3241-5567. Fone 3241-5566,3241-5567. Cel 91234-5678/91234-5679. Dra. Ana 3241-5566/67.");
        Equal("Telefones: [telefone]. Recepção [telefone]/[telefone]. Fone [telefone],[telefone]. Cel [telefone]/[telefone]. Dra. Ana [telefone].", c, "each phone of a list");
        const string work = "Portas 5432 5433, resolução 2560 1440, de 2500-3000 reais por mês.";
        Equal(work, VaultBase.Clean(work), "ports, screen sizes and amounts stay");
    }

    public static async Task AnAnswerWithNoBaseIsOutside()
    {
        var e = new SuggestEngine((_, _, _) => Task.FromResult("{\"pergunta\":\"Você já usou Kafka?\",\"resposta\":\"Usei Kafka em produção por anos.\",\"foraDoPerfil\":false}"),
            () => null, notes: _ => ("", 0, [])) { CallId = () => "c" };
        var (_, r) = await Kept009(e, () => e.Heard(Kubernetes009()));
        Check(e.Current!.OutsideProfile && r.Outside, "no profile and no note: outside, whatever the model said");
        Check(r.NoProfile, "and the record knows there was no profile");
        var s = Call009();
        s.Suggestions = [r];
        Check(SessionStore.Markdown(s).Contains("base: nenhuma") && !SessionStore.Markdown(s).Contains("só o perfil"), "the file doesn't say \"só o perfil\"");
    }

    public static async Task AGapsNoteThatCantBeWrittenIsTriedAgain()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cicada-gaps-retry-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(dir, "Cicada");
        Directory.CreateDirectory(folder);
        var store = new SessionStore();
        var s = store.Begin(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.FromHours(-3)));
        var gaps = Path.Combine(folder, FolderExportFormat.GapsFile);
        File.WriteAllText(gaps, FolderExportFormat.GapsHeader);
        try
        {
            store.Append(s.Id, Kubernetes009());
            store.AddSuggestion(s.Id, Call009().Suggestions![0]);
            store.End(s.Id, s.StartedAt.AddMinutes(20));
            store.Rename(s.Id, "Entrevista");
            var index = Path.Combine(dir, "FolderExport.json");
            var ex = new FolderExporter(store, new AppSettings(), index) { Delay = TimeSpan.FromMilliseconds(20) };
            ex.Choose(folder);
            await ex.Idle();
            using (new FileStream(gaps, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                ex.WriteAll();
                await ex.Idle();
            }
            Check(!File.ReadAllText(gaps).Contains("Kubernetes"), "open in another program: not written");
            Check(Json.Read<FolderExporter.Index>(File.ReadAllText(index))!.Pending.Contains(s.Id), "the meeting stays waiting");
            ex.Retry();
            await Task.Delay(800);
            await ex.Idle();
            Check(File.ReadAllText(gaps).Contains("Você já usou Kubernetes em produção?"), "tried again, the question is there");
            var after = Json.Read<FolderExporter.Index>(File.ReadAllText(index))!;
            Check(after.Gaps.Count == 1 && !after.Pending.Contains(s.Id), "and nothing waits");
        }
        finally
        {
            store.Delete(s.Id);
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    public static void AFitNoNoteBacksIsNone()
    {
        var p = new InterviewPrep();
        var json = "{\"cargo\":\"Dev\",\"requisitos\":[" +
            "{\"requisito\":\"Kafka\",\"base\":\"forte\",\"como\":\"Usei Kafka.\",\"notas\":[\"kafka-em-producao\"]}," +
            "{\"requisito\":\"Postgres\",\"base\":\"forte\",\"como\":\"RLS em todas as tabelas.\",\"notas\":[\"agenda › Banco\"]}," +
            "{\"requisito\":\"C#\",\"base\":\"parcial\",\"como\":\"Do perfil.\",\"notas\":[]}]}";
        Check(PrepWork.Fill(p, json, ["agenda"]), "read");
        Equal("nenhuma,forte,parcial", string.Join(",", p.Requirements.Select(r => r.Fit)), "a fit whose notes were all made up is none; one from the profile stays");
        Equal("agenda", string.Join(",", p.Requirements[1].Notes), "the note it was given");
    }

    public static void WhatMadeUpNotesBackIsntShown()
    {
        var p = new InterviewPrep();
        var json = "{\"cargo\":\"Dev\",\"requisitos\":[{\"requisito\":\"Kafka\",\"base\":\"forte\",\"como\":\"Usei Kafka por 3 anos.\",\"notas\":[\"kafka-em-producao\"]}]," +
            "\"perguntas\":[{\"pergunta\":\"Como você usa Kafka?\",\"rascunho\":\"Uso Kafka há 3 anos.\",\"notas\":[\"kafka-em-producao\"]}," +
            "{\"pergunta\":\"Como é o seu banco?\",\"rascunho\":\"Uso RLS.\",\"notas\":[\"agenda › Banco\"]}," +
            "{\"pergunta\":\"Por que esta empresa?\",\"rascunho\":\"Gosto do produto.\",\"notas\":[]}]}";
        Check(PrepWork.Fill(p, json, ["agenda"]), "read");
        Equal("", p.Requirements[0].How, "no \"como\" from notes that don't exist");
        Equal("|Uso RLS.|Gosto do produto.", string.Join("|", p.Questions.Select(q => q.Draft)), "nor a draft; one backed by a real note, or citing none, stays");
    }

    public static void ANoteCitedAsALinkIsTheNote()
    {
        var p = new InterviewPrep();
        var json = "{\"cargo\":\"Dev\",\"requisitos\":[" +
            "{\"requisito\":\"Postgres\",\"base\":\"forte\",\"como\":\"RLS.\",\"notas\":[\"[[agenda|Agenda]]\"]}," +
            "{\"requisito\":\"Next\",\"base\":\"forte\",\"como\":\"App Router.\",\"notas\":[\"agenda.md\"]}," +
            "{\"requisito\":\"Kafka\",\"base\":\"forte\",\"como\":\"Usei Kafka.\",\"notas\":\"kafka-em-producao\"}]," +
            "\"perguntas\":[{\"pergunta\":\"Como é o seu banco?\",\"rascunho\":\"Uso RLS.\",\"notas\":[\"agenda#Banco\"]}]}";
        Check(PrepWork.Fill(p, json, ["agenda"]), "read");
        Equal("forte:RLS.:agenda,forte:App Router.:agenda,nenhuma::", string.Join(",", p.Requirements.Select(r => $"{r.Fit}:{r.How}:{string.Join("+", r.Notes)}")),
            "a real note as a link or a file is that note; a made-up one given as text, not a list, backs nothing");
        Equal("Uso RLS.", p.Questions[0].Draft, "a heading of a real note backs the draft");

        var q = new InterviewPrep();
        Check(PrepWork.Fill(q, "{\"cargo\":\"Dev\",\"requisitos\":[" +
            "{\"requisito\":\"Postgres\",\"base\":\"forte\",\"como\":\"RLS.\",\"notas\":[\"agenda.md#Banco\"]}," +
            "{\"requisito\":\"Next\",\"base\":\"forte\",\"como\":\"App Router.\",\"notas\":\"agenda, kafka\"}," +
            "{\"requisito\":\"Kafka\",\"base\":\"forte\",\"como\":\"Usei Kafka.\",\"notas\":[{\"nota\":\"kafka-em-producao\"}]}," +
            "{\"requisito\":\"Redis\",\"base\":\"forte\",\"como\":\"Cache.\",\"notas\":[5]}]}", ["agenda"]), "read");
        Equal("forte:RLS.,forte:App Router.,nenhuma:,nenhuma:", string.Join(",", q.Requirements.Select(r => $"{r.Fit}:{r.How}")),
            "a file with a heading, or several names in one text, are real notes; something else in their place backs nothing");
    }

    // MARK: Interface

    public static void TheThreeStatusesAgree()
    {
        var warn = Rows015(("Voz traduzida", Connections.State.Warn), ("Saída da voz", Connections.State.Warn));
        Check(!HomeState.Blocked(warn), "yellow ones don't stop the call");
        Equal("Pronto para a chamada", HomeState.Title(false, warn), "the Início");
        Check(HomeState.Status(warn).StartsWith("Pronto") && TrayText.Status(null, false, warn).StartsWith("Pronto"), "the menu's foot and the tray say the same");
        var red = Rows015(("Ouvir e traduzir", Connections.State.Fail));
        Check(HomeState.Blocked(red), "a red one does");
        Check(HomeState.Title(false, red) == "Falta configurar" && HomeState.Status(red).StartsWith("Falta configurar") && TrayText.Status(null, false, red).StartsWith("Falta configurar"), "and all three say so");
    }
}
