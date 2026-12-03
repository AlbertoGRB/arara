// Tests for the Arara fork's 027: the job's roadmap in the call window and its topic found on the
// PC, the call window's place and size, continuous interpretation, and the short answer in the
// call's language. The facts rule is the same in every style: only the profile and the notes.
using Arara;

static partial class Tests
{
    static InterviewPrep Prep027() => new()
    {
        Id = "20261203-100000", Company = "Acme", Role = "Desenvolvedora backend",
        CompanySummary = "- **Acme** faz [pagamentos](https://acme.example) para lojas.",
        Requirements =
        [
            new() { Text = "Experiência com Kubernetes em produção", Fit = "parcial", How = "Docker no Railway, sem cluster próprio.", Notes = ["Infra"] },
            new() { Text = "  " },
            new() { Text = "Postgres", Fit = "forte", How = "Supabase com 40 tabelas." },
        ],
        Questions = [new() { Question = "Fale de um projeto com filas e mensageria.", Draft = "No app de agenda usei filas para os lembretes.", Notes = ["Agenda"] }],
        Gaps = [new() { Topic = "Observabilidade com Grafana", Study = "Painéis e alertas." }],
    };

    public static void TheRoadmapListsThePrepInOrder()
    {
        var road = PrepWork.Roadmap(Prep027());
        Equal("Experiência com Kubernetes em produção|Postgres|Fale de um projeto com filas e mensageria.|Observabilidade com Grafana|Sobre Acme",
            string.Join("|", road.Select(t => t.Title)), "requirements, questions, gaps, then the company; blank ones left out");
        Equal("Requisito · Parcial", road[0].Kind, "the requirement says its base");
        Equal("Docker no Railway, sem cluster próprio.", road[0].Detail, "and how the notes meet it");
        Equal("Infra", string.Join(",", road[0].Notes), "with its notes");
        Equal("Pergunta provável|No app de agenda usei filas para os lembretes.", $"{road[2].Kind}|{road[2].Detail}", "a question keeps its draft");
        Equal("Lacuna|Painéis e alertas.", $"{road[3].Kind}|{road[3].Detail}", "a gap says what to study");
        Equal("Empresa|• Acme faz pagamentos para lojas.", $"{road[4].Kind}|{road[4].Detail}", "the company's summary as plain text");
        Equal(0, PrepWork.Roadmap(new InterviewPrep { Company = "Vazia" }).Count, "an empty prep has no roadmap");
    }

    public static void TheTopicIsFoundByTheQuestionsWords()
    {
        var road = PrepWork.Roadmap(Prep027());
        Equal(0, PrepWork.Focus(road, "Have you run Kubernetes in production?", "Você já rodou Kubernetes em produção?"), "the requirement the question is about");
        Equal(2, PrepWork.Focus(road, "Tell me about a project with queues", "Fale de um projeto com filas."), "a likely question, by its Portuguese");
        Equal(1, PrepWork.Focus(road, "How do you model data in Postgres?", null), "a one-word topic, by its word");
        Equal(4, PrepWork.Focus(road, "Why do you want to work at Acme?", "Por que você quer trabalhar na Acme?"), "the company");
        Equal(-1, PrepWork.Focus(road, "What are your salary expectations?", "Qual é a sua pretensão salarial?"), "nothing in common: no topic");
        Equal(1, PrepWork.Focus(road, "Do you run Postgres in production?", "Você roda Postgres em produção?"), "one word each: the topic it covers most");
        Equal(-1, PrepWork.Focus(road, "Tell me about your experience", "Fale da sua experiência"), "the words every question has say nothing");
        Equal(-1, PrepWork.Focus(road, null, " "), "nothing asked");
        Equal(-1, PrepWork.Focus([], "Kubernetes?"), "no roadmap");
    }

