// Tests for the Copiloto de Conversa fork's record in the vault (spec 009): every answer stays with
// the call it was asked in, its file has them, and the questions the base didn't cover go to one
// note, added at its end and never rewritten.
using System.Text.RegularExpressions;
using Cicada;

static partial class Tests
{
    const string Outside009 = "{\"pergunta\":\"Você já usou Kubernetes em produção?\",\"resposta\":\"Não usei Kubernetes em produção. Publico com Railway e Vercel.\",\"foraDoPerfil\":true}";

    static TranscriptLine Kubernetes009(double t = 42.5) => new()
    {
        Id = "h1-0", Speaker = "them", Src = "Have you used Kubernetes in production?", SrcLang = "en",
        Dst = "Você já usou Kubernetes em produção?", DstLang = "pt", T = t,
    };

    /// Runs `start` and waits for the engine to keep what it got.
    static async Task<(string Call, SuggestionRecord Record)> Kept009(SuggestEngine e, Action start)
    {
        var done = new TaskCompletionSource<(string, SuggestionRecord)>(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Recorded += (id, r) => done.TrySetResult((id, r));
        start();
        return await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    public static async Task EachAnswerStaysWithItsCall()
    {
        var e = new SuggestEngine((_, _, _) => Task.FromResult(Outside009), () => "perfil",
            notes: _ => ("### agenda › Deploy\nRailway.", 2, ["agenda", "context-completo"])) { CallId = () => "20261127-120000" };
        var (call, r) = await Kept009(e, () => e.Heard(Kubernetes009()));
        Equal("20261127-120000", call, "the call being listened to");
        Equal(42.5, r.T, "when the question was said");
        Equal("Have you used Kubernetes in production?", r.Heard, "as heard");
        Equal("Você já usou Kubernetes em produção?", r.Question, "in Portuguese");
        Check(r.Answer!.StartsWith("Não usei Kubernetes") && r.Outside && r.Problem is null, "the whole answer, outside the profile");
        Equal("agenda,context-completo", string.Join(",", r.Notes!), "the notes its pieces came from");
        Check(r.Seconds >= 0, "how long it took");

        var failing = new SuggestEngine((_, _, _) => Task.FromException<string>(new InvalidOperationException("down")), () => "perfil") { CallId = () => "c" };
        var (_, failed) = await Kept009(failing, () => failing.Heard(Kubernetes009()));
        Equal("Não deu para sugerir agora.", failed.Problem, "a failed one is kept with why");
        Check(failed.Answer is null && failed.Question == "Você já usou Kubernetes em produção?", "the question, no answer");

        var slow = new SuggestEngine(async (_, _, c) => { await Task.Delay(-1, c); return ""; }, () => "perfil", timeout: 0.2) { CallId = () => "c" };
        var (_, late) = await Kept009(slow, () => slow.Heard(Kubernetes009()));
        Check(late.Problem!.StartsWith("Demorou mais de"), $"a timeout too: {late.Problem}");

        int kept = 0;
        var none = new SuggestEngine((_, _, _) => Task.FromResult(Outside009), () => "perfil");
        none.Recorded += (_, _) => kept++;
        Equal(SuggestEngine.State.Ready, await Settled(none, () => none.Heard(Kubernetes009())), "answered");
        await Task.Delay(100);
        Equal(0, kept, "no call being listened to, nothing kept");
    }

    static Session Call009() => new()
    {
        Id = "20261127-120000", Title = "Entrevista", Renamed = true,
        StartedAt = new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.FromHours(-3)),
        EndedAt = new DateTimeOffset(2026, 11, 27, 12, 20, 0, TimeSpan.FromHours(-3)),
        Lines = [Kubernetes009()],
        Suggestions =
        [
            new() { T = 42.5, Heard = "Have you used Kubernetes in production?", Question = "Você já usou Kubernetes em produção?", Answer = "Não usei Kubernetes em produção.", Outside = true, Seconds = 1.52, Notes = ["agenda", "context-completo"] },
            new() { T = 10, Heard = "What is your stack?", Question = "Qual é a sua stack?", Answer = "Uso C# e .NET.", Seconds = 1.6 },
            new() { T = 60, Heard = "And the team?", Question = "E a equipe?", Problem = "Demorou mais de 5 s.", Seconds = 5 },
        ],
    };

    public static void TheMeetingFileHasEveryAnswer()
    {
        var md = SessionStore.Markdown(Call009()).Replace("\r\n", "\n");
        var at = md.IndexOf("## Perguntas e respostas\n");
        Check(at > 0 && at < md.IndexOf($"## {Strings.L("文字记录")}"), "the answers before the transcript");
        Check(md.IndexOf("Qual é a sua stack?") < md.IndexOf("Kubernetes em produção?"), "in the order the questions came");
        Check(md.Contains("### 00:42 Você já usou Kubernetes em produção?\n\nNão usei Kubernetes em produção.\n"), $"the question, then the answer: {md}");
        Check(md.Contains("**Fora do perfil** · 1,5 s · base: [[agenda]], [[context-completo]]"), "outside, the time and links to the notes");
        Check(md.Contains("1,6 s · base: só o perfil"), "an answer with no notes says so");
        Check(md.Contains("### 01:00 E a equipe?\n\nSem resposta: Demorou mais de 5 s."), "one that failed says why");
        Equal("[[a]]|a#b", FolderExportFormat.Link("a") + "|" + FolderExportFormat.Link("a#b"), "a name a link can't hold stays text");

        var plain = Call009();
        plain.Suggestions = null;
        Check(!SessionStore.Markdown(plain).Contains("Perguntas e respostas"), "a meeting without answers is as before");
        Check(!Json.Write(plain).Contains("suggestions"), "nor does its record carry the key");
        var back = Json.Read<Session>(Json.Write(Call009()))!.Suggestions!;
        Equal(3, back.Count, "kept in session.json");
        Check(back[0].Outside && back[0].Notes!.Count == 2 && back[2].Problem == "Demorou mais de 5 s." && back[2].Answer is null, "field for field");
    }

    public static async Task TheGapsNoteGrowsAndKeepsWhatYouWrote()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cicada-gaps-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(dir, "Cicada");
        Directory.CreateDirectory(dir);
        var store = new SessionStore();
        var s = store.Begin(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.FromHours(-3)));
        try
        {
            store.Append(s.Id, Kubernetes009());
            foreach (var r in Call009().Suggestions!) store.AddSuggestion(s.Id, r);
            // "Sugerir agora" on the same question: one line in the note, both answers in the file.
            store.AddSuggestion(s.Id, new SuggestionRecord { T = 42.5, Question = "Você já usou Kubernetes em produção?", Answer = "Ainda não.", Outside = true });
            store.End(s.Id, s.StartedAt.AddMinutes(20));
            store.Rename(s.Id, "Entrevista");
            var index = Path.Combine(dir, "FolderExport.json");
            var ex = new FolderExporter(store, new AppSettings(), index) { Delay = TimeSpan.FromMilliseconds(20) };
            ex.Choose(folder);
            await ex.Idle();
            ex.WriteAll();
            await ex.Idle();

            var gaps = Path.Combine(folder, FolderExportFormat.GapsFile);
            var stem = Path.GetFileNameWithoutExtension(ex.FileFor(s.Id))!;
            var text = File.ReadAllText(gaps);
            Check(text.StartsWith(FolderExportFormat.GapsHeader), "a new note starts with what it is for");
            Equal(text, FolderExportFormat.GapsHeader + $"- [ ] 2026-11-27 · Você já usou Kubernetes em produção? · [[{stem}]]\n", "only the question outside the profile, once, linking its meeting");

            // The user checks it; a later answer outside the profile comes in, and the first question again.
            File.WriteAllText(gaps, text.Replace("- [ ]", "- [x]") + "Estudar na semana que vem.");
            store.AddSuggestion(s.Id, new SuggestionRecord { T = 90, Question = "Já trabalhou com Kafka?", Answer = "Não trabalhei com Kafka.", Outside = true });
            store.AddSuggestion(s.Id, new SuggestionRecord { T = 120, Question = "Você já usou Kubernetes em produção?", Answer = "Ainda não.", Outside = true });
            store.Flush();
            ex.Saved(s.Id);
            await Task.Delay(200);
            await ex.Idle();
            var grown = File.ReadAllText(gaps);
            Check(grown.Contains("- [x] 2026-11-27 · Você já usou Kubernetes") && grown.Contains("Estudar na semana que vem.\n"), "what the user wrote stays");
            Check(grown.EndsWith($"- [ ] 2026-11-27 · Já trabalhou com Kafka? · [[{stem}]]\n"), $"the new one at the end: {grown}");
            Equal(1, Regex.Matches(grown, "Kubernetes").Count, "nothing added twice, nor the same question asked again");
            Equal(2, Json.Read<FolderExporter.Index>(File.ReadAllText(index))!.Gaps.Count, "the index knows both");

            ex.Saved(s.Id);
            await Task.Delay(200);
            await ex.Idle();
            Equal(grown, File.ReadAllText(gaps), "an unchanged meeting adds nothing");
            Equal(0, VaultBase.NoteFiles(new VaultSource(dir, ["Cicada"], [], folder)).Count, "the base never reads it: it sits with the meetings");
        }
        finally
        {
            store.Delete(s.Id);
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
