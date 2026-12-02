using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Arara;

/// 存到文件夹: the file a settled meeting becomes (docs/folder-export.md, the Mac's FolderExport.swift).
/// The name and frontmatter are a contract with the Mac and the other ports
/// (Tests/fixtures/folder-export); the body is 导出 Markdown's.
public static class FolderExportFormat
{
    /// The record's own name: what the user called it, else the notes' title, else the imported
    /// file's name. Never DisplayTitle, which is localized and carries a date.
    public static string Name(Session s)
    {
        if (s.Renamed ?? !s.Title.StartsWith("会议 ", StringComparison.Ordinal)) return s.Title;
        if (s.Notes?.Title is { Length: > 0 } t) return t;
        if (s.SourceFile is { } file) return Path.GetFileNameWithoutExtension(file);
        return "";
    }

    /// A name every system accepts and a vault can link to: no path, wildcard or link characters,
    /// at most 120 UTF-8 bytes (vaults sync between systems, so the union of their rules).
    public static string SafeName(string name)
    {
        var spaced = new StringBuilder();
        foreach (var r in name.EnumerateRunes())
            spaced.Append(r.Value < 0x20 || (r.IsAscii && "/\\:*?\"<>|#^[]".Contains((char)r.Value)) ? " " : r.ToString());
        // Runs of whitespace (any Unicode space, as Swift's isWhitespace) become one space.
        var joined = new StringBuilder();
        bool space = false;
        foreach (var r in spaced.ToString().EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(r)) { space = true; continue; }
            if (space && joined.Length > 0) joined.Append(' ');
            space = false;
            joined.Append(r.ToString());
        }
        var output = Trim(joined.ToString());
        if (Encoding.UTF8.GetByteCount(output) > 120)
        {
            var cut = new StringBuilder();
            int bytes = 0;
            foreach (var r in output.EnumerateRunes())
            {
                bytes += r.Utf8SequenceLength;
                if (bytes > 120) break;
                cut.Append(r.ToString());
            }
            output = Trim(cut.ToString());
        }
        return output;
    }

    static string Trim(string s) => s.Trim(' ', '.');

    public static string Stem(Session s, TimeZoneInfo? zone = null)
    {
        var date = Local(s.StartedAt, zone).ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);
        var safe = SafeName(Name(s));
        return safe.Length == 0 ? date : $"{date} {safe}";
    }

    /// `stem.md`, or `stem 2.md`, `stem 3.md`… when a name is taken.
    public static string FileName(string stem, Func<string, bool> taken)
    {
        for (int n = 1; ; n++)
        {
            var name = n == 1 ? $"{stem}.md" : $"{stem} {n}.md";
            if (!taken(name)) return name;
        }
    }

    /// A JSON-style double-quoted string, which YAML reads as is.
    public static string Quote(string s)
    {
        var b = new StringBuilder("\"");
        foreach (var c in s)
        {
            switch (c)
            {
                case '\\': b.Append("\\\\"); break;
                case '"': b.Append("\\\""); break;
                case '\n': b.Append("\\n"); break;
                case '\r': b.Append("\\r"); break;
                case '\t': b.Append("\\t"); break;
                case < ' ': b.Append($"\\u{(int)c:x4}"); break;
                default: b.Append(c); break;
            }
        }
        return b.Append('"').ToString();
    }

    /// Joined with "\n" whatever the system: the bytes are the contract.
    public static string Frontmatter(Session s, TimeZoneInfo? zone = null)
    {
        var ended = s.EndedAt ?? s.StartedAt;
        // Language codes are ASCII, where ordinal order is code point order.
        var languages = s.Lines.Select(l => l.SrcLang).Distinct().OrderBy(x => x, StringComparer.Ordinal);
        var notes = s.Notes is not { IsEmpty: false } n ? "none" : n.Final ? "final" : "draft";
        string[] lines =
        [
            "---",
            "arara: 1",
            $"id: {Quote(s.Id)}",
            $"title: {Quote(Name(s))}",
            $"started: {Quote(Time(s.StartedAt, zone))}",
            $"ended: {Quote(Time(ended, zone))}",
            $"minutes: {Math.Max(0, (long)Math.Floor((ended - s.StartedAt).TotalSeconds / 60))}",
            $"languages: [{string.Join(", ", languages.Select(Quote))}]",
            $"source: {Quote(s.SourceFile is null ? "meeting" : "file")}",
            $"notes: {Quote(notes)}",
            "tags: [\"arara\"]",
            "---",
        ];
        return string.Join("\n", lines) + "\n";
    }

    public static string Document(Session s) => Frontmatter(s) + SessionStore.Markdown(s);

    static DateTimeOffset Local(DateTimeOffset at, TimeZoneInfo? zone) => TimeZoneInfo.ConvertTime(at, zone ?? TimeZoneInfo.Local);

    /// Local time with its offset ("+08:00", "+00:00" for UTC, never "Z"), whole seconds.
    static string Time(DateTimeOffset at, TimeZoneInfo? zone) => Local(at, zone).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    // MARK: Fork (spec 009): the questions the base didn't cover, in one note beside the meetings

    public const string GapsFile = "Perguntas sem base.md";

    public const string GapsHeader =
        "---\ntags: [\"arara\", \"lacunas\"]\n---\n# Perguntas sem base\n\n" +
        "Perguntas das chamadas que o perfil e as notas não cobriram. Escreva a resposta verdadeira pela página Estudar do Arara " +
        "(ela cria uma nota na pasta Respostas, que a base lê) ou numa das notas que a base lê (Configurações › Base das respostas): " +
        "a próxima resposta já sai dela. Marque [x] quando estiver coberta. " +
        "O app só acrescenta linhas no fim, nunca muda as que já estão aqui.\n\n";

    /// The call's answers that were outside the profile, once per question (asked again, or
    /// "Sugerir agora" on it, is the same line): a key the index keeps, its first answer's, so a
    /// rewritten meeting adds nothing twice; and "date · question".
    public static List<(string Key, string Text)> Gaps(Session s, TimeZoneInfo? zone = null)
    {
        var date = Local(s.StartedAt, zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return MeetingList.Unanswered(s)
            .Select(a => (Key: $"{s.Id}@{a.T.ToString("0.###", CultureInfo.InvariantCulture)}", Text: $"{date} · {MeetingList.Asked(a)}"))
            .ToList();
    }

    /// An unchecked line that links the meeting's file.
    public static string GapLine(string text, string file) => $"- [ ] {text} · {Link(Path.GetFileNameWithoutExtension(file))}\n";

    /// [[name]], or the name alone when it has a character a link can't hold.
    public static string Link(string name) => name.IndexOfAny(['[', ']', '|', '#', '^']) < 0 ? $"[[{name}]]" : name;

    public static string OneLine(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // MARK: Paths (split on both separators: the tests run on the Mac, the app on Windows)

    static readonly char[] Separators = ['\\', '/'];

    /// The same folder or one inside it, ignoring case as Windows does.
    public static bool Under(string path, string root)
    {
        var p = path.TrimEnd(Separators);
        var r = root.TrimEnd(Separators);
        if (r.Length == 0) return false;
        if (string.Equals(p, r, StringComparison.OrdinalIgnoreCase)) return true;
        return p.Length > r.Length && p.StartsWith(r, StringComparison.OrdinalIgnoreCase) && Separators.Contains(p[r.Length]);
    }

    /// The folder a path is in ("D:" for a drive's top folder), or null at the top.
    public static string? Parent(string path)
    {
        var p = path.TrimEnd(Separators);
        int i = p.LastIndexOfAny(Separators);
        if (i <= 0) return null;
        var parent = p[..i];
        return parent.EndsWith(':') ? parent + p[i] : parent;
    }

    public static string LastName(string path)
    {
        var p = path.TrimEnd(Separators);
        int i = p.LastIndexOfAny(Separators);
        return i < 0 ? p : p[(i + 1)..];
    }

    /// "工作笔记 › Arara": the folder and the one it is in, by `name` (Explorer's names in the app).
    public static string ShortPath(string folder, Func<string, string?>? name = null)
    {
        string Named(string p) => name?.Invoke(p) is { Length: > 0 } n ? n : LastName(p) is { Length: > 0 } l ? l : p;
        return Parent(folder) is { } parent ? $"{Named(parent)} › {Named(folder)}" : Named(folder);
    }

    // MARK: Obsidian

    /// Obsidian's vaults (its `obsidian.json`), the most recently opened first; only ones that exist.
    public static List<string> ObsidianVaults(string json, Func<string, bool>? exists = null)
    {
        exists ??= Directory.Exists;
        try
        {
            if (JsonNode.Parse(json)?["vaults"] is not JsonObject vaults) return [];
            return vaults
                .Select(v => (Path: v.Value?["path"]?.GetValueKind() == System.Text.Json.JsonValueKind.String ? (string?)v.Value["path"] : null,
                              Ts: v.Value?["ts"]?.GetValueKind() == System.Text.Json.JsonValueKind.Number ? (double)v.Value["ts"]! : 0))
                .Where(v => v.Path is not null && exists(v.Path))
                .OrderByDescending(v => v.Ts)
                .Select(v => v.Path!)
                .ToList();
        }
        catch (Exception) { return []; }
    }

    /// %APPDATA%\obsidian\obsidian.json.
    public static List<string> ObsidianVaults()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obsidian", "obsidian.json");
        try { return File.Exists(file) ? ObsidianVaults(File.ReadAllText(file)) : []; }
        catch (Exception) { return []; }
    }

    public static string? Vault(string folder, IEnumerable<string>? vaults = null) => (vaults ?? ObsidianVaults()).FirstOrDefault(v => Under(folder, v));

    /// Documents\Arara (Documents may be OneDrive's; that syncs, which is the point).
    public static string DocumentsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Arara");

    /// The suggestion: a Arara folder in the most recently opened vault, else Documents\Arara.
    public static string DefaultFolder() => ObsidianVaults().FirstOrDefault() is { } v ? Path.Combine(v, "Arara") : DocumentsFolder;

    // MARK: Controlled folder access

    /// The folders Defender's 受控文件夹访问 protects by default (when it is on).
    public static List<string> ProtectedRoots()
    {
        Environment.SpecialFolder[] known =
        [
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos,
            Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Favorites,
            Environment.SpecialFolder.CommonDocuments, Environment.SpecialFolder.CommonPictures, Environment.SpecialFolder.CommonVideos,
            Environment.SpecialFolder.CommonMusic, Environment.SpecialFolder.CommonDesktopDirectory,
        ];
        return known.Select(Environment.GetFolderPath).Where(p => p.Length > 0).Distinct().ToList();
    }

    /// Inside a folder controlled folder access protects: an access-denied error there is most likely
    /// it, which Windows announces itself and Windows 安全中心 can allow. Elsewhere it is plain
    /// file permissions. (The error is the same either way; this is the best guess there is.)
    public static bool Protected(string folder, IEnumerable<string>? roots = null) => (roots ?? ProtectedRoots()).Any(r => Under(folder, r));
}

/// Writes settled meetings into the chosen folder and keeps the index of what it wrote. State
/// belongs to the UI thread (`Post`, as the Mac's main actor): the records are rendered there, and
/// the files are written one at a time, in order, on one background worker.
public sealed class FolderExporter
{
    public enum Kind { Denied, Missing, Failed }

    /// Denied: no permission (controlled folder access, or the folder's own permissions).
    /// Missing: the folder, or the drive it was on, is gone.
    public sealed record Problem(Kind Kind, string? Message = null);

    public sealed class Index
    {
        [JsonPropertyName("folder")] public string Folder { get; set; } = "";
        /// Record id → the file name Arara wrote.
        [JsonPropertyName("files")] public Dictionary<string, string> Files { get; set; } = [];
        /// Records waiting to be written.
        [JsonPropertyName("pending")] public List<string> Pending { get; set; } = [];
        [JsonPropertyName("lastFile")] public string? LastFile { get; set; }
        [JsonPropertyName("lastAt")] public DateTimeOffset? LastAt { get; set; }
        /// Fork (spec 009): the questions already added to GapsFile (FolderExportFormat.Gaps keys).
        [JsonPropertyName("gaps")] public List<string> Gaps { get; set; } = [];
    }

    readonly SessionStore store;
    readonly AppSettings settings;
    readonly string indexPath;
    readonly Timer timer;
    bool scheduledFromMeeting;
    /// The one worker: each job starts when the one before it ends.
    Task worker = Task.CompletedTask;
    readonly object workerGate = new();
    /// A flush is out on the worker: another waits for it (`again`), or a record still pending
    /// would be rendered twice and its second copy find the first's file "taken".
    bool writing, again, againFromMeeting;
    /// Told about this problem already (cleared once a write works).
    bool notified;

    public Index State { get; private set; } = new();
    public Problem? Trouble { get; private set; }
    /// Checking a newly chosen folder.
    public bool Checking { get; private set; }

    /// Runs on the UI thread (the app's dispatcher; inline in tests).
    public Action<Action> Post { get; set; } = a => a();
    /// The meeting being listened to: never written while it runs.
    public Func<string?> LiveId { get; set; } = () => null;
    /// The meeting's final notes pass is running or waiting.
    public Func<string, bool> Settling { get; set; } = _ => false;
    /// Denied after a meeting, outside the folders controlled folder access protects (inside them
    /// Windows shows its own notification): the app's one notification.
    public Action? NotifyDenied { get; set; }
    /// How long a change waits for the next before writing (2 s; tests shorten it).
    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(2);
    public event Action? Changed;

    public FolderExporter(SessionStore store, AppSettings settings, string? indexPath = null)
    {
        this.store = store;
        this.settings = settings;
        this.indexPath = indexPath ?? Path.Combine(Paths.Root, "FolderExport.json");
        timer = new Timer(_ => { var m = scheduledFromMeeting; Post(() => Flush(m)); }, null, Timeout.Infinite, Timeout.Infinite);
        try { if (File.Exists(this.indexPath) && Json.Read<Index>(File.ReadAllText(this.indexPath)) is { } i) State = i; }
        catch (Exception e) { Log.Debug($"folder export: index unreadable ({e.GetType().Name})"); }
    }

    public bool On => settings.ExportOn && settings.ExportFolder.Length > 0;
    public string? Folder => settings.ExportFolder.Length == 0 ? null : settings.ExportFolder;

    public string? FileFor(string id) =>
        On && State.Folder == settings.ExportFolder && State.Files.TryGetValue(id, out var name) ? Path.Combine(settings.ExportFolder, name) : null;

    public bool IsPending(string id) => On && State.Pending.Contains(id);

    /// Ended, not being imported, with something said.
    public bool Ready(Session s) => s.EndedAt is not null && s.Importing != true && s.Lines.Count > 0 && s.Id != LiveId();

    /// Settled records not written to this folder yet.
    public List<Session> Unwritten => store.All().Where(s => Ready(s) && !State.Files.ContainsKey(s.Id) && !State.Pending.Contains(s.Id)).ToList();

    // MARK: Triggers

    /// A meeting ended: write it once it is settled.
    public void Ended(string id)
    {
        if (!On) return;
        if (!State.Pending.Contains(id)) State.Pending.Add(id);
        SaveIndex();
        Schedule();
    }

    /// A record was saved: rewrite it if it was written, or write it if it is waiting.
    public void Saved(string id)
    {
        if (!On || !(State.Files.ContainsKey(id) || State.Pending.Contains(id))) return;
        if (!State.Pending.Contains(id)) State.Pending.Add(id);
        Schedule();
    }

    /// The final notes pass for a meeting is over (written, failed, no key, nothing to do).
    public void Settled(string id) { if (On && State.Pending.Contains(id)) Schedule(); }

    /// 也存一份: every settled record not written yet. Never notifies.
    public void WriteAll()
    {
        if (!On) return;
        State.Pending.AddRange(Unwritten.Select(s => s.Id));
        SaveIndex();
        Flush(fromMeeting: false);
    }

    /// At launch and when the app comes forward: try what is still waiting.
    public void Retry()
    {
        if (!On || State.Pending.Count == 0) return;
        Schedule(TimeSpan.FromMilliseconds(500), fromMeeting: false);
    }

    /// The record was deleted in Arara; its file stays.
    public void Deleted(string id)
    {
        State.Files.Remove(id);
        State.Pending.Remove(id);
        SaveIndex();
        Changed?.Invoke();
    }

    // MARK: Choosing the folder

    /// A new folder (or the same one again after a fix): start its index, and write a file there at
    /// once so a problem shows while settings is open, not when a meeting ends.
    public void Choose(string folder)
    {
        settings.ExportFolder = folder;
        settings.ExportOn = true;
        settings.Save();
        if (State.Folder != folder) State = new Index { Folder = folder };
        SaveIndex();
        Checking = true;
        Trouble = null;
        Changed?.Invoke();
        Enqueue(() =>
        {
            var result = Probe(folder);
            Post(() =>
            {
                Checking = false;
                Trouble = result;
                if (result is null) { notified = false; Retry(); }
                Log.Debug($"folder export: chosen → {result?.Kind.ToString() ?? "ok"}");
                Changed?.Invoke();
            });
        });
    }

    public void TurnOff()
    {
        settings.ExportOn = false;
        settings.Save();
        Trouble = null;
        Changed?.Invoke();
    }

    // MARK: Writing

    void Schedule(TimeSpan? after = null, bool fromMeeting = true)
    {
        scheduledFromMeeting = fromMeeting;
        timer.Change(after ?? Delay, Timeout.InfiniteTimeSpan);
    }

    void Enqueue(Action work)
    {
        lock (workerGate) worker = worker.ContinueWith(_ => work(), TaskScheduler.Default);
    }

    /// Tests: until nothing is waiting on the worker.
    public async Task Idle()
    {
        while (true)
        {
            Task w;
            lock (workerGate) w = worker;
            await w;
            lock (workerGate) if (w == worker && !writing) return;
        }
    }

    sealed record Job(string Id, string Stem, string? Old, string Text, List<(string Key, string Text)> Gaps);

    /// `Gaps`: the keys of the questions added to GapsFile with it; null when the note couldn't be
    /// written, so the meeting stays waiting and the next try (Retry) adds them.
    abstract record Outcome
    {
        public sealed record Wrote(string Id, string Name, List<string>? Gaps) : Outcome;
        public sealed record Unchanged(string Id, List<string>? Gaps) : Outcome;
        public sealed record Stopped(Problem Problem) : Outcome;
    }

    /// Renders what is settled here, on the UI thread; writes it on the worker.
    void Flush(bool fromMeeting)
    {
        if (!On || Folder is not { } folder) return;
        if (writing) { again = true; againFromMeeting |= fromMeeting; return; }
        if (State.Folder != folder) State = new Index { Folder = folder, Pending = State.Pending };
        var jobs = new List<Job>();
        foreach (var id in State.Pending.ToList())
        {
            if (store.Get(id) is not { } s) { State.Pending.Remove(id); continue; }
            if (!Ready(s) || Settling(id)) continue;
            var gaps = FolderExportFormat.Gaps(s).Where(g => !State.Gaps.Contains(g.Key)).ToList();
            jobs.Add(new Job(id, FolderExportFormat.Stem(s), State.Files.GetValueOrDefault(id), FolderExportFormat.Document(s), gaps));
        }
        SaveIndex();
        if (jobs.Count == 0) return;
        writing = true;
        var ours = new Dictionary<string, string>(State.Files);
        Enqueue(() =>
        {
            var outcomes = Write(jobs, folder, ours);
            Post(() => Apply(outcomes, folder, fromMeeting));
        });
    }

    void Apply(List<Outcome> outcomes, string folder, bool fromMeeting)
    {
        writing = false;
        if (State.Folder == folder)
        {
            Problem? stopped = null;
            foreach (var o in outcomes)
            {
                switch (o)
                {
                    case Outcome.Wrote w:
                        State.Files[w.Id] = w.Name;
                        State.LastFile = w.Name;
                        State.LastAt = DateTimeOffset.Now;
                        Gapped(w.Id, w.Gaps);
                        break;
                    case Outcome.Unchanged u: Gapped(u.Id, u.Gaps); break;
                    case Outcome.Stopped p: stopped = p.Problem; break;
                }
            }
            SaveIndex();
            Trouble = stopped;
            Log.Debug($"folder export: {outcomes.Count(o => o is Outcome.Wrote)} written, {outcomes.Count(o => o is Outcome.Unchanged)} unchanged{(stopped is null ? "" : $", stopped: {stopped.Kind}")}");
            if (stopped is null) notified = false;
            // Told once the meeting has settled (its Settled flush comes back here): the tray shows one
            // notification at a time, and 纪要整理好了 a second later would replace this one.
            if (stopped?.Kind == Kind.Denied && fromMeeting && !notified && !State.Pending.Any(Settling))
            {
                notified = true;
                if (FolderExportFormat.Protected(folder)) Log.Debug("folder export: denied in a protected folder, Windows says so itself");
                else NotifyDenied?.Invoke();
            }
            Changed?.Invoke();
        }
        if (again)
        {
            var m = againFromMeeting;
            again = againFromMeeting = false;
            Flush(m);
        }
    }

    /// The meeting is written; done, unless its questions didn't reach the gaps note.
    void Gapped(string id, List<string>? gaps)
    {
        if (gaps is null) return;
        State.Pending.Remove(id);
        State.Gaps.AddRange(gaps);
    }

    static bool Same(string? a, string? b) => a is not null && b is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// On the worker. Stops at the first problem: the rest would fail the same way.
    static List<Outcome> Write(List<Job> jobs, string folder, Dictionary<string, string> ours)
    {
        if (Ensure(folder) is { } p) return [new Outcome.Stopped(p)];
        var output = new List<Outcome>();
        // After its meeting's file, so the line can link it. A gaps note that can't be written now
        // (open in another program) gives null: the meeting stays waiting and is tried again.
        List<string>? Gapped(Job job, string name)
        {
            if (job.Gaps.Count == 0) return [];
            try
            {
                AppendGaps(folder, job.Gaps.Select(g => FolderExportFormat.GapLine(g.Text, name)));
                return job.Gaps.Select(g => g.Key).ToList();
            }
            catch (Exception e) { Log.Debug($"folder export: gaps not written ({e.GetType().Name})"); return null; }
        }
        foreach (var job in jobs)
        {
            // Windows names ignore case: "周会.md" and "周会.MD" are one file.
            var mine = new HashSet<string>(ours.Where(o => o.Key != job.Id).Select(o => o.Value), StringComparer.OrdinalIgnoreCase);
            var name = FolderExportFormat.FileName(job.Stem, candidate =>
            {
                if (Same(candidate, job.Old)) return false;
                var at = Path.Combine(folder, candidate);
                return mine.Contains(candidate) || File.Exists(at) || Directory.Exists(at);
            });
            var path = Path.Combine(folder, name);
            if (Same(name, job.Old))
            {
                try { if (File.Exists(path) && File.ReadAllText(path) == job.Text) { output.Add(new Outcome.Unchanged(job.Id, Gapped(job, name))); continue; } }
                catch (Exception) { } // unreadable: written again below, which says what is wrong
            }
            try { WriteAtomically(path, job.Text); }
            catch (Exception e)
            {
                output.Add(new Outcome.Stopped(Classify(e, folder)));
                return output;
            }
            // Renamed: the old file goes, only if it is the one Arara wrote.
            if (job.Old is { } old && !Same(old, name)) try { File.Delete(Path.Combine(folder, old)); } catch (Exception) { }
            ours[job.Id] = name;
            output.Add(new Outcome.Wrote(job.Id, name, Gapped(job, name)));
        }
        return output;
    }

    /// Lines added at the end of the gaps note, the header first when it is new. What the user
    /// wrote or checked there stays as it is.
    static void AppendGaps(string folder, IEnumerable<string> lines)
    {
        var path = Path.Combine(folder, FolderExportFormat.GapsFile);
        var text = File.Exists(path) ? File.ReadAllText(path) : FolderExportFormat.GapsHeader;
        if (text.Length > 0 && !text.EndsWith('\n')) text += "\n";
        WriteAtomically(path, text + string.Concat(lines));
    }

    /// A hidden temporary file in the same folder, then moved over the old one: a vault or a sync
    /// client never sees half a file.
    static void WriteAtomically(string path, string text)
    {
        var tmp = Path.Combine(Path.GetDirectoryName(path)!, $".arara-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch (Exception) { }
            throw;
        }
    }

    /// The folder exists, or is made when only it is missing (never on a drive that isn't there).
    static Problem? Ensure(string folder)
    {
        if (Directory.Exists(folder)) return null;
        if (File.Exists(folder) || FolderExportFormat.Parent(folder) is not { } parent || !Directory.Exists(parent)) return new Problem(Kind.Missing);
        try { Directory.CreateDirectory(folder); return null; }
        catch (Exception e) { return Classify(e, folder); }
    }

    /// Writes and removes a hidden file: the check after choosing a folder.
    public static Problem? Probe(string folder)
    {
        if (Ensure(folder) is { } p) return p;
        var file = Path.Combine(folder, ".arara-check");
        try
        {
            File.WriteAllBytes(file, []);
            try { File.Delete(file); } catch (Exception) { }
            return null;
        }
        catch (Exception e) { return Classify(e, folder); }
    }

    /// Access denied is the same error whether controlled folder access or the folder's permissions
    /// said no. A file held open by a sync client is an IOException: just "not saved", tried again.
    static Problem Classify(Exception e, string folder)
    {
        if (e is UnauthorizedAccessException) return new Problem(Kind.Denied);
        if (e is DirectoryNotFoundException or DriveNotFoundException || !Directory.Exists(folder)) return new Problem(Kind.Missing);
        return new Problem(Kind.Failed, e.Message);
    }

    void SaveIndex()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(indexPath)!);
            var tmp = indexPath + ".tmp";
            File.WriteAllText(tmp, Json.Write(State), new UTF8Encoding(false));
            File.Move(tmp, indexPath, overwrite: true);
        }
        catch (Exception e) { Log.Debug($"folder export: index not saved ({e.GetType().Name})"); }
    }
}
