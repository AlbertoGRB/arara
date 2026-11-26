using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Cicada;

/// A suggested answer (spec 002): the other side's question in Portuguese, 3–5 short points made
/// only of the profile's facts, and whether the profile covers the question at all.
public sealed record Suggestion(string QuestionPt, IReadOnlyList<string> Points, bool OutsideProfile, double Seconds);

/// When the other side has finished a question. A line knows when it started, not when it ended,
/// so the engine counts the silence from when the line arrived; it arrives after the segmenter
/// already heard the pause at the end of the speech.
public static class TurnEnd
{
    static readonly Regex Opener = new(
        @"^\s*(?:(?:so|and|ok|okay|well|alright|right|now|y|entonces|bueno|pues|et|alors|donc|bon)[,\s]+)*" +
        @"(?:tell me|can you|could you|would you|do you|did you|have you|are you|what|how|why|when|where|which|who|walk me|describe|explain|" +
        @"podrías|podría|puedes|cuéntame|cuénteme|qué|cómo|por qué|cuándo|dónde|cuál|" +
        @"pouvez-vous|pourriez-vous|parlez-moi|racontez-moi|qu['’]est-ce|est-ce que|quel|quelle|quels|quelles|comment|pourquoi|quand|où|avez-vous)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// The last sentence ends with a question mark, has a "¿", or starts the way a question does
    /// in English, Spanish or French ("Tell me about…" has no mark).
    public static bool LooksLikeQuestion(string text)
    {
        var sentences = Regex.Split(text.Trim(), @"(?<=[.!?。？])\s+").Where(s => s.Trim().Length > 0).ToList();
        if (sentences.Count == 0) return false;
        var last = sentences[^1].Trim();
        return last.EndsWith('?') || last.EndsWith('？') || last.Contains('¿') || Opener.IsMatch(last);
    }

    /// `silent`: seconds since the line arrived with no new speech after it.
    public static bool QuestionDone(string text, double silent, double pause) => silent >= pause && LooksLikeQuestion(text);
}

/// The conversation the model sees: the newest lines of both sides that fit in `maxChars`, in
/// their order, never cut. The newest line is always there, even when it alone is longer.
public static class ConversationWindow
{
    public static IReadOnlyList<TranscriptLine> Take(IReadOnlyList<TranscriptLine> all, int maxChars = 6000)
    {
        var picked = new List<TranscriptLine>();
        var used = 0;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            var size = all[i].Src.Length;
            if (picked.Count > 0 && used + size > maxChars) break;
            picked.Add(all[i]);
            used += size;
        }
        picked.Reverse();
        return picked;
    }
}
