// Tests for spec 020 (chaves e tema nos primeiros passos): every key in one step, the functions
// set from the keys that passed, and the colours following Windows unless the user picks one.
using Arara;

static partial class Tests
{
    static readonly KeyPlan.Slots Defaults020 = KeyPlan.Slots.Of(new AppSettings());

    static KeyPlan.Slots Plan020(params string[] ok) => KeyPlan.Build(ok, Defaults020, keep: false);

    public static void OnlyOpenAIHearsSuggestsAndSpeaks()
    {
        var p = Plan020("openai");
        Equal(new KeyPlan.Slots("openai", "", "openai", "", "", ""), p, "OpenAI alone: no reserves, Windows' voice behind marin");
        Equal("Ouvir: OpenAI, sem reserva|Sugestões: OpenAI, sem reserva|Voz: OpenAI marin, reserva voz do Windows",
            string.Join("|", KeyPlan.Lines(p, ["openai"]).Select(l => $"{l.Function}: {l.Text}")), "the summary");
    }

    public static void OnlyLingHearsAndWrites()
    {
        var p = Plan020("ling");
        Equal(new KeyPlan.Slots("ling", "", "ling", "", "", ""), p, "Ling alone");
        Equal("Ling, reserva voz do Windows", KeyPlan.Lines(p, ["ling"])[2].Text, "Ling's own voice");
    }

    public static void OpenAIAndLingBackEachOtherUp()
    {
        var p = Plan020("ling", "openai");
        Equal(new KeyPlan.Slots("openai", "ling", "openai", "ling", "", VoiceCatalog.CloneId), p, "OpenAI first, Ling behind it");
        Equal("OpenAI marin, reserva sua voz, depois de gravar", KeyPlan.Lines(p, ["ling", "openai"])[2].Text, "the cloned voice waits for a recording");
    }

    public static void ElevenLabsSpeaksWithOpenAIBehind()
    {
        var p = Plan020("openai", "elevenlabs");
        Equal(VoiceCatalog.ElevenPrefix, p.VoiceMain, "the account's first voice");
        Equal("openai:marin", p.VoiceBackup, "OpenAI's voice behind it");
        Equal("ElevenLabs, reserva OpenAI marin", KeyPlan.Lines(p, ["openai", "elevenlabs"])[2].Text, "summary");
        var ling = Plan020("ling", "elevenlabs");
        Equal((VoiceCatalog.ElevenPrefix, ""), (ling.VoiceMain, ling.VoiceBackup), "no OpenAI: Windows behind ElevenLabs");
    }

    public static void TheWritersBackTheSuggestionsInOrder()
    {
        var p = Plan020("claude", "openai", "gemini");
        Equal(("openai", "gemini"), (p.SuggestMain, p.SuggestBackup), "OpenAI, then the first writer that passed");
        Equal("OpenAI, reserva Gemini", KeyPlan.Lines(p, ["claude", "openai", "gemini"])[1].Text, "summary");
    }

    public static void NothingThatHearsCannotContinue()
    {
        Check(!KeyPlan.CanListen(["gemini", "elevenlabs"], "ling"), "a writer and a voice don't hear a call");
        Check(KeyPlan.CanListen(["ling"], "ling") && KeyPlan.CanListen(["openai"], "ling"), "OpenAI or Ling");
        Check(KeyPlan.CanListen(["openrouter"], "openrouter"), "another service in use that hears, chosen on purpose");
        Equal("falta a chave da OpenAI ou do Ling", KeyPlan.Lines(Plan020("gemini"), ["gemini"])[0].Text, "what's missing");
    }

    public static void AnotherServiceInUseStaysWhileItsKeyWorks()
    {
        var p = KeyPlan.Build(["openrouter", "openai"], Defaults020 with { Hear = "openrouter" }, keep: false);
        Equal(("openrouter", "openai"), (p.Hear, p.HearBackup), "OpenRouter hears, OpenAI behind it");
    }

    public static void OpenedAgainTheChoicesStay()
    {
        var mine = new KeyPlan.Slots("ling", "", "gemini", "claude", VoiceCatalog.CloneId, "openai:cedar");
        var p = KeyPlan.Build(["ling", "openai", "gemini", "claude"], mine, keep: true);
        Equal(new KeyPlan.Slots("ling", "openai", "gemini", "claude", VoiceCatalog.CloneId, "openai:cedar"), p, "only the empty reserve filled");
        var broken = KeyPlan.Build(["openai"], mine with { SuggestMain = "deepseek" }, keep: true);
        Equal(("openai", "openai"), (broken.Hear, broken.SuggestMain), "a principal whose key fails gives way");
        var eleven = KeyPlan.Build(["openai"], mine with { VoiceMain = VoiceCatalog.ElevenPrefix }, keep: true);
        Equal("", eleven.VoiceMain, "ElevenLabs without its key: the service's voice");
    }

    public static void TheKeysStartSaysWhoseItIs()
    {
        Equal("claude", KeyPlan.Whose("sk-ant-api03-x"), "Anthropic");
        Equal("gemini", KeyPlan.Whose(" AIzaSyX "), "Google, trimmed");
        Equal("elevenlabs", KeyPlan.Whose("sk_0123"), "ElevenLabs");
        Equal("openai", KeyPlan.Whose("sk-proj-abc"), "OpenAI project key");
        Equal("openai", KeyPlan.Whose("sk-svcacct-abc"), "OpenAI service account");
        Equal("openrouter", KeyPlan.Whose("sk-or-v1-abc"), "OpenRouter");
        Equal("zenmux", KeyPlan.Whose("sk-payg-abc"), "ZenMux");
        Check(KeyPlan.Whose("sk-0123abcd") is null, "a plain sk- could be OpenAI, Ling or DeepSeek");
        Check(KeyPlan.Whose("sk-admin-abc") is null, "OpenAI's admin key can't call models");
    }

    public static void TheThemeFollowsWindowsUnlessChosen()
    {
        Check(ThemeChoice.IsDark("system", windowsLight: false) && !ThemeChoice.IsDark("system", windowsLight: true), "the same as Windows");
        Check(ThemeChoice.IsDark("dark", windowsLight: true) && !ThemeChoice.IsDark("light", windowsLight: false), "a choice wins");
        Equal("system", ThemeChoice.Parse("purple"), "anything else is Windows'");
        Equal("system", new AppSettings().Theme, "a new install follows Windows");
        new AppSettings { Theme = "dark" }.Save();
        try { Equal("dark", AppSettings.Load().Theme, "kept across a restart"); }
        finally { File.Delete(Paths.Settings); }
    }
}
