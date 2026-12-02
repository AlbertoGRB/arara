using System.Text.Json.Serialization;

namespace Arara;

// The meeting record, field for field the Mac app's `session.json` (SessionStore.swift, Notes.swift),
// so a record moves between the two unchanged. Properties are declared in ordinal key order because
// the Mac writes sorted keys; nulls are left out, as Swift leaves out nil optionals.

public sealed class TranscriptLine
{
    [JsonPropertyName("dst")] public string? Dst { get; set; }
    [JsonPropertyName("dstLang")] public string DstLang { get; set; } = "";
    /// Words the AI service fixed (Correction); `src` stays what was heard. Absent when none.
    [JsonPropertyName("fixes")] public List<LineFix>? Fixes { get; set; }
    /// "h<n>-<segment>" for heard lines, "m<n>" for the user's own.
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// "them" (system audio) or "me" (microphone).
    [JsonPropertyName("speaker")] public string Speaker { get; set; } = "them";
    [JsonPropertyName("src")] public string Src { get; set; } = "";
    [JsonPropertyName("srcLang")] public string SrcLang { get; set; } = "";
    /// Seconds from the start of the session.
    [JsonPropertyName("t")] public double T { get; set; }
    /// 电脑和会议室: "room" when the room mic heard it; absent for the computer's audio (and older records).
    [JsonPropertyName("via")] public string? Via { get; set; }
    /// Whose voice it is (VoiceClusterer): the same id for the same person all call long.
    [JsonPropertyName("voice")] public int? Voice { get; set; }

    /// What the line says once its fixes are in: shown, searched, exported and read by the notes.
    [JsonIgnore] public string Shown => Fixes is { Count: > 0 } f ? Correction.Apply(f, Src).Text : Src;

    /// Shallow: Fixes is shared, so it is only ever replaced with a new list, never changed in place.
    public TranscriptLine Copy() => (TranscriptLine)MemberwiseClone();
}

/// A word the AI service said speech recognition got wrong in a finished line ("莫拉" → "Morpho"),
/// field for field the Mac's LineFix. The flags are written only when true, as Swift leaves out nil.
public sealed record LineFix
{
    /// Waiting for the user (a name sound can't check): not applied until confirmed.
    [JsonPropertyName("ask")] public bool? Ask { get; init; }
    [JsonPropertyName("from")] public string From { get; init; } = "";
    /// The user said no (改回 or 不对): kept so the same line isn't fixed that way again.
    [JsonPropertyName("off")] public bool? Off { get; init; }
    [JsonPropertyName("to")] public string To { get; init; } = "";
    /// The user's own: said 对, or wrote it (改这句…). A later pass never drops or overrides it.
    [JsonPropertyName("user")] public bool? User { get; init; }

    public LineFix() { }
    public LineFix(string from, string to, bool ask = false, bool off = false, bool user = false)
    {
        From = from; To = to; Ask = ask ? true : null; Off = off ? true : null; User = user ? true : null;
    }

    [JsonIgnore] public bool Applied => Ask != true && Off != true;
}

/// Fork (spec 009): one answer of the call, or why there was none. `T` is when the question was
/// said (seconds from the start, as a line's), `Notes` the vault notes its pieces came from.
public sealed class SuggestionRecord
{
    [JsonPropertyName("answer")] public string? Answer { get; set; }
    /// Spec 024: the service that wrote it (its provider id), so the panel says when the reserve did.
    [JsonPropertyName("by")] public string? By { get; set; }
    [JsonPropertyName("heard")] public string Heard { get; set; } = "";
    /// Spec 012: the line the question was said in, so the file names who asked (by the name the
    /// voice has when it is written). Absent in older records.
    [JsonPropertyName("line")] public string? Line { get; set; }
    /// Fase 6: there was no profile.md when it was answered, so the file doesn't say "só o perfil".
    [JsonPropertyName("noProfile")] public bool NoProfile { get; set; }
    [JsonPropertyName("notes")] public List<string>? Notes { get; set; }
    [JsonPropertyName("outside")] public bool Outside { get; set; }
    [JsonPropertyName("problem")] public string? Problem { get; set; }
    [JsonPropertyName("question")] public string Question { get; set; } = "";
    [JsonPropertyName("seconds")] public double Seconds { get; set; }
    /// Spec 024: the notes' pieces sent with the question, already filtered (VaultBase.Clean), at
    /// most UsageReport.Kept characters; null when none went.
    [JsonPropertyName("sent")] public string? Sent { get; set; }
    [JsonPropertyName("t")] public double T { get; set; }
}

