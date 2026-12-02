// Tests for the Arara fork's training (025): the questions read in another language, the answer
// heard in pieces, the feedback from the user's facts only, and the note it leaves.
using Arara;

static partial class Tests
{
    static InterviewPrep Prep025() => new()
    {
        Id = "20261202-090000", Company = "Acme", Role = "Desenvolvedor backend",
        Requirements = [new() { Text = "Experiência com Postgres" }, new() { Text = "Deploy em nuvem <cloud>" }],
        Questions = [new() { Question = "Fale de um projeto com Postgres." }, new() { Question = "  " }, new() { Question = "Como você faz deploy?" }, new() { Question = "Por que a Acme?" }],
    };

    public static void TheQuestionsAreReadInTheTrainingsLanguage()
    {
        var p = Prep025();
        Equal(3, TrainingWork.Pick(p, null).Count, "every question that has text");
        Equal("Fale de um projeto com Postgres.|Como você faz deploy?", string.Join("|", TrainingWork.Pick(p, 2).Select(q => q.Question)), "the first ones when fewer are asked for");
        var (system, user) = TrainingWork.TranslatePrompt(["Fale de um projeto.", "Por que a Acme?"], "en");
        Check(system.Contains("English") && user == "1. Fale de um projeto.\n2. Por que a Acme?", "the language by name, the questions numbered");
        Equal("Tell me about a project.|Why Acme?", string.Join("|", TrainingWork.Translated("```json\n{\"perguntas\": [\"Tell me about a project.\", \"Why Acme?\"]}\n```", 2)!), "one for each");
        Equal<List<string>?>(null, TrainingWork.Translated("{\"perguntas\": [\"Only one\"]}", 2), "fewer than asked: none");
        Equal<List<string>?>(null, TrainingWork.Translated("not json", 2), "unreadable: none");
    }

    public static void TheFeedbackComesFromTheUsersFactsOnly()
    {
        var a = new TrainingAnswer { Question = "Fale de um projeto com Postgres.", Said = "I built the scheduling app on Supabase.", SaidPt = "Eu fiz o app de agenda no Supabase." };
        var (system, user) = TrainingWork.FeedbackPrompt(Prep025(), a, "### agenda › Banco\nPostgres no Supabase, 40 tabelas.");
        Check(system.Contains("\"cobriu\"") && system.Contains("nunca sugira dizer uma experiência"), "the rules: requirements shown, facts left out, nothing made up");
        Check(user.Contains("- Deploy em nuvem ‹cloud›") && !user.Contains("<cloud>"), "the requirements can't open a block of their own");
        Check(user.Contains("40 tabelas") && user.Contains("I built the scheduling app") && user.Contains("(em português: Eu fiz o app"), "the notes, and what was said as heard and in Portuguese");

        var notes = "### agenda › Banco\nPostgres no Supabase, 40 tabelas.";
        Check(TrainingWork.Fill(a, "{\"cobriu\": [\"Experiência com Postgres\", \"\", \"Experiência com Postgres\"], \"faltou\": [\"40 tabelas\"], \"comentario\": \"Diga o número.\"}", notes), "read");
        Equal("Experiência com Postgres|40 tabelas|Diga o número.", $"{string.Join(",", a.Covered)}|{string.Join(",", a.Missed)}|{a.Comment}", "without blanks or repeats");
        Check(!TrainingWork.Fill(new TrainingAnswer(), "{\"outra\": 1}", notes) && !TrainingWork.Fill(new TrainingAnswer(), "no", notes), "nothing in it: not read");
    }

    public static void WhatWasLeftOutIsOnlyWhatTheNotesSay()
    {
        // As the end-to-end test saw it: the job's requirements came back as "left out of your notes".
        var notes = "### experiencia › Loja Bairro\nLoja virtual para comércio local. Next.js e Stripe. Cuidou do checkout e dos testes ponta a ponta.\n" +
                    "### agenda-facil\nProjeto de que mais se orgulha: começou sozinha, chegou a 40 clínicas.";
        var a = new TrainingAnswer();
        Check(TrainingWork.Fill(a, "{\"faltou\": [\"testes ponta a ponta na Loja Bairro\", \"experiência com times pequenos\", \"eng inglês avançado\", \"TypeScript\", \"chegou a 40 clínicas\", \"checkout com Stripe\"], \"comentario\": \"x\"}", notes), "read");
        Equal("testes ponta a ponta na Loja Bairro|chegou a 40 clínicas|checkout com Stripe", string.Join("|", a.Missed), "only the facts the notes back, in order");
        Check(TrainingWork.Rules.Contains("nunca entra em \"faltou\""), "the rules say a requirement is not the user's fact");
        var none = new TrainingAnswer();
        TrainingWork.Fill(none, "{\"faltou\": [\"Kubernetes\"], \"comentario\": \"x\"}", "");
        Equal(0, none.Missed.Count, "no notes, nothing left out of them");
    }

