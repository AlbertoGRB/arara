// Tests for the fork's tray panel (015, parte C): the status under the name and the push-to-talk line.
using Cicada;

static partial class Tests
{
    public static void TheTrayPanelSaysHowItStands()
    {
        var ok = Rows015();
        Equal("Pronto · não está ouvindo", TrayText.Status(null, false, 0, ok), "all green, not listening");
        Equal("Pronto · não está ouvindo", TrayText.Status(null, false, 0, Rows015(("Seu microfone", Connections.State.Warn))), "a warning doesn't stop the call");
        Equal("Falta configurar · não está ouvindo", TrayText.Status(null, false, 0, Rows015(("Ouvir e traduzir", Connections.State.Fail))), "a red row");
        Equal("Falta configurar · não está ouvindo", TrayText.Status(null, false, 2, ok), "first steps left");
        Equal("Pronto · a reunião encerrou sozinha", TrayText.Status(null, true, 0, ok), "the meeting ended by itself");
        Equal("Ouvindo · 01:48", TrayText.Status(108, false, 0, ok), "listening: the time");
        Equal("Ouvindo · 00:00", TrayText.Status(-3, false, 0, Rows015(("Ouvir e traduzir", Connections.State.Fail))), "listening wins over the rows, never a negative time");
    }

    public static void TheTrayPanelSaysWhichKeyToHold()
    {
        Equal("Segure Ctrl direito para falar em inglês", TrayText.Talk("Ctrl direito", "en"), "the spec's line");
        Equal("Segure F8 para falar em espanhol", TrayText.Talk("F8", "es-ES"), "a region doesn't matter");
        Equal("inglês", TrayText.LanguageName("en"), "English");
        Equal("japonês", TrayText.LanguageName("ja"), "Japanese");
        Equal("chinês", TrayText.LanguageName("zh-CN"), "Chinese");
        Equal("coreano", TrayText.LanguageName("ko"), "Korean");
        Equal("francês", TrayText.LanguageName("fr"), "French");
        Equal("alemão", TrayText.LanguageName("de"), "German");
        Equal("português", TrayText.LanguageName("pt"), "Portuguese");
        foreach (var l in Languages.Sources)
            Check(TrayText.LanguageName(l.Code) != l.Code, $"every language the room can hear has a name ({l.Code})");
        Equal("sv", TrayText.LanguageName("sv"), "an unknown one stays as its code");
    }
}