public sealed class VoiceGuess
{
    [JsonPropertyName("evidence")] public string Evidence { get; set; } = "";
    /// Spec 013: the name came from the meeting app's window (its captions or its list), which
    /// stays on the PC: no AI gets it.
    [JsonPropertyName("meeting")] public bool Meeting { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// Spec 012: the name as the person said it, when the meeting's list wrote it longer ("Maria" →
    /// "Maria Silva"); what the AI already heard.
    [JsonPropertyName("said")] public string? Said { get; set; }

    /// The name an AI may get: what the person said, never what was read from the window.
    [JsonIgnore] public string? ForAi => Meeting ? null : Said ?? Name;
}

/// Fork (spec 015): which preparation a meeting had, kept by name too, so the list still says it
/// after the preparation is deleted.
public sealed class SessionPrep
{
    [JsonPropertyName("company")] public string Company { get; set; } = "";
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("role")] public string Role { get; set; } = "";
}

public sealed class Session
{
    [JsonPropertyName("endedAt")] public DateTimeOffset? EndedAt { get; set; }
    [JsonPropertyName("hasAudio")] public bool HasAudio { get; set; }
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    /// Mac: an imported file still being transcribed. Kept so a Mac record round-trips.
    [JsonPropertyName("importing")] public bool? Importing { get; set; }
    [JsonPropertyName("lines")] public List<TranscriptLine> Lines { get; set; } = [];
    [JsonPropertyName("notes")] public MeetingNotes? Notes { get; set; }
    /// Fork (spec 013): the people the meeting app listed, in the order they were first seen.
    [JsonPropertyName("participants")] public List<string>? Participants { get; set; }
    /// Fork (spec 015): the interview preparation in use while it was heard (014), if any.
    [JsonPropertyName("prep")] public SessionPrep? Prep { get; set; }
    [JsonPropertyName("renamed")] public bool? Renamed { get; set; }
    /// Mac: heard through the microphone (会议室模式). Windows doesn't record rooms yet.
    [JsonPropertyName("room")] public bool? Room { get; set; }
    /// Mac: the imported file's name, and where its audio is; Windows doesn't import yet.
    [JsonPropertyName("sourceFile")] public string? SourceFile { get; set; }
    [JsonPropertyName("sourcePath")] public string? SourcePath { get; set; }
    [JsonPropertyName("startedAt")] public DateTimeOffset StartedAt { get; set; }
    /// Fork (spec 009): every answer the call got, so its file in the vault keeps them too.
    [JsonPropertyName("suggestions")] public List<SuggestionRecord>? Suggestions { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    /// Fork (spec 024): what the meeting spent with the AI services; absent before it.
    [JsonPropertyName("usage")] public MeetingUsage? Usage { get; set; }
    [JsonPropertyName("voiceGuesses")] public Dictionary<string, VoiceGuess>? VoiceGuesses { get; set; }
    [JsonPropertyName("voiceNames")] public Dictionary<string, string>? VoiceNames { get; set; }

    /// Keys a newer Mac (or port) added that this version doesn't know: written back as read, so
    /// opening a record here never loses them. They go after the known keys rather than in order.
    [JsonExtensionData] public Dictionary<string, System.Text.Json.JsonElement>? Unknown { get; set; }

    [JsonIgnore] public TimeSpan Duration => (EndedAt ?? DateTimeOffset.Now) - StartedAt;
}

/// Written by Ling while the meeting runs, rewritten over the whole transcript when it ends.
public sealed class MeetingNotes
{
    [JsonPropertyName("conclusions")] public List<NoteItem> Conclusions { get; set; } = [];
    /// How many transcript lines these notes cover.
    [JsonPropertyName("covered")] public int Covered { get; set; }
    [JsonPropertyName("final")] public bool Final { get; set; }
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("terms")] public List<NoteTerm> Terms { get; set; } = [];
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("todos")] public List<NoteItem> Todos { get; set; } = [];
    [JsonPropertyName("topics")] public List<NoteTopic> Topics { get; set; } = [];
    [JsonPropertyName("updatedAt")] public DateTimeOffset? UpdatedAt { get; set; }

    [JsonIgnore] public bool IsEmpty => Summary.Length == 0 && Topics.Count == 0;
}

