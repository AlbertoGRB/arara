using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Arara;

/// A model a service recommends, and why: `Note` is a Chinese UI key, localized where shown.
public sealed record AIModel(string Id, string Note = "");

/// One of a service's speech voices; `Gender` is "女" / "男" (a UI key) or "".
public sealed record CloudVoice(string Id, string Gender);

/// One voice of the user's ElevenLabs account (spec 017): ElevenLabs' ready ones and those the user
/// cloned on its site (`Own`).
public sealed record AccountVoice(string Id, string Name, bool Own)
{
    /// `GET /v1/voices`: the cloned ones first, then the rest, each in the account's order.
    public static List<AccountVoice> From(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); } catch (System.Text.Json.JsonException) { return []; }
        static string? S(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        var all = (root?["voices"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
            .Where(v => S(v["voice_id"]) is { Length: > 0 })
            .Select(v => new AccountVoice(S(v["voice_id"])!, S(v["name"]) ?? S(v["voice_id"])!, S(v["category"]) == "cloned"))
            .ToList();
        return [.. all.Where(v => v.Own), .. all.Where(v => !v.Own)];
    }
}

/// The AI services the port can use (the Mac's AIProviders.swift, plus what hears audio). Ling is
/// the reference: Ming hears each stretch of audio and answers language, original and translation
/// in one call, and only Ling clones the user's voice. The others are OpenAI-compatible and hear
/// through an audio-input chat model with the same prompt (tools/audio-probe measured them against
/// Ming, 2026-11: about as accurate, 0.5–2 s slower). The fork adds OpenAI itself (gpt-audio hears,
/// a GPT-5.x model translates, gpt-4o-mini-tts speaks); windows/tests/bench measures it.
///
/// Recommended models come first in every menu and are the defaults. For hearing, the first is the
/// one that wrote nothing for a clip without speech: a made-up line ends up in the notes and, when
/// interpreting, in the room.
public sealed record AIProvider(string Id, string Name, string? Base, string? Site,
    AIModel[] TextModels, AIModel[] HearModels, AIModel[] VoiceModels, CloudVoice[] Voices, bool Clones = false, double Spacing = 0.1,
    bool TextOnly = false, bool JsonMode = true, bool VoiceOnly = false)
{
    public bool HasVoices => VoiceModels.Length > 0;

    static readonly CloudVoice[] GeminiVoices = [new("Kore", "女"), new("Aoede", "女"), new("Charon", "男"), new("Puck", "男")];

    // Ling allows ~2 request starts a second; the aggregators far more.
    public static readonly AIProvider Ling = new("ling", "Ling", "https://api.ant-ling.com/v1/", "https://chat.ant-ling.com/platform/api",
        [new("Ling-3.1-flash", "更准"), new("Ling-3.0-flash", "更快、更省")], [new("Ming-3.0-audio-flash")], [new("Ming-3.0-tts-0.5B")], [],
        Clones: true, Spacing: 0.6);

    public static readonly AIProvider OpenRouter = new("openrouter", "OpenRouter", "https://openrouter.ai/api/v1/", "https://openrouter.ai/settings/keys",
        [new("inclusionai/ling-3.1-flash", "和 Ling 同款"), new("qwen/qwen3.8-flash", "中文好")],
        [new("qwen/qwen3.8-omni-flash", "没人说话时不乱写"), new("google/gemini-3.1-flash-lite", "最快，偶尔把杂音写成字")],
        [new("google/gemini-3.8-flash-tts", "效果和价格最均衡"), new("google/gemini-3.8-flash-lite-tts", "更省")], GeminiVoices);

    public static readonly AIProvider ZenMux = new("zenmux", "ZenMux", "https://zenmux.ai/api/v1/", "https://zenmux.ai/settings/keys",
        [new("inclusionai/ling-3.0-flash", "和 Ling 同款"), new("qwen/qwen3.8-flash", "中文好")],
        [new("qwen/qwen3.8-omni-flash", "没人说话时不乱写"), new("bytedance/doubao-seed-2.0-mini", "更快"), new("google/gemini-3.1-flash-lite", "最快，偶尔把杂音写成字")],
        [new("google/gemini-3.8-flash-tts", "效果和价格最均衡"), new("google/gemini-3.8-flash-lite-tts", "更省")], GeminiVoices);

    /// The fork's service (spec 001): OpenAI end to end, with its own voices. Shape sends what
    /// GPT-5.x accepts. Text models are the bench's candidates; the first is the default.
    public static readonly AIProvider OpenAI = new("openai", "OpenAI", "https://api.openai.com/v1/", "https://platform.openai.com/api-keys",
        [new("gpt-5.4-mini", "更准"), new("gpt-5.4-nano", "更快、更省")], [new("gpt-audio-1.5")], [new("gpt-4o-mini-tts-2025-12-15")],
        [new("marin", "女"), new("cedar", "男"), new("coral", "女"), new("nova", "女"), new("ash", "男"), new("onyx", "男")]);

    /// Any OpenAI-compatible address (a company gateway, Ollama…). Its hear model must take audio
    /// in; voices only when the user names a speech model, else Windows speaks.
    public static readonly AIProvider Custom = new("custom", "其他（兼容 OpenAI）", null, null, [], [], [], []);

    public static readonly AIProvider[] All = [Ling, OpenRouter, ZenMux, OpenAI, Custom];

    // Fork (spec 006): services that only write text, for the suggestions. Neither hears nor
    // speaks here, so they are never the service in use (AiProvider), only a function's.
    // Checked against each one's documentation on 2026-11-26.

    /// Gemini through its OpenAI-compatible address. Reasoning can't be turned off on 3.x and
    /// newer, only kept minimal (Shape); 2.5 Flash is routed to 3.5 Flash-Lite from 2026-12-01.
    public static readonly AIProvider Gemini = new("gemini", "Gemini", "https://generativelanguage.googleapis.com/v1beta/openai/", "https://aistudio.google.com/apikey",
        [new("gemini-3.5-flash-lite", "Mais rápido"), new("gemini-3.8-flash", "Mais preciso")], [], [], [], TextOnly: true);

    /// Claude through Anthropic's OpenAI compatibility layer, which takes no JSON mode (only a
    /// strict schema) and no temperature below 1 on the 5.x models: the prompt asks for JSON.
    public static readonly AIProvider Claude = new("claude", "Claude", "https://api.anthropic.com/v1/", "https://platform.claude.com/settings/keys",
        [new("claude-haiku-5-5", "Mais rápido"), new("claude-sonnet-5", "Mais preciso")], [], [], [], TextOnly: true, JsonMode: false);

    /// DeepSeek's own API (servers in China): thinking is on by default and turned off as on Ling.
    public static readonly AIProvider DeepSeek = new("deepseek", "DeepSeek", "https://api.deepseek.com/", "https://platform.deepseek.com/api_keys",
        [new("deepseek-flash", "Mais rápido"), new("deepseek-v4-pro", "Mais preciso")], [], [], [], TextOnly: true);

    public static readonly AIProvider[] Thinkers = [Gemini, Claude, DeepSeek];

    /// Fork (spec 017): ElevenLabs only speaks, as the voice's principal or reserve. Its voices are
    /// the account's (AccountVoice), read when the key is checked. Checked against its documentation
    /// on 2026-11-29: Flash v2.5 starts in ~100 ms; v4 Turbo speaks more languages.
    public static readonly AIProvider ElevenLabs = new("elevenlabs", "ElevenLabs", "https://api.elevenlabs.io/v1/", "https://elevenlabs.io/app/settings/api-keys",
        [], [], [new("eleven_flash_v2_5", "Mais rápido"), new("eleven_v4_turbo", "Mais idiomas")], [], VoiceOnly: true);

    public static readonly AIProvider[] Speakers = [ElevenLabs];

    /// A service never named is Ling.
    public static AIProvider Named(string? id) => All.FirstOrDefault(p => p.Id == id) ?? Ling;

    /// Any service a function can use, the text-only and voice-only ones too; null for an unknown id.
    public static AIProvider? Find(string? id) => All.Concat(Thinkers).Concat(Speakers).FirstOrDefault(p => p.Id == id);

    /// This computer: a key isn't needed.
    public static bool IsLocal(string hostOrUrl) => Host(hostOrUrl) is "localhost" or "127.0.0.1" or "::1";

    /// This computer or the local network (Ollama, LM Studio, a GPU box at home or work, a Tailscale
    /// address): plain http is allowed and a key isn't needed. Private IPv4 (10/8, 172.16/12,
    /// 192.168/16), link-local, Tailscale's 100.64/10, IPv6 unique and link-local addresses, and
    /// `.local` names.
    public static bool IsNearby(string hostOrUrl)
    {
        var h = Host(hostOrUrl).ToLowerInvariant();
        if (IsLocal(h) || h.EndsWith(".local")) return true;
        var parts = h.Split('.');
        // Exactly four numbers: "10.0.0.5.evil.com" is a name, not a private address.
        if (parts.Length == 4 && parts.All(x => x.Length is > 0 and <= 3 && x.All(char.IsAsciiDigit) && int.Parse(x) <= 255))
        {
            int a = int.Parse(parts[0]), b = int.Parse(parts[1]);
            return a == 10 || a == 192 && b == 168 || a == 169 && b == 254 || a == 172 && b is >= 16 and <= 31 || a == 100 && b is >= 64 and <= 127;
        }
        if (h.Contains(':')) return h.StartsWith("fc") || h.StartsWith("fd") || h.StartsWith("fe80");
        return false;
    }

    static string Host(string hostOrUrl)
    {
        var s = hostOrUrl.Trim();
        var u = s.Contains("://") ? s : "http://" + s;
        return (Uri.TryCreate(u, UriKind.Absolute, out var uri) ? uri.Host : s).Trim('[', ']');
    }

    /// The address as typed, normalized: https, or http only on this computer or the local
    /// network; ends in "/".
    public static string? CustomBase(string? raw)
    {
        var s = (raw ?? "").Trim();
        if (s.Length == 0) return null;
        if (!s.Contains("://")) s = (IsNearby(s) ? "http://" : "https://") + s;
        if (!s.EndsWith('/')) s += "/";
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Host.Length == 0) return null;
        if (u.Scheme == "https") return s;
        return u.Scheme == "http" && IsNearby(u.Host) ? s : null;
    }

    static readonly Regex NotChat = new(@"(embed|whisper|tts|asr|transcribe|dall-e|image|moderation|realtime|sora|search|video|seedance|wan\d)");

    /// Model ids from a `/models` reply, recommended ones first: those that answer in text, and for
    /// `hears` only those that take audio in. ZenMux lists modalities at the top level, OpenRouter
    /// under `architecture`; a service that says nothing keeps everything but obvious non-chat names.
    public static List<string> Catalog(string json, IEnumerable<string> recommended, bool hears)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); } catch (System.Text.Json.JsonException) { root = null; }
        var ids = new List<string>();
        if (root is JsonObject o && o["data"] is JsonArray data)
            foreach (var m in data.OfType<JsonObject>())
            {
                if (Str(m["id"]) is not { Length: > 0 } id || id.EndsWith(":batch")) continue;
                // Gemini may list "models/gemini-…"; requests name the model without it.
                if (id.StartsWith("models/")) id = id["models/".Length..];
                var arch = m["architecture"] as JsonObject;
                var ins = Strs(m["input_modalities"] ?? arch?["input_modalities"]);
                var outs = Strs(m["output_modalities"] ?? arch?["output_modalities"]);
                if (outs.Count > 0 && !outs.Contains("text")) continue;
                if (ins is ["audio"]) continue; // speech-to-text only: no prompt, no translation
                if (hears && !ins.Contains("audio")) continue;
                if (outs.Count == 0 && NotChat.IsMatch(id)) continue;
                ids.Add(id);
            }
        var rec = recommended.ToList();
        return [.. rec, .. ids.Where(i => !rec.Contains(i)).Distinct().Order(StringComparer.Ordinal)];
    }

    static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    static List<string> Strs(JsonNode? n) => n is JsonArray a ? a.Select(Str).OfType<string>().ToList() : [];
}

