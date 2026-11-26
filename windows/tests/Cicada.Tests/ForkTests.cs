// Tests for the Copiloto de Conversa fork (specs/001 and 002). The author's tests stay in
// Program.cs; the fork's live here so upstream updates merge cleanly.
using System.Net;
using System.Text.Json.Nodes;
using Cicada;

static partial class Tests
{
    // MARK: 001 · OpenAI como serviço

    public static void OpenAIIsAService()
    {
        var p = AIProvider.Named("openai");
        Equal("openai", p.Id, "named");
        Check(AIProvider.All.Contains(p), "offered in Settings › AI Service");
        Equal("https://api.openai.com/v1/", p.Base, "base");
        var c = new AppSettings { AiProvider = "openai" }.AIConfig();
        Equal("gpt-5.4-mini", c.TextModel, "a GPT-5.4 text model by default");
        Equal("gpt-audio-1.5", c.HearModel, "hears with gpt-audio");
        Equal("gpt-4o-mini-tts-2025-12-15", c.VoiceModel, "speaks with gpt-4o-mini-tts");
        Check(c.Voices.Any(v => v.Id == "marin"), "OpenAI's own voices");
        Check(!c.Voices.Any(v => v.Id == "Kore"), "no Gemini voices");
    }

    public static async Task OpenAIRequestShape()
    {
        var old = LingClient.Spacing; LingClient.Spacing = 0;
        try
        {
            var svc = new Service((_, _) => Reply("ok"));
            var (ling, _) = Using(svc, "openai", "sk-proj-test0000000000");
            await ling.Chat("the content", "Translate.", Priority.Translate, maxTokens: 64);
            await ling.Chat("the content", "Hear.", Priority.Translate, maxTokens: 64, model: "gpt-audio-1.5", audio: [1, 2, 3]);

            var (url, body) = svc.Sent[0];
            Equal("https://api.openai.com/v1/chat/completions", url, "chat completions");
            var text = JsonNode.Parse(body)!.AsObject();
            Equal(64, text["max_completion_tokens"]!.GetValue<int>(), "max_completion_tokens");
            Check(!text.ContainsKey("max_tokens"), "no max_tokens (GPT-5.x refuses it)");
            Check(!text.ContainsKey("temperature"), "no temperature (GPT-5.x takes only 1)");
            Equal(false, text["store"]!.GetValue<bool>(), "nothing stored on OpenAI's side");
            Equal("none", text["reasoning_effort"]!.GetValue<string>(), "GPT-5.x answers without thinking first");
            Check(!text.ContainsKey("thinking") && !text.ContainsKey("reasoning") && !text.ContainsKey("chat_template_kwargs"), "no other service's switches");

            var hear = JsonNode.Parse(svc.Sent[1].body)!.AsObject();
            Equal("gpt-audio-1.5", hear["model"]!.GetValue<string>(), "the hear model");
            Check(!hear.ContainsKey("reasoning_effort"), "gpt-audio isn't a reasoning model");
            Equal(false, hear["store"]!.GetValue<bool>(), "nothing stored, audio too");
            var part = hear["messages"]![1]!["content"]![0]!;
            Equal("input_audio", part["type"]!.GetValue<string>(), "audio as input_audio");
            Equal("AQID", part["input_audio"]!["data"]!.GetValue<string>(), "plain base64, no data URL");
            Equal("wav", part["input_audio"]!["format"]!.GetValue<string>(), "wav");
        }
        finally { LingClient.Spacing = old; }
    }

    public static void OpenAISpeechBody()
    {
        var c = new AppSettings { AiProvider = "openai" }.AIConfig();
        var body = LingClient.SpeechBody(c, "Hello", "cedar", null);
        Equal("gpt-4o-mini-tts-2025-12-15", body["model"]!.GetValue<string>(), "model");
        Equal("pcm", body["response_format"]!.GetValue<string>(), "pcm, 24 kHz");
        Equal("cedar", body["voice"]!.GetValue<string>(), "the chosen voice");
        Check(!body.ContainsKey("stream"), "no stream field (OpenAI doesn't document it)");
        Equal("marin", LingClient.SpeechBody(c, "Hi", "Kore", null)["voice"]!.GetValue<string>(), "a voice OpenAI lacks falls back to the first");
    }

