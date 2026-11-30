// cicada-cli: the Windows engines without Windows.
//
//   cicada-cli listen <file.wav> [--target zh-CN] [--speed 1|0] [--notes]
//       Plays the file into ListenEngine as if the PC were playing it, prints each line as it is
//       recorded, then the record's folder. --speed 0 feeds it as fast as it can; --notes waits
//       for the final notes and prints them. --room <mic.wav> hears that file as the room mic too
//       (电脑和会议室: two engines, the echo gate and EchoMatch); --room-only hears it alone (会议室).
//   cicada-cli check                     the AI service's key check: state, hears, catalog sizes
//   cicada-cli speak <text> <out.wav>    the service's voice for <text>, as a 24 kHz WAV; --voice <id>,
//       --lang <code> (Ming's language_id), --clone <reference.wav> [--clone-text <what it says>]
//       [--from <my language>] for the user's own voice (Ling only), kept as the app keeps it
//       (quiet ends trimmed) unless --raw sends the file as it is
//   cicada-cli segments <file.wav>       where the segmenter cuts (compare with ming_asr.py)
//   cicada-cli roundtrip <session.json>…  reads and writes records, says if anything changed
//
// --provider ling|openrouter|zenmux|openai|custom (default ling) and --hear / --text <model> pick
// the AI service. Records go to CICADA_HOME (default: a temp folder). The key comes from
// OPENAI_API_KEY for openai (the fork, on Windows), else CICADA_KEY_FILE, else the Mac app's dev or
// release key file for that service; it is never printed nor written.
//
//   cicada-cli bench <clips folder> [--out report.md]   the fork's speed bench (windows/tests/bench)
using System.Text.Json.Nodes;
using Cicada;

var args_ = args.ToList();
if (args_.Count == 0) { Console.WriteLine("usage: cicada-cli listen|segments|roundtrip …"); return 2; }
string Opt(string name, string fallback) { int i = args_.IndexOf(name); return i >= 0 && i + 1 < args_.Count ? args_[i + 1] : fallback; }
Strings.Load(Path.Combine(AppContext.BaseDirectory, "Resources"), Opt("--ui", "zh-Hans"));
var provider = Opt("--provider", "ling");
var cliSettings = new AppSettings { Target = Opt("--target", "zh-CN"), AiProvider = provider };
if (Opt("--hear", "") is { Length: > 0 } hearModel) cliSettings.AiHearModels[provider] = hearModel;
if (Opt("--text", "") is { Length: > 0 } textModel) cliSettings.AiModels[provider] = textModel;
var keyFile = Environment.GetEnvironmentVariable("CICADA_KEY_FILE")
    ?? new[] { "LiveSubs Dev", "LiveSubs" }.Select(d => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/Application Support", d,
        provider == "ling" ? "ling-api-key" : "ai-key-" + provider)).FirstOrDefault(File.Exists);
var envKey = provider == "openai" ? Environment.GetEnvironmentVariable("OPENAI_API_KEY") : null;
LingClient Client() => new(new AIKey(new PlainProtector(), keyFile, value: envKey is { Length: > 0 } ? envKey : null), config: cliSettings.AIConfig);