/// What one call needs to know about the service in use, resolved from settings each time
/// (Settings.swift › aiConfig). `Base` is null for a custom service without a valid address yet;
/// `VoiceModel` null when the service can't speak here. `HearBase` is where the hear model is
/// asked: the service's address, or a custom service's own one for it (null: not a valid address).
///
/// A custom service's notes (实时纪要, 说话人): `NotesModel` another model, and with 另一个服务
/// (`NotesOwnService`) `NotesBase` another server with its own key; null: the same as translation.
/// `NotesBadAddress`: 另一个服务 with an address that can't be used (http to the internet).
public sealed record AIConfig(AIProvider Provider, string? Base, string TextModel, string HearModel,
    string? VoiceModel = null, string? VoiceBase = null, string? CustomVoice = null, string? HearBase = null,
    string? NotesModel = null, string? NotesBase = null, bool NotesOwnService = false, bool NotesBadAddress = false)
{
    /// Notes go somewhere translation doesn't: they get their own check, result, key and start gate.
    public bool NotesApart => Provider.Id == "custom" && (NotesModel is not null || NotesBase is not null || NotesOwnService);

    /// What a notes call is sent with: notes' model at notes' address, the rest as translation.
    public AIConfig ForNotes => !NotesApart ? this : this with { TextModel = NotesModel ?? TextModel, Base = NotesBase ?? Base };

    public bool IsLing => Provider.Id == "ling";
    public bool HasVoices => VoiceModel is not null && VoiceBase is not null;
    /// What the UI and errors call it ("其他（兼容 OpenAI）" is a UI key, localized by the caller).
    public string Name => Provider.Id == "custom" ? Strings.L(Provider.Name) : Provider.Name;

    /// The voices the room can pick from with this service (Ling's are Ming's, in VoiceCatalog).
    public IReadOnlyList<CloudVoice> Voices =>
        !HasVoices || IsLing ? [] : Provider.Id == "custom" ? (CustomVoice is { } v ? [new CloudVoice(v, "")] : []) : Provider.Voices;

    public static AIConfig Default => From(new AppSettings());

    /// The hear model has an address of its own (a custom service's speech server).
    public bool HearElsewhere => HearBase != Base;

    /// Each service turns thinking off its own way (AIConfig.shape on the Mac). A custom service
    /// gets `chat_template_kwargs` (vLLM, SGLang and llama.cpp pass it to the chat template, which
    /// is how Qwen3 turns thinking off); `templateKwargs` false leaves it out for a server that refused it.
    /// gpt-5.1 and newer (5.N, N ≥ 1) and gpt-6 accept "none"; gpt-5, -mini, -nano, -chat and 5.0 answer 400 to it.
    static readonly Regex TakesNoEffort = new(@"^(gpt-6|gpt-5\.[1-9])", RegexOptions.IgnoreCase);
    static readonly Regex ClaudeStopsThinking = new(@"^claude-(haiku-5|sonnet-5$|sonnet-5-\d{8})", RegexOptions.IgnoreCase);

    public void Shape(JsonObject body, int maxTokens, bool templateKwargs = true)
    {
        if (Provider.Id == "openai")
        {
            // GPT-5.x refuses max_tokens and any temperature but 1 (HTTP 400). Chat Completions
            // stores conversations by default on new accounts: never here. A reasoning model
            // thinks before every line unless told not to.
            body["max_completion_tokens"] = maxTokens;
            body["store"] = false;
            if (body["model"]?.GetValue<string>() is { } m && TakesNoEffort.IsMatch(m)) body["reasoning_effort"] = "none";
            return;
        }
        var model = body["model"]?.GetValue<string>() ?? "";
        body["max_tokens"] = maxTokens;
        if (Provider.Id == "claude")
        {
            // No temperature: the 5.x models answer 400 to anything but 1. Haiku 5.5 and Sonnet 5
            // think by default and take "disabled"; Sonnet 5.5 and Opus 5.5 refuse it.
            if (ClaudeStopsThinking.IsMatch(model)) body["thinking"] = new JsonObject { ["type"] = "disabled" };
            return;
        }
        body["temperature"] = 0.2;
        if (IsLing || Provider.Id == "deepseek") body["thinking"] = new JsonObject { ["type"] = "disabled" };
        // Only 2.5 turns reasoning off; 3.x and newer keep it minimal.
        else if (Provider.Id == "gemini") body["reasoning_effort"] = model.StartsWith("gemini-2.5-flash") ? "none" : "minimal";
        else if (Provider.Id is "openrouter" or "zenmux") body["reasoning"] = new JsonObject { ["enabled"] = false };
        else if (Provider.Id == "custom" && templateKwargs) body["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false };
    }

    /// The model thought before answering, which makes every translation slow: a `reasoning_content`
    /// (or `reasoning`) field, reasoning tokens in the usage, or a `<think>` block in the answer.
    /// A server's reasoning parser may put the whole answer in `reasoning_content`, content empty.
    public static bool Thought(JsonNode? root)
    {
        var message = root?["choices"]?[0]?["message"];
        foreach (var k in new[] { "reasoning_content", "reasoning" })
            if (message?[k] is JsonValue v && v.TryGetValue<string>(out var r) && r.Trim().Length > 0) return true;
        if (root?["usage"]?["completion_tokens_details"]?["reasoning_tokens"] is JsonValue n && n.TryGetValue<int>(out var tokens) && tokens > 0) return true;
        return message?["content"] is JsonValue c && c.TryGetValue<string>(out var content) && content.Contains("<think>");
    }

    /// One WAV in a user message: Ming takes a data URL; the others the standard `input_audio`,
    /// except that Qwen's omni models want the data URL inside it (DashScope's form).
    public JsonObject AudioPart(byte[] wav, string model)
    {
        var b64 = Convert.ToBase64String(wav);
        if (IsLing) return new JsonObject { ["type"] = "audio_url", ["audio_url"] = new JsonObject { ["url"] = "data:audio/wav;base64," + b64 } };
        if (model.Split('/')[^1].StartsWith("qwen")) b64 = "data:audio/wav;base64," + b64;
        return new JsonObject { ["type"] = "input_audio", ["input_audio"] = new JsonObject { ["data"] = b64, ["format"] = "wav" } };
    }

    /// The service, its address and models from the app's settings.
    public static AIConfig From(AppSettings s) => Build(s, AIProvider.Named(s.AiProvider));

    /// Another service a function uses (spec 006), with the models chosen for it in settings.
    public static AIConfig For(AppSettings s, string id) => Build(s, AIProvider.Find(id) ?? AIProvider.Ling);

    static AIConfig Build(AppSettings s, AIProvider p)
    {
        if (p.TextOnly)
        {
            var chosen = s.AiModels.TryGetValue(p.Id, out var t) ? t.Trim() : "";
            return new(p, p.Base, chosen.Length > 0 ? chosen : p.TextModels[0].Id, "");
        }
        if (p.VoiceOnly)
        {
            var chosen = s.AiVoiceModels.TryGetValue(p.Id, out var v) ? v.Trim() : "";
            return new(p, p.Base, "", "", chosen.Length > 0 ? chosen : p.VoiceModels[0].Id, p.Base, HearBase: p.Base);
        }
        if (p.Id == "ling")
        {
            var text = p.TextModels.Any(m => m.Id == s.Model) ? s.Model : p.TextModels[0].Id;
            return new(p, p.Base, text, p.HearModels[0].Id, p.VoiceModels[0].Id, p.Base, HearBase: p.Base);
        }
        string Pick(Dictionary<string, string> table) => table.TryGetValue(p.Id, out var v) ? v.Trim() : "";
        if (p.Id == "custom")
        {
            var b = AIProvider.CustomBase(s.AiCustomBase);
            var voice = Pick(s.AiVoiceModels);
            var voiceBase = s.AiCustomVoiceBase.Trim().Length > 0 ? AIProvider.CustomBase(s.AiCustomVoiceBase) : b;
            var name = s.AiCustomVoice.Trim();
            // The hear model may run as its own server; empty is the text model's address.
            var hearBase = s.AiCustomHearBase.Trim().Length > 0 ? AIProvider.CustomBase(s.AiCustomHearBase) : b;
            var textModel = Pick(s.AiModels);
            var notesModel = s.AiModels.TryGetValue("custom.notes", out var nm) ? nm.Trim() : "";
            var notesAddress = s.AiCustomNotesOwn ? s.AiCustomNotesBase.Trim() : "";
            var notesBase = notesAddress.Length == 0 ? null : AIProvider.CustomBase(notesAddress);
            return new(p, b, textModel, Pick(s.AiHearModels), voice.Length > 0 ? voice : null,
                voice.Length > 0 ? voiceBase : null, name.Length > 0 ? name : null, hearBase,
                NotesModel: notesModel.Length == 0 || notesModel == textModel ? null : notesModel,
                NotesBase: notesBase == b ? null : notesBase, NotesOwnService: s.AiCustomNotesOwn,
                NotesBadAddress: notesAddress.Length > 0 && notesBase is null);
        }
        static string Or(string v, AIModel[] rec) => v.Length > 0 ? v : rec[0].Id;
        return new(p, p.Base, Or(Pick(s.AiModels), p.TextModels), Or(Pick(s.AiHearModels), p.HearModels), Or(Pick(s.AiVoiceModels), p.VoiceModels), p.Base, HearBase: p.Base);
    }
}