    public static void TheCallWindowGoesWhereItIsAsked()
    {
        const double shadow = 12;
        var right = CallWindowLayout.Place(0, 0, 1920, 1040, "right", 480, shadow);
        Equal(480 + 2 * shadow, right.Width, "the width chosen, with the shadow's room");
        Equal(1920 - right.Width - 16 + shadow, right.Left, "along the right edge, as before");
        Equal(16 - shadow, right.Top, "at the top");
        Equal(900 + 2 * shadow, right.Height, "as tall as before");
        var left = CallWindowLayout.Place(100, 0, 1920, 1040, "left", 560, shadow);
        Equal(100 + 16 - shadow, left.Left, "along the left edge of the work area");
        Equal(560 + 2 * shadow, left.Width, "wider");
        Equal(CallWindowLayout.MaxWidth + 2 * shadow, CallWindowLayout.Place(0, 0, 1920, 1040, "right", 2000, shadow).Width, "never wider than the most");
        Equal(CallWindowLayout.MinWidth + 2 * shadow, CallWindowLayout.Place(0, 0, 1920, 1040, "right", 10, shadow).Width, "never narrower than the least");
        Equal(700 - 32 + 2 * shadow, CallWindowLayout.Place(0, 0, 1366, 700, "right", 480, shadow).Height, "a short screen: the window fits it");
        Equal("right|480|16|short|pt|True", $"{new AppSettings().CallSide}|{new AppSettings().CallWidth}|{new AppSettings().AnswerSize}|{new AppSettings().AnswerLength}|{new AppSettings().AnswerLanguage}|{new AppSettings().Continuous}", "the defaults");
    }

    public static void ALongTurnIsARequest()
    {
        foreach (var t in new[] { "I'd love to hear about the project you are most proud of.", "Queremos entender como você organiza o trabalho com o time de produto.", "What is your stack?" })
            Check(TurnEnd.LooksLikeRequest(t), $"a request: «{t}»");
        foreach (var t in new[] { "ok", "Right, makes sense.", "Take your time.", "Thanks a lot for that.", "", "  " })
            Check(!TurnEnd.LooksLikeRequest(t), $"not a request: «{t}»");
        Check(!TurnEnd.LooksLikeRequest("Great, thanks. Take your time."), "a courtesy closing a short turn");
    }

    public static async Task ContinuousInterpretationAnswersALongTurnOnceItStops()
    {
        int asks = 0;
        double t = 0;
        var on = true;
        var e = new SuggestEngine((_, _, _) => { asks++; return Task.FromResult(Answer); }, () => "perfil", now: () => t) { Continuous = () => on };
        e.Heard(Them("h1-0", "So we are a small team building payments for stores"));
        e.Tick();
        Equal(0, asks, "not while the turn may still grow");
        t = 1.0; e.Heard(Them("h1-0", "So we are a small team building payments for stores, and I'd love to hear how you work with product"));
        t = 1.8; e.Tick();
        Equal(0, asks, "the turn grew: the wait starts again");
        t = 2.2;
        Equal(SuggestEngine.State.Ready, await Settled(e, e.Tick), "once it stopped growing");
        Equal(1, asks, "asked once");

        on = false; asks = 0; t = 10;
        e.Heard(Them("h2-0", "We also have a design system shared with the mobile team"));
        t = 15; e.Tick();
        Equal(0, asks, "off: a statement waits for the user, as before");
        e.Heard(Them("h3-0", "ok"));
        t = 20; e.Tick();
        Equal(0, asks, "a short reply never fires");
    }

    public static async Task ContinuousInterpretationDropsTheOlderAnswer()
    {
        var first = new TaskCompletionSource<string>();
        int asks = 0;
        double t = 0;
        var e = new SuggestEngine((_, _, _) => ++asks == 1 ? first.Task : Task.FromResult(Answer), () => "perfil", now: () => t) { Continuous = () => true };
        e.Heard(Them("h1-0", "So we are a small team building payments for stores"));
        t = 1.2; e.Tick();
        Equal(1, asks, "the first part was sent");
        Equal(SuggestEngine.State.Ready, await Settled(e, () => { t = 2; e.Heard(Them("h1-0", "So we are a small team building payments for stores. What would you change in our onboarding?")); }), "the question was sent at once");
        Equal(2, asks, "asked again");
        first.SetResult("{\"pergunta\":\"Velha\",\"resposta\":\"A resposta velha.\",\"foraDoPerfil\":false}");
        await Task.Delay(50);
        Equal("Uso C# e .NET, Next.js e Supabase.", e.Current!.Answer, "the older answer, late, is dropped");
    }

