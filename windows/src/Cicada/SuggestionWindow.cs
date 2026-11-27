using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Cicada.App;

/// Fork (spec 002): the suggested answer, in Portuguese, over the call. Always on top and never
/// takes the call's focus, but it shows in screenshots and screen sharing like any window: it
/// never calls Native.SetCaptureVisible. Its texts are Portuguese, not L() keys.
sealed class SuggestionWindow : Window
{
    readonly Controller app;
    readonly TextBlock state = Ui.Text("", 12, Palette.Secondary, wrap: false);
    readonly TextBlock question = Ui.Text("", 13, Palette.Body);
    /// Spec 008: the whole answer, one paragraph to read.
    readonly TextBlock answer = Ui.Text("", 15, Palette.Ink);
    readonly TextBlock note = Ui.Helper("");
    readonly Button now, retry;
    /// Fork (011): which call is heard, its sound, its time; green, yellow or red.
    readonly System.Windows.Shapes.Ellipse dot = new() { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock line = Ui.Text("", 12, Palette.Body, wrap: false);
    readonly Button keep;
    /// Spec 014: the interview the suggestion knows about.
    readonly TextBlock job = Ui.Text("", 12, Palette.Secondary, wrap: false);

    public SuggestionWindow(Controller app)
    {
        this.app = app;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height; Width = 460 + 2 * Ui.ShadowRoom; FontFamily = Palette.Font; Title = "Sugestão de resposta";
        SourceInitialized += (_, _) => Native.MakeNonActivating(this);
        now = Ui.Button("Sugerir agora (F9)", app.Suggest.SuggestNow, Ui.Kind.Primary, height: 32);
        retry = Ui.Button("Tentar de novo", app.Suggest.SuggestNow, Ui.Kind.Primary, height: 32);
        keep = Ui.Button("Continuar gravando", app.KeepRecording, height: 32);
        keep.Visibility = Visibility.Collapsed;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        job.TextTrimming = TextTrimming.CharacterEllipsis;
        answer.LineHeight = 22;
        var body = Ui.Stack(8, Ui.Row(8, dot, line), job, Ui.Row(8, Ui.Heading("Sugestão", 14), state), question, answer, note, Ui.Row(8, now, retry, keep));
        Content = Ui.Floating(new Border { Padding = new Thickness(14), Child = body }, Palette.Surface, 14);
        // Not focusable, but it can be moved off whatever it covers.
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 8 + Ui.ShadowRoom;
            Top = area.Top + 8 - Ui.ShadowRoom;
        };
        Refresh();
    }

    /// Shown while listening; hidden after, unless a suggestion is still on its way.
    public void Follow(bool listening)
    {
        if (listening && !IsVisible) Show();
        else if (!listening && IsVisible && app.Suggest.Status != SuggestEngine.State.Thinking) Hide();
    }

    /// Fork (011): the call line, each tick while listening; "Continuar gravando" while it ends.
    public void ShowLine(LiveStatus.Line l, bool ending)
    {
        dot.Fill = SettingsWindow.StateColor(l.State);
        System.Windows.Automation.AutomationProperties.SetName(dot, SettingsWindow.StateSaid(l.State));
        if (line.Text != l.Text) line.Text = l.Text;
        keep.Visibility = ending ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Refresh()
    {
        var s = app.Suggest;
        var c = s.Current;
        job.Text = app.ActivePrep is { } prep ? $"Entrevista preparada: {prep.Name}" : "";
        job.Visibility = job.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        state.Text = s.Status switch
        {
            SuggestEngine.State.Thinking => "pensando…",
            SuggestEngine.State.Failed => "falhou",
            SuggestEngine.State.Ready when c is { OutsideProfile: true } => $"fora do perfil · {c.Seconds:0.0} s",
            SuggestEngine.State.Ready when c is not null => $"pronta · {c.Seconds:0.0} s",
            _ => "esperando uma pergunta",
        };
        // Spec 008: how many pieces of the notes it was written from.
        if (s.Status == SuggestEngine.State.Ready && c is not null) state.Text += s.NotesUsed switch { 0 => " · sem notas", 1 => " · 1 trecho", var n => $" · {n} trechos" };
        // Spec 006: who writes them, and when the reserve took over.
        var route = app.Services.Suggest;
        if (AIProvider.Find(route.InUse) is { } service)
            state.Text += $" · {service.Name}{(route.OnReserve ? " (reserva)" : "")}";
        // Language switch: the language my voice goes out in now.
        if (app.Settings.Speak) state.Text += $" · sua voz: {Ui.SpokenName(app.Speak.Target)}";
        // Spec 012: who asked, by the name their voice has now.
        question.Text = c is not { QuestionPt.Length: > 0 } ? "" : app.WhoSaid(c.Line) is { } asker ? $"{asker} perguntou: {c.QuestionPt}" : c.QuestionPt;
        question.Visibility = question.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        answer.Text = c?.Answer ?? "";
        answer.Visibility = answer.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var failed = s.Status == SuggestEngine.State.Failed;
        note.Text = failed ? s.Problem ?? "" : app.SuggestKeyReady ? "" : "O F9 está com outro programa ou é a tecla de falar: use o botão.";
        note.Visibility = note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        now.Visibility = failed ? Visibility.Collapsed : Visibility.Visible;
        retry.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
    }
}
