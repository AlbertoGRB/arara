namespace Arara;

/// Fork (spec 020): the first steps take every key at once, and the functions' principal and
/// reserve come from the ones whose check passed. Everything stays changeable in Configurações.
public static class KeyPlan
{
    /// What each function uses, as the settings keep it (AiProvider is the one that hears).
    public sealed record Slots(string Hear, string HearBackup, string SuggestMain, string SuggestBackup, string VoiceMain, string VoiceBackup)
    {
        public static Slots Of(AppSettings s) => new(s.AiProvider, s.HearBackup, s.SuggestMain, s.SuggestBackup, s.VoiceMain, s.VoiceBackup);
    }

    /// The services that hear a call, the one the plan prefers first (Alberto: "OpenAI ouve e fala").
    public static readonly string[] Hearers = ["openai", "ling"];

    /// The keys the first steps ask for, in the page's order.
    public static readonly string[] Offered = ["openai", "ling", "elevenlabs", "gemini", "claude", "deepseek"];

    static readonly string OpenAIVoice = "openai:" + AIProvider.OpenAI.Voices[0].Id;

    /// A call can be heard: OpenAI or Ling passed, or the service in use is another one that hears
    /// (OpenRouter, ZenMux, a custom one) and passed.
    public static bool CanListen(IReadOnlyCollection<string> ok, string inUse) => Hearers.Any(ok.Contains) || ok.Contains(inUse);

    /// What the functions become. `keep` is for the first steps opened again once done: a principal
    /// whose key passed stays as the user left it, a reserve already chosen stays, an empty one is filled.
    public static Slots Build(IReadOnlyCollection<string> ok, Slots now, bool keep)
    {
        bool Ok(string id) => ok.Contains(id);
        string? First(IEnumerable<string> ids, string? not = null) => ids.FirstOrDefault(id => id != not && Ok(id));
        string? Kept(string current, string principal) => keep && current.Length > 0 && current != principal ? current : null;

        // Another service that hears, chosen on purpose (用其他服务), stays while its key works.
        var hear = (keep || !Hearers.Contains(now.Hear)) && Ok(now.Hear) ? now.Hear : First(Hearers) ?? now.Hear;
        var hearBackup = Kept(now.HearBackup, hear) ?? First(Hearers, hear) ?? "";

        var suggest = keep && Ok(now.SuggestMain) ? now.SuggestMain : First(AIServices.Writers) ?? now.SuggestMain;
        var suggestBackup = Kept(now.SuggestBackup, suggest) ?? First(AIServices.Writers, suggest) ?? "";

        var eleven = Ok(AIProvider.ElevenLabs.Id);
        var elevenNow = now.VoiceMain.StartsWith(VoiceCatalog.ElevenPrefix);
        var voice = keep && (eleven || !elevenNow) ? now.VoiceMain : eleven ? VoiceCatalog.ElevenPrefix : "";
        var voiceBackup = keep && now.VoiceBackup.Length > 0 ? now.VoiceBackup
            : voice.StartsWith(VoiceCatalog.ElevenPrefix) ? (Ok("openai") ? OpenAIVoice : "")
            // The user's own voice is cloned on Ling: it waits for a recording, Windows' speaks till then.
            : hear == "openai" && Ok("ling") ? VoiceCatalog.CloneId : "";
        return new(hear, hearBackup, suggest, suggestBackup, voice, voiceBackup);
    }

    /// "Como fica": each function with its principal and reserve, in the page's words.
    public static IReadOnlyList<(string Function, string Text)> Lines(Slots p, IReadOnlyCollection<string> ok)
    {
        var hear = !CanListen(ok, p.Hear) ? "falta a chave da OpenAI ou do Ling"
            : Name(p.Hear) + (p.HearBackup.Length > 0 && ok.Contains(p.HearBackup) ? $", reserva {Name(p.HearBackup)}" : ", sem reserva");
        var suggest = !ok.Contains(p.SuggestMain) ? "falta a chave de um serviço que escreve"
            : Name(p.SuggestMain) + (p.SuggestBackup.Length > 0 && ok.Contains(p.SuggestBackup) ? $", reserva {Name(p.SuggestBackup)}" : ", sem reserva");
        var voiceMain = p.VoiceMain switch
        {
            var v when v.StartsWith(VoiceCatalog.ElevenPrefix) => "ElevenLabs",
            VoiceCatalog.CloneId => "sua voz",
            VoiceCatalog.SystemId => "Windows",
            var v when v.StartsWith(VoiceCatalog.CloudPrefix) => $"{Name(p.Hear)} {v[VoiceCatalog.CloudPrefix.Length..]}",
            var v when v.StartsWith(VoiceCatalog.MingPrefix) => $"Ling {v[VoiceCatalog.MingPrefix.Length..]}",
            _ when p.Hear == "openai" => $"OpenAI {AIProvider.OpenAI.Voices[0].Id}",
            _ => Name(p.Hear),
        };
        var voiceBackup = p.VoiceBackup switch
        {
            "" => "voz do Windows",
            VoiceCatalog.CloneId => "sua voz, depois de gravar",
            var v when v.Split(':', 2) is [var id, var name] => $"{Name(id)} {name}",
            var v => v,
        };
        return [("Ouvir", hear), ("Sugestões", suggest), ("Voz", $"{voiceMain}, reserva {voiceBackup}")];
    }

    static string Name(string id) => AIProvider.Find(id)?.Name ?? id;

    /// Whose key it is, when its start leaves no doubt; null for a plain `sk-` (OpenAI's older keys,
    /// Ling's and DeepSeek's all look alike). OpenAI's admin keys can't call models, so they say nothing.
    public static string? Whose(string key)
    {
        var k = key.Trim();
        if (k.StartsWith("sk-ant-")) return "claude";
        if (k.StartsWith("AIza")) return "gemini";
        if (k.StartsWith("sk_")) return "elevenlabs";
        if (k.StartsWith("sk-proj-") || k.StartsWith("sk-svcacct-")) return "openai";
        return AICheck.Owner(k)?.Service;
    }
}

/// Fork (spec 020): the app's colours. "system" follows Windows' apps setting, as it changes.
public static class ThemeChoice
{
    public const string System = "system", Light = "light", Dark = "dark";

    public static string Parse(string? theme) => theme is Light or Dark ? theme : System;

    public static bool IsDark(string? theme, bool windowsLight) => Parse(theme) switch
    {
        Dark => true,
        Light => false,
        _ => !windowsLight,
    };
}
