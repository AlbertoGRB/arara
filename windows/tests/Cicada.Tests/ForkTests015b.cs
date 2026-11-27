// Tests for the fork's main window (015, parte B): each meeting's line in the list, the filter of
// prepared interviews, the questions without base, and what the Início says for each situation.
using Cicada;

static partial class Tests
{
    static readonly TimeZoneInfo Brt015 = TimeZoneInfo.CreateCustomTimeZone("BRT-015", TimeSpan.FromHours(-3), "BRT", "BRT");
    static readonly DateTimeOffset Now015 = new(2026, 11, 27, 15, 0, 0, TimeSpan.FromHours(-3));

    static Session Meeting015(string id, DateTimeOffset start, int minutes, params TranscriptLine[] lines) =>
        new() { Id = id, StartedAt = start, EndedAt = start.AddMinutes(minutes), Lines = [.. lines] };

    static TranscriptLine Them015(string id, int voice) => new() { Id = id, Speaker = "them", Voice = voice, Src = "we should ship it soon", SrcLang = "en" };

    public static void EachMeetingSaysWhenHowLongAndWho()
    {
        var noon = new DateTimeOffset(2026, 11, 27, 12, 24, 0, TimeSpan.FromHours(-3));
        var s = Meeting015("a", noon, 32);
        Equal("12:24 · 32 min", MeetingList.Line(s, Now015, zone: Brt015), "nobody known yet");
        s.Participants = ["Maria Silva", "João Souza"];
        Equal("12:24 · 32 min · Maria Silva, João Souza", MeetingList.Line(s, Now015, zone: Brt015), "today: the time, and the names the meeting app listed");
        Equal("Hoje, 12:24 · 32 min · Maria Silva, João Souza", MeetingList.Line(s, Now015, day: true, zone: Brt015), "the Início says the day");
        Equal("12:24 · ouvindo agora · Maria Silva, João Souza", MeetingList.Line(s, Now015, live: true, zone: Brt015), "the meeting being heard");

        s.VoiceNames = new() { ["1"] = "maria silva", ["2"] = "Priya Nair" };
        Equal("Maria Silva, João Souza, Priya Nair", MeetingList.Who(s), "a voice's name already listed counts once");
        s.VoiceNames["3"] = "Ana";
        s.VoiceGuesses = new() { ["4"] = new VoiceGuess { Name = "Bruno", Evidence = "x" } };
        Equal("Maria Silva, João Souza e mais 3", MeetingList.Who(s), "more than three names");
        Equal("Maria Silva, João Souza", MeetingList.Who(s, voices: false), "speaker recognition off: only the meeting app's list");

        var yesterday = Meeting015("b", noon.AddDays(-1).AddHours(5).AddMinutes(23), 45,
            Them015("1", 1), Them015("2", 1), Them015("3", 2), Them015("4", 2), Them015("5", 3), Them015("6", 3));
        Equal("17:47 · 45 min · 3 pessoas", MeetingList.Line(yesterday, Now015, zone: Brt015), "yesterday: the group says the day; voices told apart, nobody named");
        Equal("Ontem, 17:47 · 45 min · 3 pessoas", MeetingList.Line(yesterday, Now015, day: true, zone: Brt015), "yesterday on the Início");
        Equal("17:47 · 45 min", MeetingList.Line(yesterday, Now015, voices: false, zone: Brt015), "speaker recognition off: nobody counted");

        var older = Meeting015("c", new DateTimeOffset(2026, 11, 3, 9, 30, 0, TimeSpan.FromHours(-3)), 90, Them015("1", 1), Them015("2", 1));
        Equal("03/11, 09:30 · 1 h 30 min", MeetingList.Line(older, Now015, zone: Brt015), "before yesterday the date; over an hour; one voice tells nothing");
        Equal("2 h", MeetingList.Length(TimeSpan.FromMinutes(120)), "whole hours");
        Equal("1 min", MeetingList.Length(TimeSpan.FromSeconds(10)), "at least a minute");

        Equal(null, MeetingList.Company(s), "no preparation in use");
        Equal("Com Maria Silva, João Souza, Priya Nair, Ana e Bruno", MeetingList.With(s), "the detail's line names everyone");
        s.Prep = new SessionPrep { Id = "p1", Company = " Acme Pagamentos ", Role = "Backend" };
        Equal("Acme Pagamentos", MeetingList.Company(s), "the company of the preparation in use");
        Equal("Com Maria Silva, João Souza, Priya Nair, Ana e Bruno · preparação Acme Pagamentos", MeetingList.With(s), "names and preparation");
        Equal("Com 3 pessoas", MeetingList.With(yesterday), "only the voices");
        Equal(null, MeetingList.With(older), "nothing to say");
        older.Prep = new SessionPrep { Id = "p2", Company = "Globex" };
        Equal("Preparação Globex", MeetingList.With(older), "only the preparation");

        // The record keeps it, and an older one without it still reads.
        var back = System.Text.Json.JsonSerializer.Deserialize<Session>(System.Text.Json.JsonSerializer.Serialize(s))!;
        Equal("Acme Pagamentos", MeetingList.Company(back), "the preparation goes round the record");
        Equal(null, System.Text.Json.JsonSerializer.Deserialize<Session>("""{"id":"x","startedAt":"2026-11-27T12:00:00-03:00"}""")!.Prep, "an older record has none");
    }

