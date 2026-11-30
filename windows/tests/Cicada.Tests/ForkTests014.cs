// Tests for the Copiloto de Conversa fork's interview preparation (014): the company looked up before
// the call, the job's map to the user's notes, the likely questions, the gaps, and what the
// suggestion knows of it.
using System.Text.Json.Nodes;
using Cicada;

static partial class Tests
{
    const string Job014 = """
        Desenvolvedor Backend Pleno
        Requisitos:
        - Experiência com Node.js e TypeScript
        - Banco de dados PostgreSQL
        • Kubernetes em produção
        Diferencial: conhecimento de filas com RabbitMQ.
        """;

    static readonly VaultPiece Node014 = new("Clinix", "Stack", "Next.js, Node.js e TypeScript com Supabase e Postgres.");
    static readonly VaultPiece Pg014 = new("Clinix", "Banco", "Postgres com RLS, migrations e pg_cron.");
    static readonly VaultPiece Balancete014 = new("Balancete", "Stack", "Node.js, TypeScript e Postgres num SaaS próprio.");

    static IReadOnlyList<VaultPiece> Find014(string line) =>
        line.Contains("Node") ? [Node014, Balancete014] : line.Contains("PostgreSQL") ? [Pg014, Node014] : [];

    public static void TheJobsLinesAreLookedUpEach()
    {
        var lines = PrepWork.Lines(Job014);
        Check(lines.Contains("Experiência com Node.js e TypeScript"), "a bullet, without its dash");
        Check(lines.Contains("Kubernetes em produção"), "a bullet with a dot");
        Check(!lines.Contains("Requisitos:"), "a heading of one word is too short");
        var pieces = PrepWork.Pieces(Job014, Find014);
        Equal("Clinix›Stack,Clinix›Banco,Balancete›Stack", string.Join(",", pieces.Select(p => $"{p.Note}›{p.Heading}")), "each line's best first, then the second best, no repeats");
    }

    public static void TheCompanyIsReadWithItsSources()
    {
        var reply = JsonNode.Parse("""
            {"output": [
              {"type": "web_search_call", "id": "ws_1", "status": "completed", "action": {"type": "search", "sources": [
                {"type": "url", "url": "https://acme.example/about?msockid=1"}, {"type": "url", "url": "https://acme.example/about?msockid=2"}, {"type": "url", "url": "https://news.example/acme-raises?utm_source=openai"}, {"type": "url", "url": "javascript:alert(1)"}]}},
              {"type": "message", "role": "assistant", "content": [{"type": "output_text", "text": "- A Acme faz pagamentos para lojas.",
                "annotations": [{"type": "url_citation", "url": "https://news.example/acme-raises", "title": "Acme capta US$ 10 mi", "start_index": 0, "end_index": 10}]}]}
            ]}
            """);
        var found = CompanyResearch.Read(reply);
        Equal("- A Acme faz pagamentos para lojas.", found.Text, "the answer's text");
        Equal("https://news.example/acme-raises|Acme capta US$ 10 mi;https://acme.example/about|acme.example", string.Join(";", found.Sources.Select(s => $"{s.Url}|{s.Title}")), "cited first, then the others read, each once, only web links");
        Throws(() => CompanyResearch.Read(JsonNode.Parse("""{"output": []}""")), "nothing written: no summary");
        Check(CompanyResearch.Input("Acme", new string('x', 3000)).Length < 1600, "only the start of the job goes to the search");
    }

    static void Throws(Action a, string what)
    {
        try { a(); }
        catch (PrepException) { return; }
        throw new Exception(what);
    }

    const string Answer014 = """
        ```json
        {"cargo": "Desenvolvedor Backend Pleno",
         "requisitos": [
           {"requisito": "Node.js e TypeScript", "base": "Forte", "notas": ["Clinix › Stack", "Balancete", "Projeto Inventado"], "como": "Usa Node.js e TypeScript no Clinix e no Balancete."},
           {"requisito": "Kubernetes em produção", "base": "talvez", "notas": [], "como": ""}],
         "perguntas": [
           {"pergunta": "Como você modela um banco Postgres?", "rascunho": "No Clinix eu uso Postgres com RLS.", "notas": ["Clinix"]},
           {"pergunta": "Já operou Kubernetes?", "rascunho": "", "notas": []}],
         "lacunas": [{"tema": "Kubernetes", "estudar": "Subir um cluster local com kind e fazer deploy de uma API."}]}
        ```
        """;

