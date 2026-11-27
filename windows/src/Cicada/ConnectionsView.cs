using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Cicada.App;

/// Fork (005, Primeiros Passos / Conexões): everything a call needs on one page, each row with
/// its state and the button that fixes it; the first steps can be gone through again from here.
sealed partial class SettingsWindow
{
    static readonly SolidColorBrush Amber = new(Color.FromRgb(0xB2, 0x6B, 0x00));

    FrameworkElement[] ConnectionCards()
    {
        var rows = Connections.Build(app.ConnectionFacts());
        var actions = Ui.Row(8,
            Ui.Button("Conferir de novo", () => { app.CheckConnections(); Render(); }, height: 32),
            Ui.Button("Primeiros passos", () => app.ShowOnboarding(0), height: 32));
        var head = Card(null, Connections.Summary(rows), "Verde está pronto. Amarelo funciona, mas pede atenção. Vermelho falta para a chamada.", actions);
        return [Group(head), Group([.. rows.Select(r => Card(null, r.Title, r.Detail, Fix(r), Dot(r.State)))])];
    }

    /// "Testar" opens the first steps on their test; "Abrir", the settings page that fixes it.
    FrameworkElement Fix(Connections.Row r) => r.Page.StartsWith("onboarding:")
        ? Ui.Button("Testar", () => app.ShowOnboarding(int.Parse(r.Page["onboarding:".Length..])), height: 32)
        : Ui.Button("Abrir", () => { current = r.Page; Render(); }, height: 32);

    static FrameworkElement Dot(Connections.State s)
    {
        var dot = new Ellipse { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center, Fill = StateColor(s) };
        System.Windows.Automation.AutomationProperties.SetName(dot, StateSaid(s));
        return dot;
    }

    /// Also the suggestion window's line (011).
    public static Brush StateColor(Connections.State s) => s switch { Connections.State.Ok => Palette.Success, Connections.State.Warn => Amber, _ => Palette.Danger };
    public static string StateSaid(Connections.State s) => s switch { Connections.State.Ok => "pronto", Connections.State.Warn => "atenção", _ => "falta" };
}
