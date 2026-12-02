// Tests for the Arara fork's study list (023): the questions every call left without base, the
// note the user answers in, and the answers going into the base.
using Arara;

static partial class Tests
{
    static Session Session023(string id, DateTimeOffset at, params (string Question, double T, bool Outside)[] asked) => new()
    {
        Id = id, StartedAt = at,
        Suggestions = [.. asked.Select(a => new SuggestionRecord { Question = a.Question, T = a.T, Outside = a.Outside, Answer = "Não tenho isso nas notas." })],
    };

    public static void TheSameQuestionCountsOnceAcrossMeetings()
    {
        Equal("voce ja usou kubernetes em producao", Study.Key("  Você já usou   Kubernetes em produção? "), "no case, accents, punctuation or extra spaces");
        var day = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var items = Study.Items([
            Session023("a", day, ("Você já usou Kubernetes em produção?", 30, true), ("Fale de você", 10, false)),
            Session023("b", day.AddDays(1), ("você já usou kubernetes em produção", 90, true), ("Qual o seu salário esperado?", 120, true)),
            Session023("c", day.AddDays(2), ("Qual a sua experiência com Go?", 5, true)),
        ]);
        Equal(3, items.Count, "the answer from the profile is not a question to study");
        Equal("você já usou kubernetes em produção|2|b|90", $"{items[0].Question}|{items[0].Times}|{items[0].SessionId}|{items[0].T}", "the most asked first, as it was last put");
        Equal("Qual a sua experiência com Go?", items[1].Question, "then the newest");
        Equal(0, Study.Items([Session023("live", day, ("Pergunta?", 1, true))], skip: "live").Count, "the meeting being heard is left out");
    }

    public static void TheQuestionIsKeptInPortuguese()
    {
        const string heard = "Great. And have you ever used Kubernetes in production? How did you deploy it?";
        const string pt = "Ótimo. E você já usou Kubernetes em produção? Como fez o deploy?";
        Equal(pt, SuggestPrompt.QuestionInPortuguese("And have you ever used Kubernetes in production?", heard, "en", pt), "copied as heard: the line's translation");
        Equal("Você já usou Kubernetes em produção?", SuggestPrompt.QuestionInPortuguese("Você já usou Kubernetes em produção?", heard, "en", pt), "already in Portuguese: kept");
        Equal("Você já usou React, Node.js e PostgreSQL?", SuggestPrompt.QuestionInPortuguese("Você já usou React, Node.js e PostgreSQL?", "Have you used React, Node.js and PostgreSQL?", "en", "Você usou React, Node.js e PostgreSQL?"), "the tools' names alone are no sign of a copy");
        Equal(pt, SuggestPrompt.QuestionInPortuguese("", heard, "en", pt), "none from the model: the translation");
        Equal("And have you ever used Kubernetes in production?", SuggestPrompt.QuestionInPortuguese("And have you ever used Kubernetes in production?", heard, "en", null), "no translation: as it came");
        Equal("Você usou Kubernetes?", SuggestPrompt.QuestionInPortuguese("Você usou Kubernetes?", "Você usou Kubernetes? Conta aí.", "pt", "Você usou Kubernetes? Conta aí."), "heard in Portuguese: the model's");
        Check(SuggestPrompt.Rules.Contains("Nunca copie a pergunta no idioma em que foi dita"), "the rules ask for it");
    }

    public static async Task TheEngineKeepsTheQuestionInPortuguese()
    {
        const string copied = "{\"pergunta\":\"Have you used Kubernetes in production?\",\"resposta\":\"Não usei Kubernetes em produção.\",\"foraDoPerfil\":true}";
        var e = new SuggestEngine((_, _, _) => Task.FromResult(copied), () => "perfil") { CallId = () => "c" };
        var (_, r) = await Kept009(e, () => e.Heard(Kubernetes009()));
        Equal("Você já usou Kubernetes em produção?", r.Question, "the record has the translation");
        Equal("Você já usou Kubernetes em produção?", e.Current!.QuestionPt, "and so does the call window");
    }

    public static void TheSameQuestionInAnotherLanguageOrWordsCountsOnce()
    {
        var day = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        // As the end-to-end test saw it: a record from before the check kept the model's English.
        var old = new Session
        {
            Id = "old", StartedAt = day,
            Lines = [new() { Id = "h1-0", Src = "And have you ever used Kubernetes in production?", SrcLang = "en", Dst = "E você já usou Kubernetes em produção?", DstLang = "pt", T = 40 }],
            Suggestions = [new() { Question = "And have you ever used Kubernetes in production?", Heard = "And have you ever used Kubernetes in production?", Line = "h1-0", T = 40, Outside = true, Answer = "Não usei." }],
        };
        var later = Session023("new", day.AddDays(1), ("Você já usou Kubernetes em produção? Como fez o deploy?", 30, true), ("Você já rodou Kubernetes em produção?", 80, true));
        var items = Study.Items([old, later]);
        Equal(1, items.Count, "one question, in either language and wording");
        Equal("Você já usou Kubernetes em produção? Como fez o deploy?|2|new|30", $"{items[0].Question}|{items[0].Times}|{items[0].SessionId}|{items[0].T}", "once per meeting, shown as last put");
        Equal("E você já usou Kubernetes em produção?|And have you ever used Kubernetes in production?|Você já rodou Kubernetes em produção?", string.Join("|", items[0].Also), "the other ways it was put");

        var apart = Study.Items([
            Session023("a", day, ("Você já usou Kubernetes em produção?", 1, true)),
            Session023("b", day, ("Você já usou Docker em produção?", 1, true)),
            Session023("c", day, ("Por que a Acme?", 1, true)),
            Session023("d", day, ("Por que você saiu da Acme?", 1, true)),
        ]);
        Equal(4, apart.Count, "another tool, or one word in common, is another question");

        var answers = Path.Combine(Path.GetTempPath(), "arara-023-" + Guid.NewGuid().ToString("N"));
        try
        {
            Study.Save(answers, "And have you ever used Kubernetes in production?", "Usei no Clinix.");
            Equal("Usei no Clinix.", Study.Read(answers, items[0]), "an answer written under the old words still shows");
            var file = Study.Save(answers, items[0], "Usei no Clinix, com Helm.")!;
            Equal("And have you ever used Kubernetes in production.md", Path.GetFileName(file), "and is saved in the same note");
            Check(File.ReadAllText(file).StartsWith("# Você já usou Kubernetes em produção? Como fez o deploy?\n\nUsei no Clinix, com Helm."), "with the question as it is shown now");
            Equal(1, Directory.GetFiles(answers).Length, "no second note");
        }
        finally { try { Directory.Delete(answers, true); } catch (IOException) { } }
    }