    public static void ThePrepIsReadFromItsJson()
    {
        var p = new InterviewPrep { Company = "Acme" };
        Check(PrepWork.Fill(p, Answer014, ["Clinix", "Balancete"]), "read");
        Equal("Desenvolvedor Backend Pleno", p.Role, "the role");
        Equal("forte", p.Requirements[0].Fit, "the fit, in lower case");
        Equal("nenhuma", p.Requirements[1].Fit, "an unknown fit is none");
        Equal("Clinix,Balancete", string.Join(",", p.Requirements[0].Notes), "links only to notes it was given, without the heading");
        Equal("", p.Questions[1].Draft, "a question without base has no draft");
        Equal("Kubernetes", p.Gaps[0].Topic, "the gap");
        Check(!PrepWork.Fill(new InterviewPrep(), "não sei", []), "no JSON");
        Check(!PrepWork.Fill(new InterviewPrep(), """{"cargo": "x"}""", []), "nothing to prepare");
    }

    static InterviewPrep Made014()
    {
        var p = new InterviewPrep
        {
            Id = "20261127-150000", Company = "Acme | Pagamentos", CreatedAt = new DateTimeOffset(2026, 11, 27, 15, 0, 0, TimeSpan.FromHours(-3)),
            Job = "Desenvolvedor Backend\n- Node.js", CompanySummary = "- A Acme faz pagamentos.",
            Sources = [new PrepSource { Title = "Sobre [Acme]", Url = "https://acme.example/sobre (1)" }],
        };
        PrepWork.Fill(p, Answer014, ["Clinix", "Balancete"]);
        return p;
    }

    public static void ThePrepNoteHasEverything()
    {
        var md = PrepWork.Markdown(Made014()).Replace("\r\n", "\n");
        Check(md.StartsWith("# Preparação: Acme | Pagamentos · Desenvolvedor Backend Pleno\n"), "the title");
        Check(md.Contains("Revise antes da entrevista."), "drafts to review");
        Check(md.Contains("- [Sobre (Acme)](https://acme.example/sobre%20%281%29)"), "a source as a link that doesn't break");
        Check(md.Contains("| Node.js e TypeScript | forte | Usa Node.js e TypeScript no Clinix e no Balancete. [[Clinix]], [[Balancete]] |"), "the map with its links");
        Check(md.Contains("### 2. Já operou Kubernetes?\n\n_Sem base nas suas notas: veja Lacunas._"), "a question without base");
        Check(md.Contains("- **Kubernetes**: Subir um cluster local"), "the gap to study");
        Check(md.Contains("> Desenvolvedor Backend\n> - Node.js"), "the job as given");
        var none = PrepWork.Markdown(new InterviewPrep { Company = "Acme", CompanyProblem = "sem chave da OpenAI." });
        Check(none.Contains("Pesquisa não feita: sem chave da OpenAI."), "why the company wasn't looked up");
        Equal("2026-11-27 Acme Pagamentos.md", PrepWork.FileName(Made014()), "a file name Windows takes");
    }

    public static void TheSuggestionKnowsTheJobNotTheDrafts()
    {
        var p = Made014();
        var job = PrepWork.ForSuggestion(p);
        Check(job.Contains("Empresa: Acme | Pagamentos") && job.Contains("Cargo: Desenvolvedor Backend Pleno"), "the company and the role");
        Check(job.Contains("- Node.js e TypeScript (forte: Clinix, Balancete)") && job.Contains("- Kubernetes em produção (nenhuma)"), "each requirement and its notes");
        Check(!job.Contains("RLS") && !job.Contains("pagamentos."), "neither the drafts nor the company's summary");
        var line = new TranscriptLine { Id = "h1", Speaker = "them", Src = "What is your stack?", SrcLang = "en" };
        var (prefix, _) = SuggestPrompt.Build("perfil", [line], job: "Empresa: <Acme>");
        Check(prefix.Contains("<vaga>\nEmpresa: ‹Acme›\n</vaga>"), "in the prefix, as data");
        var (without, _) = SuggestPrompt.Build("perfil", [line]);
        Check(!without.Contains("<vaga>\n"), "no prepared interview: no block");
    }