    public static async Task GoogleIsNeverAskedWithOpenAI()
    {
        Check(new AppSettings { AiProvider = "openai" }.GoogleOff, "GoogleOff with OpenAI");
        Check(!new AppSettings { AiProvider = "zenmux" }.GoogleOff, "unchanged for the author's services");
        var google = new Service((_, _) => Status(200, "[[[\"oi\",\"hi\"]]]"));
        var (ling, s) = Using(new Service((_, _) => Status(500)), "openai");
        var t = new Translator(ling, google) { GoogleOff = s.GoogleOff };
        Equal(null, await t.Translate("hi there", "en", "pt", Translator.Kind.Draft), "a draft isn't sent anywhere");
        Equal(0, google.Sent.Count, "nothing to translate.googleapis.com");
    }

    public static void RecordingIsOffUntilAsked()
    {
        Check(!new AppSettings().RecordAudio, "a new install doesn't keep meeting audio");
        Check(Json.Read<AppSettings>("{\"recordAudio\":true}")!.RecordAudio, "an old choice to record is kept");
        Check(!Json.Read<AppSettings>("{}")!.RecordAudio, "settings without the field: off");
    }

    // MARK: 001 · nada para o autor

    public static async Task UpdatesAskNobodyWithoutAFeed()
    {
        var old = Environment.GetEnvironmentVariable("CICADA_UPDATE_FEED");
        Environment.SetEnvironmentVariable("CICADA_UPDATE_FEED", null);
        try
        {
            var fake = new Service((_, _) => Status(200, "[]"));
            var u = new UpdateChecker(null, _ => { }, fake);
            Equal<string?>(null, u.Feed, "no default feed (never api.github.com/repos/wquguru)");
            Check(!await u.Check(), "nothing checked");
            await u.CheckIfDue(TimeSpan.Zero);
            Equal(0, fake.Sent.Count, "no request at all, not even when due");
        }
        finally { Environment.SetEnvironmentVariable("CICADA_UPDATE_FEED", old); }
    }

    public static async Task ShareHasNoServerOfItsOwn()
    {
        var old = Environment.GetEnvironmentVariable("CICADA_SHARE_SERVER");
        Environment.SetEnvironmentVariable("CICADA_SHARE_SERVER", null);
        try
        {
            var fake = new Service((_, _) => Status(500));
            var client = new ShareClient(new PlainProtector(), "windows", "9.9.9", fake, Path.Combine(Paths.Root, "share-none"));
            Equal<Uri?>(null, client.Base, "no default server (never cicada.indaloop.app)");
            Check(await client.Share(ShareSession(), new ShareOptions()) is ShareOutcome.Failed, "refused");
            Equal(0, fake.Sent.Count, "no request at all");
        }
        finally { Environment.SetEnvironmentVariable("CICADA_SHARE_SERVER", old); }
    }

    // MARK: 001 · nome

    public static void TheForkHasItsOwnName()
    {
        try
        {
            Strings.Load(Path.Combine(AppContext.BaseDirectory, "Resources"), "en");
            Equal("Copiloto de Conversa", Strings.L("知了"), "tray, window titles (English UI)");
        }
        finally { Strings.Load(Path.Combine(AppContext.BaseDirectory, "Resources"), "zh-Hans"); }
        Equal("Copiloto de Conversa", SetupPlan.DisplayName, "Settings › Apps");
        Equal("Copiloto de Conversa", SetupPlan.ShortcutName("en"), "Start menu");
        Check(SetupPlan.ShortcutNames.Contains("Cicada") && SetupPlan.ShortcutNames.Contains("知了"), "a reinstall still removes the old shortcuts");
    }
}