public sealed class NoteTopic
{
    [JsonPropertyName("fishbone")] public Fishbone? Fishbone { get; set; }
    /// When each point was said (its first evidence line), parallel to Points.
    [JsonPropertyName("pointTimes")] public List<double?>? PointTimes { get; set; }
    [JsonPropertyName("points")] public List<string> Points { get; set; } = [];
    [JsonPropertyName("start")] public double Start { get; set; }
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";

    public double? PointTime(int i) => PointTimes is { } p && i < p.Count ? p[i] : null;
}

public sealed class Fishbone
{
    [JsonPropertyName("branches")] public List<FishboneBranch> Branches { get; set; } = [];
    [JsonPropertyName("question")] public string Question { get; set; } = "";
}

public sealed class FishboneBranch
{
    [JsonPropertyName("detail")] public string Detail { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    /// How many transcript lines back this branch; 0 is shown as weak.
    [JsonPropertyName("support")] public int Support { get; set; }
    [JsonPropertyName("t")] public double? T { get; set; }
}

public sealed class NoteItem
{
    [JsonPropertyName("owner")] public string? Owner { get; set; }
    [JsonPropertyName("support")] public int Support { get; set; }
    /// When it was said (first evidence line).
    [JsonPropertyName("t")] public double? T { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; } = "";

    /// The owner as stored ("你", "对方", "说话人2" or a name) in the UI language.
    [JsonIgnore]
    public string? OwnerShown => Owner switch
    {
        null or "" => null,
        "你" or "对方" or "未识别" => Strings.L(Owner),
        _ when Owner.StartsWith("说话人", StringComparison.Ordinal) && int.TryParse(Owner[3..].Trim(), out var n) => Strings.LF("说话人 %lld", n),
        _ => Owner,
    };

    /// The to-do with its owner after it: "（对方）" in Chinese, " (Them)" in English.
    [JsonIgnore]
    public string WithOwner => Text + (OwnerShown is { } o ? Strings.LF("待办的负责人 %@", o) : "");
}

/// A name or term as the notes settled on it, and how speech recognition heard it.
public sealed class NoteTerm
{
    [JsonPropertyName("heard")] public List<string> Heard { get; set; } = [];
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";

    /// Corrected spellings first: what a reader can't work out alone.
    public static List<NoteTerm> Ordered(IEnumerable<NoteTerm> terms)
    {
        var list = terms.ToList();
        return [.. list.Where(t => t.Heard.Count > 0), .. list.Where(t => t.Heard.Count == 0)];
    }

    /// The reply's terms in the order they were shown before, new ones after: the model often
    /// returns the same names reshuffled, which would make the chips jump on every update.
    public static List<NoteTerm> KeepingOrder(IReadOnlyList<NoteTerm> old, IReadOnlyList<NoteTerm> next)
    {
        var rank = new Dictionary<string, int>();
        for (var i = 0; i < old.Count; i++) rank.TryAdd(old[i].Name, i);
        return [.. next.Select((t, i) => (t, i)).OrderBy(p => rank.TryGetValue(p.t.Name, out var r) ? r : old.Count + p.i).ThenBy(p => p.i).Select(p => p.t)];
    }
}