    public static void TheRulesFollowTheStyleAndKeepTheFacts()
    {
        var full = SuggestPrompt.RulesFor(new AnswerStyle(), "en");
        Equal(SuggestPrompt.Rules, full, "the default is spec 008's, word for word");
        var brief = SuggestPrompt.RulesFor(new AnswerStyle(AnswerStyle.Short, AnswerStyle.Pt), "en");
        Check(brief.Contains("de 2 a 3 frases") && brief.Contains("em português do Brasil, em primeira pessoa"), "short, in Portuguese");
        var call = SuggestPrompt.RulesFor(new AnswerStyle(AnswerStyle.Short, AnswerStyle.Call), "en");
        Check(call.Contains("em inglês, o idioma em que a pergunta foi feita") && !call.Contains("respostaPt"), "in the call's language");
        var both = SuggestPrompt.RulesFor(new AnswerStyle(AnswerStyle.Full, AnswerStyle.Both), "es");
        Check(both.Contains("em espanhol") && both.Contains("\"respostaPt\"") && both.Contains("de 4 a 6 frases"), "both: the call's language and the Portuguese");
        Equal(SuggestPrompt.RulesFor(new AnswerStyle(AnswerStyle.Short, AnswerStyle.Pt), "pt"), SuggestPrompt.RulesFor(new AnswerStyle(AnswerStyle.Short, AnswerStyle.Both), "pt"), "a call in Portuguese: Portuguese only");
        Equal(SuggestPrompt.RulesFor(new AnswerStyle(AnswerStyle.Short, AnswerStyle.Pt), null), SuggestPrompt.RulesFor(new AnswerStyle(AnswerStyle.Short, AnswerStyle.Call), null), "no language heard: Portuguese");
        foreach (var r in new[] { full, brief, call, both })
        {
            Check(r.Contains("Use só fatos que estão em <perfil> e em <notas>"), "only the user's facts, in every style");
            Check(r.Contains("Não explique como a tecnologia funciona nem dê passos técnicos"), "no technical solving, in every style");
            Check(r.Contains("\"foraDoPerfil\": true"), "the outside-the-profile mark stays");
        }
    }

    public static async Task TheAnswerComesInTheCallsLanguageWithThePortuguese()
    {
        const string reply = "{\"pergunta\":\"Qual é a sua stack?\",\"resposta\":\"I use C# and Supabase.\",\"respostaPt\":\"Uso C# e Supabase.\",\"foraDoPerfil\":false}";
        string? prefix = null;
        var style = new AnswerStyle(AnswerStyle.Short, AnswerStyle.Both);
        var e = new SuggestEngine((p, _, _) => { prefix = p; return Task.FromResult(reply); }, () => "perfil") { Style = () => style };
        Equal(SuggestEngine.State.Ready, await Settled(e, () => e.Heard(Them("h1-0", "What is your stack?"))), "ready");
        Check(prefix!.Contains("em inglês") && prefix.Contains("de 2 a 3 frases"), "the style went in the rules");
        Equal("I use C# and Supabase.|Uso C# e Supabase.|What is your stack?", $"{e.Current!.Answer}|{e.Current.AnswerPt}|{e.Current.Heard}", "the answer, its Portuguese and the question as heard");
        style = new AnswerStyle(AnswerStyle.Short, AnswerStyle.Call);
        Equal(SuggestEngine.State.Ready, await Settled(e, e.SuggestNow), "again");
        Equal<string?>(null, e.Current!.AnswerPt, "no Portuguese asked for: none kept");
    }
}