    public static void APrepIsMadeStepByStep()
    {
        string? system = null, user = null;
        var steps = new List<string>();
        var maker = new PrepMaker(
            (_, input, _) => { Check(input.Contains("Empresa: Acme"), "the search gets the company"); return Task.FromResult(new CompanyFindings("- A Acme faz pagamentos.", [new PrepSource { Title = "Acme", Url = "https://acme.example" }])); },
            (s, u, _) => { system = s; user = u; return Task.FromResult(Answer014); },
            () => "Alberto, dev full stack.",
            Find014);
        var p = maker.Make(" Acme ", Job014, new DateTimeOffset(2026, 11, 27, 15, 0, 0, TimeSpan.Zero), steps.Add).GetAwaiter().GetResult();
        Equal("20261127-150000", p.Id, "named by when");
        Equal("Acme", p.Company, "trimmed");
        Equal(1, p.Sources.Count, "the sources kept");
        Equal(3, steps.Count, "search, notes, writing");
        Check(system!.Contains("<perfil>\nAlberto, dev full stack.\n</perfil>"), "the profile in the system message");
        Check(user!.Contains("<empresa>\nAcme\n\n- A Acme faz pagamentos.\n</empresa>") && user.Contains("### Clinix › Stack"), "the company and the notes in the user's");
        Equal("Clinix,Balancete", string.Join(",", p.NotesUsed), "the notes it came from");

        var offline = new PrepMaker((_, _, _) => throw new LingException(LingException.Kind.Network), (_, _, _) => Task.FromResult(Answer014), () => "perfil", Find014);
        var q = offline.Make("Acme", Job014, DateTimeOffset.Now).GetAwaiter().GetResult();
        Equal("sem conexão.", q.CompanyProblem, "no search: the rest is still prepared");
        Equal("", q.CompanySummary, "no summary");

        var noSearch = new PrepMaker(null, (_, _, _) => Task.FromResult(Answer014), () => "perfil", Find014);
        Check(noSearch.Make("Acme", Job014, DateTimeOffset.Now).GetAwaiter().GetResult().CompanyProblem!.Contains("OpenAI"), "no service that searches");

        ThrowsAsync(() => maker.Make("", Job014, DateTimeOffset.Now), "no company");
        ThrowsAsync(() => maker.Make("Acme", "curta", DateTimeOffset.Now), "no job's text");
        ThrowsAsync(() => new PrepMaker(null, (_, _, _) => Task.FromResult("{}"), () => null, _ => []).Make("Acme", Job014, DateTimeOffset.Now), "no base at all");
        ThrowsAsync(() => new PrepMaker(null, (_, _, _) => Task.FromResult("não"), () => "perfil", Find014).Make("Acme", Job014, DateTimeOffset.Now), "an answer it can't read");
    }

    static void ThrowsAsync(Func<Task> a, string what)
    {
        try { a().GetAwaiter().GetResult(); }
        catch (PrepException) { return; }
        throw new Exception(what);
    }

    public static void PrepsAreKeptAndWritten()
    {
        var p = Made014();
        PrepStore.Save(p);
        Equal("Desenvolvedor Backend Pleno", PrepStore.Load(p.Id)?.Role, "kept");
        Equal(null, PrepStore.Load("..\\settings"), "only its own files");
        Check(PrepStore.All().Any(x => x.Id == p.Id), "listed");
        var folder = Path.Combine(Paths.Root, "Cofre", "Preparação");
        var first = PrepStore.WriteNote(p, folder);
        var other = PrepStore.WriteNote(new InterviewPrep { Company = p.Company, CreatedAt = p.CreatedAt, Id = "outro" }, folder);
        Equal("2026-11-27 Acme Pagamentos.md", Path.GetFileName(first), "the note");
        Equal("2026-11-27 Acme Pagamentos (2).md", Path.GetFileName(other), "another one the same day doesn't overwrite it");
        p.Note = first;
        Equal(first, PrepStore.WriteNote(p, folder), "written again in its own file");
    }
}
