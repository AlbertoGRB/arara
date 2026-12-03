using System.Globalization;
using System.Text.Json.Serialization;

namespace Arara;

/// The app's settings, in settings.json beside the records (never an AI key: each has its own file).
public sealed class AppSettings
{
    /// What subtitles translate into; "system" follows the Windows display language.
    [JsonPropertyName("target")] public string Target { get; set; } = "system";
    /// 纪要语言: the notes' language code; "system" is the same as the subtitles'.
    [JsonPropertyName("notesLanguage")] public string NotesLanguage { get; set; } = "system";
    /// Ling's text model (the other services' are in AiModels).
    [JsonPropertyName("model")] public string Model { get; set; } = LingClient.DefaultModel;
    /// AI 服务 (the Mac's keys): the service, and per service the models chosen over its recommended
    /// ones. aiHearModels is the ports' own: what hears the audio (Ming on Ling).
    [JsonPropertyName("aiProvider")] public string AiProvider { get; set; } = "ling";
    [JsonPropertyName("aiModels")] public Dictionary<string, string> AiModels { get; set; } = [];
    [JsonPropertyName("aiHearModels")] public Dictionary<string, string> AiHearModels { get; set; } = [];
    [JsonPropertyName("aiVoiceModels")] public Dictionary<string, string> AiVoiceModels { get; set; } = [];
    [JsonPropertyName("aiCustomBase")] public string AiCustomBase { get; set; } = "";
    [JsonPropertyName("aiCustomVoiceBase")] public string AiCustomVoiceBase { get; set; } = "";
    [JsonPropertyName("aiCustomVoice")] public string AiCustomVoice { get; set; } = "";
    /// A custom service's hear model at its own address (the Mac's key); empty: the same one.
    [JsonPropertyName("aiCustomHearBase")] public string AiCustomHearBase { get; set; } = "";
    /// 语音和文字只发给你的服务 (the Mac's key): with the custom service, Google Translate is never
    /// asked. Kept when another service is picked, but only acts on the custom one (GoogleOff).
    [JsonPropertyName("aiCustomOnly")] public bool AiCustomOnly { get; set; }
    /// A custom service's notes (the Mac's keys): 另一个服务 (its own address, empty: the same one, and
    /// its own key in the `custom-notes` key file). Off keeps the address, so switching back and
    /// forth loses nothing. The notes model is AiModels["custom.notes"] (empty: the translation model).
    [JsonPropertyName("aiCustomNotesOwn")] public bool AiCustomNotesOwn { get; set; }
    [JsonPropertyName("aiCustomNotesBase")] public string AiCustomNotesBase { get; set; } = "";
    /// The fork never asks Google, whatever the service (spec 001; with Ling in use for the user's
    /// own voice it used to): a draft shows the original until the sentence ends and the service
    /// translates it.
    [JsonIgnore] public bool GoogleOff => true;
    /// Fork (spec 006): the services by function, each with a reserve that takes over when the
    /// first one fails. Hearing (and translating) is AiProvider, its reserve HearBackup. The
    /// suggestions' SuggestMain and SuggestBackup. "" is no reserve.
    [JsonPropertyName("hearBackup")] public string HearBackup { get; set; } = "openai";
    [JsonPropertyName("suggestMain")] public string SuggestMain { get; set; } = "openai";
    [JsonPropertyName("suggestBackup")] public string SuggestBackup { get; set; } = "ling";
    /// The voice, for languages not set one by one (SpeakVoices): VoiceMain is one of the service
    /// in use's ("cloud:marin", "ming:…", "system" or "clone", the user's own); "" its first. Its
    /// reserve VoiceBackup is "clone", "openai:<voice>" or "" (Windows'). The fast service voice
    /// comes first: the user's own, cloned on Ling, took 3.4–7.7 s to start where OpenAI's took
    /// 0.5–0.65 s (measured 2026-11-26; Alberto's choice: "OpenAI ouve e fala").
    [JsonPropertyName("voiceMain")] public string VoiceMain { get; set; } = "";
    [JsonPropertyName("voiceBackup")] public string VoiceBackup { get; set; } = "clone";
    /// Fork (spec 008): the answers also come from the user's Obsidian vault. VaultFolder "" is the
    /// first vault Obsidian knows. Only VaultFolders' own notes go in, not their subfolders
    /// (Alberto's choice: "Projetos e stack"); VaultSkip leaves notes out by name, without ".md".
    [JsonPropertyName("vaultOn")] public bool VaultOn { get; set; } = true;
    [JsonPropertyName("vaultFolder")] public string VaultFolder { get; set; } = "";
    [JsonPropertyName("vaultFolders")] public List<string> VaultFolders { get; set; } = ["00-index", "memory/context", "memory/projects", "10-automacoes"];
    [JsonPropertyName("vaultSkip")] public List<string> VaultSkip { get; set; } = [];
    /// Fork (spec 014): the interview being prepared for (a Preparações file's id); "" none. The
    /// suggestion knows its company, role and requirements while it is on.
    [JsonPropertyName("prepActive")] public string PrepActive { get; set; } = "";
    /// 打开麦克风: "both" while the mic is on, else "system" (the Mac's listenSource values; "room",
    /// the mic alone, is the Mac's on macOS 14/15). Not saved: every launch starts with the mic off.
    [JsonIgnore] public string ListenSourceValue { get; set; } = ListenSource.System;
    [JsonIgnore] public string Listens => ListenSource.Parse(ListenSourceValue);
    [JsonIgnore] public bool ListensToRoom => Listens == ListenSource.Room;
    [JsonIgnore] public bool HearsBoth => Listens == ListenSource.Both;
    /// Fork (spec 015): "notes", the call window alone (default), or "subtitles", the subtitle bar
    /// along the bottom as well. The old "show in screen sharing" switch is gone: every window shows.
    [JsonPropertyName("view")] public string View { get; set; } = "notes";
    /// Whether Arara还在任务栏右下角 was shown, after the first × on a window.
    [JsonPropertyName("trayHintShown")] public bool TrayHintShown { get; set; }
    [JsonPropertyName("onboarded")] public bool Onboarded { get; set; }
    /// The setup checklist (主窗口 › 还差几步): the onboarding heard the PC's sound / played the sample.
    [JsonPropertyName("heardSystemAudio")] public bool HeardSystemAudio { get; set; }
    [JsonPropertyName("sampleSeen")] public bool SampleSeen { get; set; }
    /// The UI language: "system", "pt", "zh-Hans", "en", "ja" or "ko". The fork defaults to "pt".
    [JsonPropertyName("uiLanguage")] public string UiLanguage { get; set; } = "pt";
    /// Fork (spec 020): "system" (Windows' apps setting, followed as it changes), "light" or "dark".
    [JsonPropertyName("theme")] public string Theme { get; set; } = ThemeChoice.System;
    /// 字幕文字大小, in px.
    [JsonPropertyName("subtitleSize")] public int SubtitleSize { get; set; } = 24;
    /// 保存会议录音 (the Mac's key): keep what was heard as system.m4a in the meeting's folder.
    [JsonPropertyName("recordAudio")] public bool RecordAudio { get; set; } = false;
    /// 存到文件夹 (the Mac's keys): settled meetings are also written as Markdown into exportFolder
    /// (a path; empty until one is chosen). FolderExport.cs.
    [JsonPropertyName("exportOn")] public bool ExportOn { get; set; }
    [JsonPropertyName("exportFolder")] public string ExportFolder { get; set; } = "";
    /// 说话人识别: tell the other side's voices apart (on by default, as on the Mac).
    [JsonPropertyName("speakerVoices")] public bool SpeakerVoices { get; set; } = true;
    /// 会中改正听错的词 (the Mac's key): finished sentences carry the word list to the AI service,
    /// which points out misheard words (Correction). On by default; does nothing without a service.
    [JsonPropertyName("fixMisheard")] public bool FixMisheard { get; set; } = true;
    /// 没见过的名字和专称先问我: a new name is asked about once instead of left as heard.
    [JsonPropertyName("askNames")] public bool AskNames { get; set; } = true;
    /// 同声传译: hold the talk key to speak into the meeting in its language.
    [JsonPropertyName("speak")] public bool Speak { get; set; }
    /// The talk key, a TalkKey name ("rcontrol", "f13"…): not every keyboard has right Ctrl.
    [JsonPropertyName("talkKey")] public string TalkKey { get; set; } = Arara.TalkKey.Default;
    /// 我说的语言: "system" or a source code.
    [JsonPropertyName("speakFrom")] public string SpeakFrom { get; set; } = "system";
    /// 对方听到的语言: "room" (what the other side speaks) or a target code.
    [JsonPropertyName("speakTo")] public string SpeakTo { get; set; } = "room";
    /// The voice for each language the room hears ("en" → "ming:US_Emma", or "system").
    [JsonPropertyName("speakVoices")] public Dictionary<string, string> SpeakVoices { get; set; } = [];
    /// Fork: the audio devices the user can adapt (Configurações › Falar). MicDevice is the input
    /// for my own voice while I hold the talk key ("" = Windows' default mic); VoiceOutput is where
    /// the translated voice is played ("" = VB-Cable). Both hold an endpoint Id, and fall back to the
    /// default when that device is gone, so a saved choice never leaves the app mute.
    [JsonPropertyName("micDevice")] public string MicDevice { get; set; } = "";
    [JsonPropertyName("voiceOutput")] public string VoiceOutput { get; set; } = "";
    /// The one-time "Arara还在听" notice after the panel is first collapsed while listening.
    [JsonPropertyName("toldStillListening")] public bool ToldStillListening { get; set; }
    /// 结束会议 (MeetingEnd.cs), the Mac's keys: end when the meeting app hangs up; when nobody
    /// speaks, "prompt" (count down, then end), "end" or "off", after silenceMinutes.
    [JsonPropertyName("endWithApp")] public bool EndWithApp { get; set; } = true;
    /// Fork (011): say so when a meeting app starts a call and nothing is listening.
    [JsonPropertyName("callNotice")] public bool CallNotice { get; set; } = true;
    [JsonPropertyName("silenceEnd")] public string SilenceEnd { get; set; } = "prompt";
    [JsonPropertyName("silenceMinutes")] public double SilenceMinutes { get; set; } = 10;
    /// The startup notification that VB-Cable holds the speaker was shown (CableDefaults.ShouldNotify);
    /// cleared when a real speaker is back.
    [JsonPropertyName("cableSpeakerNotified")] public bool CableSpeakerNotified { get; set; }
    /// Spec 027: the call window's edge ("right" or "left"), its width in px (CallWindowLayout keeps
    /// it between the least and the most), and the suggested answer's text size.
    [JsonPropertyName("callSide")] public string CallSide { get; set; } = "right";
    [JsonPropertyName("callWidth")] public int CallWidth { get; set; } = CallWindowLayout.DefaultWidth;
    [JsonPropertyName("answerSize")] public int AnswerSize { get; set; } = 16;
    /// Spec 027: the suggested answer, AnswerStyle's "short" or "full", in "pt", "call" or "both".
    [JsonPropertyName("answerLength")] public string AnswerLength { get; set; } = AnswerStyle.Short;
    [JsonPropertyName("answerLanguage")] public string AnswerLanguage { get; set; } = AnswerStyle.Pt;
    /// Spec 027: continuous interpretation (SuggestEngine.Continuous).
    [JsonPropertyName("continuous")] public bool Continuous { get; set; } = true;

    [JsonIgnore] public string TargetCode => Target == "system" ? Languages.FromSystem(CultureInfo.CurrentUICulture.Name) : Target;
    /// The AI service in use, its address and models (what LingClient calls with).
    public AIConfig AIConfig() => Arara.AIConfig.From(this);
    [JsonIgnore] public string NotesCode => NotesLanguage == "system" ? TargetCode : NotesLanguage;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(Paths.Settings) && Json.Read<AppSettings>(File.ReadAllText(Paths.Settings)) is { } s) return s;
        }
        catch (Exception e) { Log.Debug($"settings: unreadable, defaults used ({e.GetType().Name})"); }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Paths.Root);
            File.WriteAllText(Paths.Settings, Json.Write(this));
        }
        catch (Exception e) { Log.Debug($"settings: save failed {e.GetType().Name}"); }
    }
}