    public static void TheStoreKeepsThePreparationOfTheMeeting()
    {
        var store = new SessionStore();
        var s = store.Begin();
        store.SetPrep(s.Id, new InterviewPrep { Id = "p1", Company = "Acme", Role = "Backend" });
        Equal("Acme", MeetingList.Company(store.Get(s.Id)!), "recorded");
        store.SetPrep(s.Id, new InterviewPrep { Id = "p2", Company = "Globex", Role = "" });
        Equal("Globex", store.Get(s.Id)!.Prep!.Company, "the one switched to during the call");
        Equal("p2", store.Get(s.Id)!.Prep!.Id, "and its id");
    }

    public static void TheFilterKeepsThePreparedInterviews()
    {
        var start = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(-3));
        var a = Meeting015("a", start, 10); a.Prep = new SessionPrep { Id = "p", Company = "Acme" };
        var b = Meeting015("b", start, 10);
        var c = Meeting015("c", start, 10); c.Prep = new SessionPrep { Id = "q", Company = "  " };
        static string Ids(IEnumerable<Session> list) => string.Join(",", list.Select(x => x.Id));
        Equal("a,b,c", Ids(MeetingList.Filter([a, b, c], MeetingList.All)), "Todas keeps them all, in order");
        Equal("a", Ids(MeetingList.Filter([a, b, c], MeetingList.Prepared)), "Entrevistas preparadas: only the ones with a company");
        Equal("", Ids(MeetingList.Filter([b], MeetingList.Prepared)), "none prepared");
        Equal("a,b,c", Ids(MeetingList.Filter([a, b, c], "outra coisa")), "an unknown filter shows them all");
        // A meeting opened from the Início or the call window needs the filter back to Todas.
        Check(!MeetingList.Shows(b, MeetingList.Prepared), "a meeting without preparation is hidden by the filter");
        Check(MeetingList.Shows(b, MeetingList.All), "and shows under Todas");
    }

    public static void TheMeetingKeepsTheQuestionsWithoutBase()
    {
        var s = Meeting015("g", new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(-3)), 40);
        s.Suggestions =
        [
            new() { T = 1085, Question = "Como você faria o rollback?", Answer = "Não tenho nas notas.", Outside = true },
            new() { T = 1100, Question = "como você faria  o rollback?", Answer = "De novo.", Outside = true },
            new() { T = 1200, Question = "Qual a sua stack?", Answer = "Node e Postgres.", Outside = false },
            new() { T = 1300, Question = "Já usou Kafka?", Outside = true, Problem = "Demorou mais de 8 s." },
            new() { T = 1400, Heard = "Have you used SQS?", Answer = "Não tenho nas notas.", Outside = true },
        ];
        var u = MeetingList.Unanswered(s);
        Equal("Como você faria o rollback?|Have you used SQS?", string.Join("|", u.Select(MeetingList.Asked)), "outside the profile, answered, once each");
        Equal(1085.0, u[0].T, "the first time it was asked");
        Equal(u.Count, FolderExportFormat.Gaps(s).Count, "the same questions as the vault's note");
        Equal(0, MeetingList.Unanswered(Meeting015("h", Now015, 5)).Count, "a meeting with no answers");
    }

    static List<Connections.Row> Rows015(params (string Title, Connections.State State)[] off)
    {
        string[] titles = ["Ouvir e traduzir", "Sugestões de resposta", "Base das respostas", "Som da chamada", "Seu microfone", "Voz traduzida", "Saída da voz", "Salvar no Obsidian"];
        return titles.Select((t, i) => new Connections.Row($"r{i}", t, off.FirstOrDefault(o => o.Title == t) is { Title: not null } o ? o.State : Connections.State.Ok, "detalhe", "ai")).ToList();
    }

    public static void TheHomeSaysWhereThingsStand()
    {
        var ok = Rows015();
        Equal("Pronto para a chamada", HomeState.Title(false, 0, ok), "all green");
        Equal("As 8 conexões estão em verde.", HomeState.Line(ok), "all green, the line");
        Equal("Pronto", HomeState.Status(ok), "all green, the menu's status");
        Equal(Connections.State.Ok, HomeState.Worst(ok), "green dot");
        Equal(0, HomeState.Attention(ok).Count, "nothing needs attention");

        var warn = Rows015(("Voz traduzida", Connections.State.Warn), ("Saída da voz", Connections.State.Warn));
        Equal("Pronto para a chamada", HomeState.Title(false, 0, warn), "warnings don't stop the call");
        Equal("6 de 8 conexões em verde. Os 2 avisos não impedem a chamada.", HomeState.Line(warn), "two warnings");
        Equal("Pronto · 2 avisos", HomeState.Status(warn), "two warnings, the menu");
        Equal(Connections.State.Warn, HomeState.Worst(warn), "amber dot");
        Equal("Voz traduzida,Saída da voz", string.Join(",", HomeState.Attention(warn).Select(r => r.Title)), "both need attention, in the page's order");

        var one = Rows015(("Salvar no Obsidian", Connections.State.Warn));
        Equal("7 de 8 conexões em verde. O aviso não impede a chamada.", HomeState.Line(one), "one warning");
        Equal("Pronto · 1 aviso", HomeState.Status(one), "one warning, the menu");

        var fail = Rows015(("Voz traduzida", Connections.State.Warn), ("Ouvir e traduzir", Connections.State.Fail));
        Equal("Falta configurar", HomeState.Title(false, 0, fail), "a red one");
        Equal("Ouvir e traduzir está em vermelho e impede a chamada.", HomeState.Line(fail), "one red");
        Equal("Falta configurar · 1 conexão", HomeState.Status(fail), "one red, the menu");
        Equal(Connections.State.Fail, HomeState.Worst(fail), "red dot");
        Equal("Ouvir e traduzir,Voz traduzida", string.Join(",", HomeState.Attention(fail).Select(r => r.Title)), "the red one first");

        var two = Rows015(("Ouvir e traduzir", Connections.State.Fail), ("Seu microfone", Connections.State.Fail));
        Equal("2 conexões em vermelho impedem a chamada: Ouvir e traduzir, Seu microfone.", HomeState.Line(two), "two red");
        Equal("Falta configurar · 2 conexões", HomeState.Status(two), "two red, the menu");

        Equal("Ouvindo agora", HomeState.Title(true, 0, fail), "listening wins");
        Equal("Ouvindo agora", HomeState.Title(true, 2, ok), "listening wins over the first steps too");
        Equal("Falta configurar", HomeState.Title(false, 2, ok), "first steps left");

        var prep = new InterviewPrep
        {
            Requirements = [new() { Fit = "forte" }, new() { Fit = "parcial" }, new() { Fit = "nenhuma" }],
            Questions = [new()], Gaps = [new(), new()],
        };
        Equal("3 requisitos, 2 com base · 1 pergunta · 2 lacunas", PrepText.Numbers(prep), "the preparation's card");
        Equal("3 requisitos, 2 com base|1 pergunta|2 lacunas", string.Join("|", PrepText.Tags(prep)), "the page's three tags");
        Equal("Forte|Parcial|Sem base|Sem base", string.Join("|", new[] { "forte", "parcial", "nenhuma", "outra" }.Select(PrepText.Fit)), "each requirement's base");

        // The company's summary comes as Markdown from the web search; the page shows it as text.
        Equal("• Empresa: Nubank, banco digital (nu.com)\n\n• Fundação: 2013 por David Vélez\nResumo",
            PrepText.Plain("- **Empresa:** Nubank, banco digital ([nu.com](https://nu.com/en/about?utm_source=openai))\n\n* **Fundação:** 2013 por __David Vélez__\n### Resumo"),
            "no bold marks, links as their text, bullets as dots, no heading marks");
        Equal("a [b] c", PrepText.Plain("a [b] c"), "brackets that are not a link stay");
    }

    public static void TheConnectionsComeInFourGroups()
    {
        var rows = Connections.Build(Ready005());
        var groups = Connections.Groups(rows);
        Equal("Para ouvir|Para responder|Para falar no outro idioma|Para guardar", string.Join("|", groups.Select(g => g.Title)), "the four groups, in the call's order");
        Equal("hear,call|suggest,base|mic,voice,out|export", string.Join("|", groups.Select(g => string.Join(",", g.Rows.Select(r => r.Id)))), "each row in its group");
        Equal(8, groups.Sum(g => g.Rows.Count), "none of the 8 lost");
        Equal(rows.Count, groups.SelectMany(g => g.Rows).Distinct().Count(), "none twice");

        var extra = rows.Append(new Connections.Row("new", "Algo novo", Connections.State.Warn, "x", "ai")).ToList();
        Equal("new", Connections.Groups(extra)[^1].Rows.Single().Id, "a row no group names still shows, at the end");
        Equal("Outras", Connections.Groups(extra)[^1].Title, "under Outras");

        Equal("base", rows.Single(r => r.Id == "base").Page, "the base is fixed on its own section now");
    }
}