    public static void TheAnswersNoteIsNamedFromTheQuestion()
    {
        Equal("O que é CI CD na sua empresa", Study.FileName("O que é CI/CD na sua empresa?"), "no character a file or a link can't hold");
        Equal("Pergunta", Study.FileName("???"), "a name when nothing is left");
        var longName = Study.FileName(string.Join(' ', Enumerable.Repeat("palavra", 30)));
        Check(longName.Length <= 80 && !longName.EndsWith(' '), "at most 80 characters, cut at a space");
    }

    public static void OnlyTheUsersWordsCountAsAnAnswer()
    {
        var empty = Study.Note("Você já usou Kubernetes?", "  ");
        Equal("# Você já usou Kubernetes?\n\n", empty, "the question is the title");
        Check(!Study.HasAnswer(empty), "the note with only the question has no answer");
        Check(!Study.HasAnswer("---\ntags: [x]\n---\n# Título\n\n<!-- nada -->\n"), "front matter, headings and comments are not an answer");
        Check(Study.HasAnswer(empty + "Usei no Clinix, com deploy pelo GitHub Actions.\n"), "a line of the user's is");
        Equal(0, VaultBase.Pieces("Você já usou Kubernetes", empty).Count, "the empty note gives the base nothing");
    }

    public static void TheAnswerIsTypedInTheAppAndSavedToObsidian()
    {
        var answers = Path.Combine(Path.GetTempPath(), "arara-023-" + Guid.NewGuid().ToString("N"), Study.Folder);
        const string q = "Você já usou Kubernetes?";
        try
        {
            Equal(null, Study.Save(answers, q, " \r\n "), "an empty answer makes no note");
            Check(!Directory.Exists(answers), "nor the folder");
            Equal("", Study.Read(answers, q), "no note, no answer");

            var file = Study.Save(answers, q, "Usei no Clinix,\r\ncom deploy pelo GitHub Actions.\r\n")!;
            Equal("# Você já usou Kubernetes?\n\nUsei no Clinix,\ncom deploy pelo GitHub Actions.\n", File.ReadAllText(file), "the question as the title, then the answer as typed");
            Equal("Usei no Clinix,\ncom deploy pelo GitHub Actions.", Study.Read(answers, q), "read back without the title, to edit in the app");

            File.WriteAllText(file, "---\ntags: [estudo]\n---\n" + File.ReadAllText(file) + "\nVer também [[Clinix]].\n");
            Equal("Usei no Clinix,\ncom deploy pelo GitHub Actions.\n\nVer também [[Clinix]].", Study.Read(answers, q), "what was added in Obsidian comes back into the box");
            Study.Save(answers, q, "Usei no Clinix em produção.");
            Equal("---\ntags: [estudo]\n---\n# Você já usou Kubernetes?\n\nUsei no Clinix em produção.\n", File.ReadAllText(file), "saving again keeps the front matter and replaces the answer");

            var old = "# Você já usou Kubernetes?\n\n%% Escreva embaixo a sua resposta verdadeira, só com fatos seus. O que estiver escrito aqui entra na base das sugestões; este comentário não. %%\n\n";
            Equal("", Study.Answer(old), "the first notes' hint is not shown as an answer");
            Equal("Usei no Clinix.", Study.Answer(old + "Usei no Clinix.\n"), "only the words under it");
        }
        finally { try { Directory.Delete(Path.GetDirectoryName(answers)!, true); } catch (IOException) { } }
    }

    public static void TheAnswersFolderIsReadThoughTheExportFolderIsNot()
    {
        var root = Path.Combine(Path.GetTempPath(), "arara-023-" + Guid.NewGuid().ToString("N"));
        try
        {
            var export = Path.Combine(root, "Arara");
            var answers = Path.Combine(export, Study.Folder);
            Directory.CreateDirectory(Path.Combine(root, "memory"));
            File.WriteAllText(Path.Combine(root, "memory", "perfil.md"), "# Perfil\n\nDesenvolvedor full stack.\n");
            Directory.CreateDirectory(export);
            File.WriteAllText(Path.Combine(export, "Reunião.md"), "# Reunião\n\nO que a IA respondeu.\n");
            Study.Save(answers, "Você já usou Kubernetes?", "Usei no Clinix.");

            var names = VaultBase.NoteFiles(new VaultSource(root, ["memory", "Arara"], [], export, answers)).Select(Path.GetFileNameWithoutExtension).ToList();
            Equal("perfil,Você já usou Kubernetes", string.Join(",", names), "the answers go in; the meetings' notes don't, even with their folder chosen");
            Equal("perfil", string.Join(",", VaultBase.NoteFiles(new VaultSource(root, ["memory"], [], export)).Select(Path.GetFileNameWithoutExtension)), "no answers folder, nothing more");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }
}
