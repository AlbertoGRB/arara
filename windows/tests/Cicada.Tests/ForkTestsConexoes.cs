// Tests for the Copiloto de Conversa fork's Conexões page (005, Primeiros Passos / Conexões):
// everything a call needs in one list, green, yellow or red, each with where it is fixed.
using Cicada;
using static Cicada.Connections;

static partial class Tests
{
    /// Alberto's set-up as it is: OpenAI hears, answers and speaks, Ling is the reserve.
    static Facts Ready005() => new()
    {
        Hear = new("OpenAI", Key.Ok), HearReserve = new("Ling", Key.Ok),
        Suggest = new("OpenAI", Key.Ok), SuggestReserve = new("Ling", Key.Ok),
        Voice = "OpenAI · marin", VoiceService = new("OpenAI", Key.Ok), OwnVoiceRecorded = true,
        Speak = true, Speakers = "Alto-falantes (Realtek)", Mic = "Microfone (GK71)", VoiceOut = "CABLE Input", VoiceOutIsCable = true, CableInstalled = true,
        VaultOn = true, Vault = "Alberto", VaultNotes = 39, Profile = true,
        ExportOn = true, ExportFolder = "Alberto › Cicada",
    };

    static Row Get005(Facts f, string id) => Build(f).Single(r => r.Id == id);

    public static void EverythingACallNeedsIsOnOnePage()
    {
        var rows = Build(Ready005());
        Equal("hear,suggest,base,call,mic,voice,out,export", string.Join(",", rows.Select(r => r.Id)), "in the order a call uses them");
        Check(rows.All(r => r.State == State.Ok), "all green: " + string.Join(" | ", rows.Where(r => r.State != State.Ok).Select(r => r.Detail)));
        Equal("Tudo pronto para a chamada", Summary(rows), "the line over them");
        Equal("OpenAI · chave conferida · reserva: Ling", rows[0].Detail, "the service and its reserve");
        Equal("Cofre «Alberto» · 39 notas e o profile.md", Get005(Ready005(), "base").Detail, "the base");
        Check(Get005(Ready005(), "out").Detail.Contains("CABLE Output"), "what to pick in the call");
        Check(rows.All(r => r.Page is "ai" or "base" or "speak" or "privacy" or "onboarding:1"), "each row says where it is fixed");
    }

    public static void AKeyThatFailsIsRedUnlessTheReserveCovers()
    {
        var noKey = Ready005() with { Suggest = new("OpenAI", Key.None), SuggestReserve = null };
        Equal(State.Fail, Get005(noKey, "suggest").State, "no key, no reserve: red");
        Equal("Falta a chave da OpenAI", Get005(noKey, "suggest").Detail, "says which key");
        Equal("Falta 1 coisa para a chamada", Summary(Build(noKey)), "counted");

        var covered = Ready005() with { Hear = new("OpenAI", Key.Failed, Problem(AICheck.Reason.NoCredit)) };
        var hear = Get005(covered, "hear");
        Equal(State.Warn, hear.State, "the reserve covers: yellow");
        Equal("OpenAI: sem crédito na conta · reserva: Ling, que cobre por enquanto", hear.Detail, "why, and who covers");

        var both = Ready005() with { Hear = new("OpenAI", Key.Failed, "a chave foi recusada"), HearReserve = new("Ling", Key.None) };
        Equal(State.Fail, Get005(both, "hear").State, "a reserve without a key covers nothing");
        Check(Get005(both, "hear").Detail.EndsWith("reserva: Ling (sem chave)"), Get005(both, "hear").Detail);

        Equal(State.Warn, Get005(Ready005() with { Suggest = new("OpenAI", Key.Unchecked) }, "suggest").State, "not checked yet: yellow");
        Equal(State.Warn, Get005(Ready005() with { Suggest = new("OpenAI", Key.Busy, "ocupada agora") }, "suggest").State, "busy passes by itself: yellow");
        Equal("Pronto, com 1 aviso", Summary(Build(Ready005() with { ExportOn = false })), "a warning alone");
    }

    public static void TheBaseNeedsTheVaultOrTheProfile()
    {
        Equal(State.Warn, Get005(Ready005() with { VaultOn = false }, "base").State, "vault off, profile there: yellow");
        Equal("Cofre desligado; só o profile.md", Get005(Ready005() with { VaultOn = false }, "base").Detail, "says what is left");
        var none = Get005(Ready005() with { Vault = null, Profile = false }, "base");
        Equal(State.Fail, none.State, "no vault, no profile: red");
        Check(none.Detail.StartsWith("Nenhum cofre do Obsidian encontrado e sem profile.md"), none.Detail);
        Equal(State.Warn, Get005(Ready005() with { VaultNotes = 0 }, "base").State, "a vault with no notes in the folders: yellow with the profile");
        Equal("Cofre «Alberto» · 1 nota", Get005(Ready005() with { VaultNotes = 1, Profile = false }, "base").Detail, "one note");
    }

    public static void TheSoundAndTheVoiceSayWhatIsWrong()
    {
        Equal(State.Fail, Get005(Ready005() with { Speakers = null }, "call").State, "no speakers: nothing to hear");
        var cable = Get005(Ready005() with { Speakers = "CABLE Input", SpeakersAreCable = true }, "call");
        Check(cable.State == State.Fail && cable.Page == "speak" && cable.Detail.Contains("você não ouve a chamada"), cable.Detail);

        var off = Ready005() with { Speak = false, Mic = null, VoiceOut = null };
        Check(new[] { "mic", "voice", "out" }.All(id => Get005(off, id).State == State.Warn), "interpretation off: the mic, voice and output only warn");
        Equal(State.Fail, Get005(Ready005() with { Mic = null }, "mic").State, "interpretation on and no mic: red");
        Equal(State.Fail, Get005(Ready005() with { VoiceOut = null, VoiceOutIsCable = false }, "out").State, "no cable, no output: red");
        var headset = Get005(Ready005() with { VoiceOut = "Fones (USB)", VoiceOutIsCable = false }, "out");
        Check(headset.State == State.Warn && headset.Detail == "Fones (USB) · a voz sai aqui, não na chamada; para a outra pessoa ouvir, escolha CABLE Input", $"another output: only the user hears it: {headset.Detail}");
        Check(Get005(Ready005() with { VoiceOut = "Fones (USB)", VoiceOutIsCable = false, CableInstalled = false }, "out").Detail.EndsWith("instale o VB-Cable"), "no cable yet: install it");

        var own = Ready005() with { Voice = "sua voz", VoiceIsOwn = true, OwnVoiceRecorded = false };
        Equal(State.Fail, Get005(own, "voice").State, "the own voice, never recorded: red");
        var slow = Get005(Ready005() with { OwnVoiceLanguages = ["en"] }, "voice");
        Check(slow.State == State.Warn && slow.Detail == "OpenAI · marin · en com a sua voz, que leva de 3 a 8 s para começar", $"a language set apart to the slow voice: {slow.Detail}");
        Equal(State.Fail, Get005(Ready005() with { VoiceService = new("OpenAI", Key.None) }, "voice").State, "the voice's service has no key");
    }

    public static void TheRecordInTheVaultIsChecked()
    {
        Equal(State.Ok, Get005(Ready005(), "export").State, "on and written");
        var bad = Get005(Ready005() with { ExportProblem = "a pasta não existe mais" }, "export");
        Check(bad.State == State.Fail && bad.Detail == "Alberto › Cicada: a pasta não existe mais", bad.Detail);
        Equal(State.Warn, Get005(Ready005() with { ExportOn = false }, "export").State, "off: yellow, the calls stay only in the app");
    }
}