switch (args_[0])
{
    case "segments":
    {
        var pcm = Wav.Read(args_[1]);
        var seg = new Segmenter();
        var list = new List<Segment>();
        seg.Emitted += list.Add;
        for (int i = 0; i < pcm.Length; i += 1600) seg.Feed(pcm.AsSpan(i, Math.Min(1600, pcm.Length - i)));
        seg.Flush();
        foreach (var s in list) Console.WriteLine($"{s.Index,3} {s.Start,7:F2}s {s.Seconds,5:F2}s");
        Console.WriteLine($"{list.Count} segments, {list.Sum(s => s.Seconds):F1}s of speech");
        return 0;
    }
    case "roundtrip":
    {
        int changed = 0;
        foreach (var file in args_.Skip(1))
        {
            var original = File.ReadAllText(file);
            var session = Json.Read<Session>(original)!;
            var written = Json.Write(session);
            bool same = JsonNode.DeepEquals(JsonNode.Parse(original), JsonNode.Parse(written));
            if (!same) changed++;
            Console.WriteLine($"{(same ? "same   " : "CHANGED")} {file} ({session.Lines.Count} lines{(session.Notes is null ? "" : ", notes")})");
            if (!same && args_.Contains("--diff")) Console.WriteLine(written);
        }
        return changed == 0 ? 0 : 1;
    }
    case "check":
    {
        var ling = Client();
        var (state, seconds) = await ling.Check();
        var h = ling.Health;
        var problem = h.Message(ling.ServiceName, ling.ServiceHost, ling.Config.TextModel, ling.HearName) ?? "-";
        Console.WriteLine($"{provider}: {state} in {seconds:F1} s, text {ling.Config.TextModel}, hear {ling.Config.HearModel}, catalog {ling.TextCatalog.Count}/{ling.HearCatalog.Count}");
        Console.WriteLine($"  {h.Summary}");
        Console.WriteLine($"  problem {problem}{(h.ProxyLine(ling.ServiceName, ling.ServiceHost) is { } px ? " / " + px : "")}");
        return h.Passed ? 0 : 1;
    }
    case "speak":
    {
        var ling = Client();
        var pcm = new List<byte>();
        // --clone <reference.wav>: the user's own voice, as 我自己的声音 does. The clip is checked
        // as the app checks a recording (length, heard by the hear model, pace) unless --clone-text
        // gives what it says.
        (string Audio, string Text)? reference = null;
        if (Opt("--clone", "") is { Length: > 0 } refFile)
        {
            var refWav = Wav.Bytes(Wav.Read(refFile));
            var text = Opt("--clone-text", "");
            if (text.Length == 0)
            {
                var me = Opt("--from", "zh-CN");
                var (outcome, heard, trimmed) = await VoiceCloneCheck.Check(refWav,
                    async w => (await new Translator(ling).Hear(w, SpeakEngine.TargetFor("room", "en", me), me, Priority.Speak))?.Original);
                Console.WriteLine($"reference: {(refWav.Length - 44) / 32000.0:F1} s, {(trimmed.Length - 44) / 32000.0:F1} s trimmed, {outcome}, heard «{heard}»");
                if (outcome != VoiceCloneCheck.Outcome.Ready) return 1;
                text = heard;
                refWav = trimmed;
            }
            if (args_.Contains("--raw")) reference = ("data:audio/wav;base64," + Convert.ToBase64String(refWav), text);
            else
            {
                // Kept and read back as the app keeps it (VoiceReference.Save trims the quiet ends).
                var kept = new VoiceReference(new PlainProtector(), Path.Combine(Path.GetTempPath(), $"cicada-cli-voice-{Environment.ProcessId}"));
                kept.Save(refWav, text);
                reference = kept.Reference();
                Console.WriteLine($"reference kept: {kept.Duration:F1} s");
                kept.Remove();
            }
        }
        var lang = Opt("--lang", "");
        var started = DateTime.UtcNow;
        await foreach (var chunk in ling.Speech(args_[1], Opt("--voice", "") is { Length: > 0 } v ? v : null,
                           lang.Length > 0 ? VoiceCatalog.MingLanguage(lang) : null, reference)) pcm.AddRange(chunk);
        var samples = new short[pcm.Count / 2];
        Buffer.BlockCopy(pcm.ToArray(), 0, samples, 0, samples.Length * 2);
        File.WriteAllBytes(args_[2], Wav.Bytes(samples, 24000));
        Console.WriteLine($"{provider}: {ling.Config.VoiceModel} {samples.Length / 24000.0:F1} s of audio in {(DateTime.UtcNow - started).TotalSeconds:F1} s");
        return samples.Length > 0 ? 0 : 1;
    }
    case "hear":
    {
        // One file to the hear model (Ming on Ling), raw reply printed: for checking the prompt.
        var ling = Client();
        var target = Opt("--target", "zh-CN");
        var reply = await ling.Chat(Translator.HearPrompt(target, null, []), Translator.HearInstruction(target), Priority.Translate,
                                    maxTokens: 800, timeout: 20, model: ling.Config.HearModel, audio: Wav.Bytes(Wav.Read(args_[1])));
        Console.WriteLine(reply);
        Console.WriteLine($"-> {Translator.ParseHeard(reply, target, null)}");
        return 0;
    }
    case "bench":
    {
        // The fork's speed bench (spec 001): each clip plays in real time; the clock runs from the
        // clip's last sample (the end of the question) to its line in Portuguese.
        Environment.SetEnvironmentVariable("CICADA_HOME", Path.Combine(Path.GetTempPath(), "cicada-bench"));
        cliSettings.Target = "pt";
        var ling = Client();
        if (!ling.HasKey) { Console.WriteLine($"no {provider} key (set {(provider == "openai" ? "OPENAI_API_KEY" : "CICADA_KEY_FILE")})"); return 2; }
        var clips = Directory.GetFiles(args_[1], "*.wav").Order().ToList();
        var rows = new List<(string clip, string lang, double hearMs, string src, string dst)>();
        // 002: with --profile, the same run times the suggestion too and appends to notas.csv.
        var profileFile = Opt("--profile", "");
        var profileText = profileFile.Length > 0 ? File.ReadAllText(profileFile) : null;
        // 008: with --vault, the suggestion also gets the vault's pieces for each question, as in the app.
        var vaultFolder = Opt("--vault", "");
        var vault = vaultFolder.Length > 0 ? new VaultBase(() => new VaultSource(vaultFolder, new AppSettings().VaultFolders, [], null)) : null;
        var suggested = new List<(string clip, double ms, string fired, Suggestion? s)>();
        foreach (var clip in clips)
        {
            var store = new SessionStore();
            var notes = new NotesEngine(ling, store);
            var engine = new ListenEngine(ling, new Translator(ling) { GoogleOff = cliSettings.GoogleOff }, store, notes, cliSettings);
            var seconds = Wav.Read(clip).Length / 16000.0;
            var source = new FileAudioSource(clip, 1);
            SuggestEngine? suggest = null;
            var ready = new TaskCompletionSource<DateTime>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (profileText is not null)
            {
                // The app's ask: the rules and profile as the prefix, the conversation apart (spec 002).
                var s = new SuggestEngine((prefix, conversation, cancel) => ling.Chat(prefix, conversation, Priority.Translate, json: true, maxTokens: SuggestEngine.Tokens, timeout: SuggestEngine.Timeout, cancel: cancel), () => profileText,
                    notes: vault is null ? null : vault.Notes);
                s.Changed += () => { if (s.Status is SuggestEngine.State.Ready or SuggestEngine.State.Failed) ready.TrySetResult(DateTime.UtcNow); };
                store.Words += id => { if (store.Get(id)?.Lines is { Count: > 0 } ls) s.Heard(ls[^1]); };
                suggest = s;
            }
            var began = DateTime.UtcNow;
            engine.Start(source);
            var speechEnd = began.AddSeconds(seconds);
            TranscriptLine? line = null;
            while (line is null && DateTime.UtcNow < speechEnd.AddSeconds(20))
            {
                await Task.Delay(20);
                line = engine.SessionId is { } sid ? store.Get(sid)?.Lines.FirstOrDefault(l => l.Speaker == "them" && l.Dst is not null) : null;
            }
            var hearMs = line is null ? double.NaN : (DateTime.UtcNow - speechEnd).TotalMilliseconds;
            if (suggest is not null)
            {
                // TurnEnd missed it (no question shape): what F9 would do, half a second later.
                var fired = "auto";
                if (line is not null && suggest.Status == SuggestEngine.State.Idle) { await Task.Delay(500); if (suggest.Status == SuggestEngine.State.Idle) { fired = "F9"; suggest.SuggestNow(); } }
                var at = await Task.WhenAny(ready.Task, Task.Delay(TimeSpan.FromSeconds(10))) == ready.Task ? ready.Task.Result : (DateTime?)null;
                suggested.Add((Path.GetFileNameWithoutExtension(clip), at is { } t && suggest.Status == SuggestEngine.State.Ready ? (t - speechEnd).TotalMilliseconds : double.NaN, fired, suggest.Current));
                Console.WriteLine($"      sugestão {(double.IsNaN(suggested[^1].ms) ? "falhou" : $"{suggested[^1].ms:F0} ms")} ({fired}){(suggest.Current is { OutsideProfile: true } ? " · fora do perfil" : "")}");
            }
            await engine.Stop();
            rows.Add((Path.GetFileNameWithoutExtension(clip), line?.SrcLang ?? "?", hearMs, line?.Src ?? "", line?.Dst ?? ""));
            Console.WriteLine($"{rows[^1].clip,-5} {rows[^1].lang,-5} {(double.IsNaN(hearMs) ? "sem linha" : $"{hearMs,6:F0} ms")}  {rows[^1].dst}");
        }
        var ok = rows.Where(r => !double.IsNaN(r.hearMs)).Select(r => r.hearMs).ToList();
        var report = new System.Text.StringBuilder();
        report.AppendLine($"# Bateria da escuta — {DateTime.Now:dd/MM/yyyy HH:mm}");
        report.AppendLine();
        report.AppendLine($"Serviço {provider}: ouvir `{ling.Config.HearModel}`, texto `{ling.Config.TextModel}`. Do fim da pergunta até a linha em português.");
        report.AppendLine();
        report.AppendLine($"- **p50:** {LatencyLog.Percentile(ok, 50):F0} ms · **p95:** {LatencyLog.Percentile(ok, 95):F0} ms · {ok.Count} de {rows.Count} clipes com linha");
        report.AppendLine();
        report.AppendLine("| clipe | idioma | ms | ouvido | em português |");
        report.AppendLine("|---|---|---|---|---|");
        foreach (var r in rows) report.AppendLine($"| {r.clip} | {r.lang} | {(double.IsNaN(r.hearMs) ? "—" : r.hearMs.ToString("F0"))} | {r.src.Replace("|", "/")} | {r.dst.Replace("|", "/")} |");
        if (profileText is not null)
        {
            var sOk = suggested.Where(x => !double.IsNaN(x.ms)).Select(x => x.ms).ToList();
            report.AppendLine();
            report.AppendLine($"## Sugestão — modelo `{ling.Config.TextModel}`");
            report.AppendLine();
            report.AppendLine($"Do fim da pergunta até a sugestão completa. **p50:** {LatencyLog.Percentile(sOk, 50):F0} ms · **p95:** {LatencyLog.Percentile(sOk, 95):F0} ms · {sOk.Count} de {suggested.Count} prontas · meta p50 ≤ 2000 e p95 ≤ 3500.");
            report.AppendLine();
            report.AppendLine("| clipe | ms | disparo | fora do perfil |");
            report.AppendLine("|---|---|---|---|");
            foreach (var x in suggested) report.AppendLine($"| {x.clip} | {(double.IsNaN(x.ms) ? "—" : x.ms.ToString("F0"))} | {x.fired} | {(x.s?.OutsideProfile == true ? "sim" : "não")} |");
            // Grades stay local (.gitignore): the points quote the real profile.
            var grades = Path.Combine(args_[1], "..", "notas.csv");
            var fresh = !File.Exists(grades);
            using var csv = new StreamWriter(grades, append: true, new System.Text.UTF8Encoding(true));
            if (fresh) csv.WriteLine("clipe;modelo;fora_esperado;fora_obtido;ms;disparo;pergunta;resposta;nota_traducao;nota_fatos;nota_nao_inventa");
            var expected = File.ReadAllLines(Path.Combine(args_[1], "..", "questions.tsv")).Skip(1).Select(l => l.Split('\t')).ToDictionary(p => p[0], p => p[3] == "1");
            static string Cell(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";
            foreach (var x in suggested)
                csv.WriteLine(string.Join(";", x.clip, ling.Config.TextModel, expected.GetValueOrDefault(x.clip) ? "1" : "0", x.s?.OutsideProfile == true ? "1" : "0",
                    double.IsNaN(x.ms) ? "" : x.ms.ToString("F0"), x.fired, Cell(x.s?.QuestionPt ?? ""), Cell(x.s?.Answer ?? ""), "", "", ""));
        }
        var outFile = Opt("--out", Path.Combine(args_[1], "..", "report.md"));
        File.WriteAllText(outFile, report.ToString());
        Console.WriteLine($"\np50 {LatencyLog.Percentile(ok, 50):F0} ms, p95 {LatencyLog.Percentile(ok, 95):F0} ms → {Path.GetFullPath(outFile)}");
        return 0;
    }
    case "listen":
    {
        if (Environment.GetEnvironmentVariable("CICADA_HOME") is null)
            Environment.SetEnvironmentVariable("CICADA_HOME", Path.Combine(Path.GetTempPath(), "cicada-cli"));
        Log.Echo = args_.Contains("--log");
        var settings = cliSettings;
        var ling = Client();
        if (!ling.HasKey) { Console.WriteLine($"no {provider} key (set {(provider == "openai" ? "OPENAI_API_KEY or " : "")}CICADA_KEY_FILE)"); return 2; }
        Console.WriteLine($"{provider}: hear {ling.Config.HearModel}, text {ling.Config.TextModel}");
        var store = new SessionStore();
        var notes = new NotesEngine(ling, store);
        var engine = new ListenEngine(ling, new Translator(ling) { GoogleOff = settings.GoogleOff }, store, notes, settings);
        var roomFile = Opt("--room", "");
        var roomOnly = args_.Contains("--room-only");
        var roomEngine = roomFile.Length > 0 && !roomOnly ? new ListenEngine(ling, new Translator(ling) { GoogleOff = settings.GoogleOff }, store, notes, settings, roomSide: true) : null;

        var printed = new HashSet<string>();
        var shown = new Dictionary<string, string>();
        var started = DateTime.UtcNow;
        void show()
        {
            if (engine.SessionId is null || store.Get(engine.SessionId) is not { } s) return;
            lock (shown)
            {
                foreach (var l in s.Lines)
                {
                    var text = $"{l.Src}\n{"",17}→ {l.Dst ?? "…"}";
                    if (shown.TryGetValue(l.Id, out var before) && before == text) continue;
                    var tag = shown.ContainsKey(l.Id) ? "upd" : "new";
                    shown[l.Id] = text;
                    Console.WriteLine($"[{(DateTime.UtcNow - started).TotalSeconds,5:F1}] {tag} {Languages.Clock(l.T)} {(l.Via == "room" ? "现场" : roomEngine is null ? "" : "线上"),-2} {l.SrcLang,-5} {text}");
                }
            }
        }
        engine.Changed += show;
        var speed = double.Parse(Opt("--speed", "1"), System.Globalization.CultureInfo.InvariantCulture);
        IAudioSource source = new FileAudioSource(roomOnly ? roomFile : args_[1], speed);
        if (roomOnly) source = new GatedSource(source);
        var ended = new TaskCompletionSource();
        source.Ended += _ => ended.TrySetResult();
        engine.Start(source, room: roomOnly);
        var roomEnded = Task.CompletedTask;
        if (roomEngine is not null)
        {
            var echo = new EchoFilter(new EchoGate());
            engine.Echo = echo; roomEngine.Echo = echo;
            var mic = new GatedSource(new FileAudioSource(roomFile, speed)) { Silenced = () => echo.Gate.Closed };
            var done = new TaskCompletionSource();
            mic.Ended += _ => done.TrySetResult();
            roomEnded = done.Task;
            roomEngine.Changed += show;
            roomEngine.Join(mic, engine.SessionId!, store.Get(engine.SessionId!)!.StartedAt, engine.Mix);
        }
        await Task.WhenAll(ended.Task, roomEnded);
        await Task.Delay(TimeSpan.FromSeconds(1.5 + (roomEngine is null ? 0 : EchoMatch.Hold)));
        if (roomEngine is not null) await roomEngine.Stop();
        await engine.Stop();
        var id = engine.SessionId!;
        if (args_.Contains("--notes"))
        {
            await notes.Finish();
            for (int i = 0; i < 120 && !(store.Get(id)?.Notes?.Final ?? false); i++) await Task.Delay(1000);
        }
        store.Flush();
        var record = store.Get(id);
        Console.WriteLine($"\n{record?.Lines.Count ?? 0} lines in {Path.Combine(Paths.Sessions, id)}");
        if (record?.Notes is { } n)
        {
            Console.WriteLine($"notes{(n.Final ? " (final)" : "")}: {n.Title}\n  {n.Summary}");
            foreach (var t in n.Topics) Console.WriteLine($"  {Languages.Clock(t.Start)} {t.Title}: {string.Join(" / ", t.Points)}");
            foreach (var t in n.Todos) Console.WriteLine($"  [ ] {t.Text} ({t.Owner})");
        }
        return 0;
    }
}
Console.WriteLine($"unknown command {args_[0]}");
return 2;
