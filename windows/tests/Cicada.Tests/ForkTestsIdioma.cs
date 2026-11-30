// Tests for the Copiloto de Conversa fork's language switch mid-call: my voice answers in the
// language of the other side's last real line (Alberto's choice: "Última pergunta").
using Cicada;

static partial class Tests
{
    public static void TheVoiceFollowsTheLastRealLine()
    {
        var r = new ReplyLanguage();
        Check(r.Heard("en", 6.3, "pt", out var from) && from is null, "the first line sets it");
        Check(!r.Heard("en", 2.9, "pt", out _), "the same language doesn't move it");
        Check(r.Heard("es", 3.3, "pt", out from), "one real line in Spanish moves it at once");
        Equal("en", from, "moved from English");
        Equal("es", r.Current, "the next reply goes out in Spanish");
        Check(r.Heard("en-US", ReplyLanguage.LongLine, "pt", out _), "a line of exactly LongLine counts as real");
        Equal("en-US", r.Current, "regional codes are kept as heard");
        Check(!r.Heard("en", 4, "pt", out _), "en and en-US are the same language");
    }

    public static void AShortWordAloneDoesNotMoveTheVoice()
    {
        var r = new ReplyLanguage();
        r.Heard("en", 5, "pt", out _);
        Check(!r.Heard("es", 0.6, "pt", out _), "one short \"sí\" doesn't move it");
        Equal("en", r.Current, "still English");
        Check(!r.Heard("en", 0.5, "pt", out _), "back in English");
        Check(!r.Heard("es", 0.6, "pt", out _), "a short word after an English one starts over");
        Check(r.Heard("es", 0.9, "pt", out _), "two short ones in a row do");
        Equal("es", r.Current, "now Spanish");
        Check(!r.Heard("fr", 0.7, "pt", out _) && !r.Heard("de", 0.7, "pt", out _), "two short ones in different languages don't");
        Equal("es", r.Current, "still Spanish");
    }

    public static void AHearingGivenAsJsonIsTaken()
    {
        var h = Translator.ParseHeard("{\"LANG\": \"pt\", \"ORIGINAL\": \"Trabalhei com clínicas.\", \"TRANSLATION\": \"I worked with clinics.\"}", "en", "pt", 2);
        Equal("pt", h?.Lang, "the language from the JSON");
        Equal("Trabalhei com clínicas.", h?.Original, "the original");
        Equal("I worked with clinics.", h?.Translation, "the translation");
        var fenced = Translator.ParseHeard("```json\n{\"lang\":\"es\",\"original\":\"Hola.\",\"translation\":\"Olá.\"}\n```", "pt", null, 1);
        Equal("Hola.", fenced?.Original, "in a code block, any case");
        Check(Translator.ParseHeard("{\"LANG\": \"pt\", \"ORIGINAL\": \"\"}", "en", "pt", 2) is null, "an empty original is still nothing");
        Check(Translator.ParseHeard("{not json", "en", "pt", 2) is null, "a broken one is nothing");
        Equal("I worked.", Translator.ParseHeard("LANG: pt\nORIGINAL: Trabalhei.\nTRANSLATION: I worked.", "en", "pt", 2)?.Translation, "the three lines as before");
    }

    public static void MyOwnLanguageNeverMovesTheVoice()
    {
        var r = new ReplyLanguage();
        Check(!r.Heard("pt-BR", 8, "pt", out _), "a colleague's Portuguese before anything else");
        Equal<string?>(null, r.Current, "nothing yet");
        r.Heard("en", 5, "pt", out _);
        Check(!r.Heard("pt", 8, "pt", out _), "Portuguese in an English meeting");
        Equal("en", r.Current, "the voice stays in English");
        Check(!r.Heard("", 3, "pt", out _), "a line with no language");
        Equal("en", SpeakEngine.TargetFor("room", r.Current, "pt"), "the voice's target");
        Equal("en", SpeakEngine.TargetFor("room", r.Current ?? "pt", "pt"), "with only Portuguese heard, English as before");
        r.Reset();
        Equal<string?>(null, r.Current, "a new meeting starts with none");
    }
}