    public static void AnAnswerIsHeardInPiecesCutAtAPause()
    {
        const int rate = 16000;
        // 50 s of a steady tone with a silent tenth of a second at 16 s and at 33 s.
        var pcm = new short[rate * 50];
        for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)(i % 2 == 0 ? 3000 : -3000);
        foreach (var at in new[] { 16.0, 33.0 }) Array.Clear(pcm, (int)(at * rate), rate / 10);
        var pieces = TrainingWork.Pieces(pcm, rate);
        Check(pieces.All(p => p.Length <= rate * TrainingWork.Piece), "none longer than a piece");
        Equal(pcm.Length, pieces.Sum(p => p.Length), "nothing lost");
        Check(Math.Abs(pieces[0].Length - 16.05 * rate) < rate / 10, $"cut in the pause: {pieces[0].Length / (double)rate:F2} s");
        Equal(1, TrainingWork.Pieces(new short[rate * 5], rate).Count, "a short answer is one piece");
        Equal(0, TrainingWork.Pieces([], rate).Count, "nothing said, nothing to hear");
    }

    public static void TheTrainingsNoteSaysEachAnswer()
    {
        Equal("0:42|2:05", $"{TrainingWork.Clock(42)}|{TrainingWork.Clock(125)}", "minutes and seconds");
        Equal("curta|boa duração|longa", $"{TrainingWork.Pace(20)}|{TrainingWork.Pace(90)}|{TrainingWork.Pace(150)}", "an answer's length for an interview");
        var run = new TrainingRun
        {
            Company = "Acme/Brasil", Role = "Backend", Language = "en", StartedAt = new DateTimeOffset(2026, 12, 2, 12, 30, 0, TimeSpan.Zero),
            Answers =
            [
                new() { Question = "Fale de um projeto.", Asked = "Tell me about a project.", Said = "I built it.", SaidPt = "Eu fiz.", Seconds = 65, Covered = ["Postgres"], Missed = ["40 tabelas"], Comment = "Diga o número." },
                new() { Question = "Por que a Acme?", Asked = "Why Acme?" },
                new() { Question = "Como faz deploy?", Asked = "How do you deploy?", Said = "With Railway.", Seconds = 12, Problem = "o serviço de IA não respondeu." },
            ],
        };
        var md = TrainingWork.Markdown(run);
        Check(md.StartsWith("# Treino: Acme/Brasil · Backend\n"), "the title");
        Check(md.Contains("em inglês · 2 respostas · 1:17 falando"), "the language, how many and the time talking");
        Check(md.Contains("_Tell me about a project._") && md.Contains("> I built it.") && md.Contains("> _Eu fiz._"), "the question as asked and what was said");
        Check(md.Contains("**Tempo:** 1:05 (boa duração)") && md.Contains("**Cobriu:** Postgres") && md.Contains("**Ficou de fora (das suas notas):** 40 tabelas"), "the feedback");
        Check(md.Contains("## 2. Por que a Acme?\n\n_Why Acme?_\n\nPulada.") && md.Contains("Sem retorno: o serviço de IA não respondeu."), "a skipped one and one without feedback");
        Check(!TrainingWork.FileName(run).Contains('/') && TrainingWork.FileName(run).EndsWith("Treino Acme Brasil.md"), "a name a file can have");

        var folder = Path.Combine(Path.GetTempPath(), "arara-025-" + Guid.NewGuid().ToString("N"));
        try
        {
            var first = TrainingWork.WriteNote(run, folder);
            var second = TrainingWork.WriteNote(run, folder);
            Check(first != second && second.EndsWith("(2).md") && File.ReadAllText(first) == md, "a second training the same minute doesn't write over the first");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
