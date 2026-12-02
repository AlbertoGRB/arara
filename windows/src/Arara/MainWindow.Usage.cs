using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Arara.App;

/// Spec 024: the meeting's "Painel". What it cost (minutes heard, text, voice), how long each step
/// took, whether a reserve answered, and what went to the AI: the notes' pieces each suggestion was
/// sent, already filtered. Meetings from before it have no usage and say so. Texts are Portuguese.
sealed partial class MainWindow
{
    static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    FrameworkElement UsagePanel(Session s, bool live)
    {
        var stack = new StackPanel();
        if (s.Usage is not { } u)
        {
            stack.Children.Add(Ui.Text(live
                ? "O painel aparece quando a reunião termina."
                : "Esta reunião é de antes do painel: o Arara passou a anotar o gasto e o tempo de cada etapa em 02/12/2026.", 14, Palette.Secondary));
            stack.Children.Add(Spaced(SentSection(s), 28, top: true));
            return stack;
        }
        if (live) stack.Children.Add(Spaced(Ui.Text("Até agora; o total sai quando a reunião termina.", 13, Palette.Secondary), 0, top: true));

        // Cost.
        var (usd, unpriced) = UsageReport.Cost(u);
        stack.Children.Add(Heading("Custo", first: !live));
        stack.Children.Add(Spaced(Ui.Text($"≈ US$ {usd.ToString(usd < 0.01 && usd > 0 ? "0.000" : "0.00", Br)}", 24, Palette.Ink, FontWeights.Bold), 6, top: true));
        var why = $"Estimativa pelos preços da OpenAI vistos em {UsagePrices.Seen} ({UsagePrices.Source}). O valor cobrado de fato está na página de uso da sua conta.";
        if (unpriced.Count > 0) why += $" Fora da conta: {string.Join(", ", unpriced.Select(Service))}, cujo preço depende do plano.";
        stack.Children.Add(Spaced(Ui.Text(why, 13, Palette.Secondary), 6, top: true));
        var (others, mine) = UsageReport.Heard(u);
        var (sent, cached, received) = UsageReport.Text(u);
        var (chars, spoken) = UsageReport.Voice(u);
        var rows = new List<(string, string)>
        {
            ("Ouvido", mine > 0 ? $"{Minutes(others)} da outra pessoa · {Minutes(mine)} seus" : $"{Minutes(others)} de fala"),
            ("Texto", $"{Big(sent)} tokens enviados{(cached > 0 ? $" ({Big(cached)} do cache, mais baratos)" : "")} · {Big(received)} recebidos"),
        };
        if (chars > 0) rows.Add(("Voz", $"{chars.ToString("N0", Br)} caracteres · {Minutes(spoken)} falados"));
        stack.Children.Add(Spaced(Table(rows), 14, top: true));

        // Time per step.
        var steps = UsageReport.Steps(u);
        if (steps.Count > 0)
        {
            stack.Children.Add(Heading("Tempo por etapa"));
            stack.Children.Add(Spaced(Table(steps.Select(st =>
            {
                var said = st.Calls > 0 ? $"{Times(st.Calls)} · média {Secs(st.Average)} · a mais lenta {Secs(st.Slowest)}" : "nenhuma resposta";
                if (st.Failed > 0) said += $" · {st.Failed} sem resposta";
                return (UsageReport.Label(st.Name), said);
            }).ToList()), 14, top: true));
        }

        // The reserve.
        var reserves = UsageReport.Reserves(u);
        if (reserves.Count > 0)
        {
            stack.Children.Add(Heading("Reserva"));
            stack.Children.Add(Spaced(Table(reserves.Select(r =>
            {
                var function = r.Function == "ouvir" ? "Ouvir" : "Sugestões";
                var total = r.ByPrincipal + r.ByReserve;
                var said = r.ByReserve == 0
                    ? $"{Service(r.Principal)} respondeu todas as {total} vezes"
                    : $"a reserva ({string.Join(", ", r.Reserves.Select(Service))}) respondeu {r.ByReserve} de {total} vezes";
                return (function, said);
            }).ToList()), 14, top: true));
            var byReserve = (s.Suggestions ?? []).Count(a => a.By is { } by && u.Principal.GetValueOrDefault("sugestões") is { } p && by != p);
            if (byReserve > 0)
                stack.Children.Add(Spaced(Ui.Text($"Das sugestões que você viu, {byReserve} {(byReserve == 1 ? "veio" : "vieram")} da reserva. As outras chamadas da reserva foram respostas que chegaram depois e não apareceram.", 13, Palette.Secondary), 8, top: true));
        }

        stack.Children.Add(Spaced(SentSection(s), 0, top: true));
        return stack;
    }

    /// What went to the AI: always the same parts, then each suggestion's notes as they were sent.
    FrameworkElement SentSection(Session s)
    {
        var stack = new StackPanel();
        stack.Children.Add(Heading("O que foi para a IA"));
        stack.Children.Add(Spaced(Ui.Text(
            "Em cada trecho ouvido: o áudio da outra pessoa (e o seu, quando você fala pelo Arara). " +
            "Em cada sugestão: as regras, o seu perfil (profile.md), a vaga quando há preparação, as últimas falas da conversa (as da aba Transcrição) " +
            "e os trechos das suas notas abaixo, já sem senhas, CPF, telefones e chaves. As notas da reunião vão com a transcrição.", 13, Palette.Body), 8, top: true));
        var asked = (s.Suggestions ?? []).Where(a => a.Problem is null || a.Sent is not null).ToList();
        if (asked.Count == 0)
        {
            stack.Children.Add(Spaced(Ui.Text("Nenhuma sugestão nesta reunião.", 13, Palette.Secondary), 10, top: true));
            return stack;
        }
        if (asked.All(a => a.Sent is null) && s.Usage is null)
        {
            stack.Children.Add(Spaced(Ui.Text("As sugestões desta reunião são de antes do registro dos trechos enviados.", 13, Palette.Secondary), 10, top: true));
            return stack;
        }
        foreach (var a in asked) stack.Children.Add(Spaced(SentCard(a), 12, top: true));
        return stack;
    }

    FrameworkElement SentCard(SuggestionRecord a)
    {
        var t = a.T;
        var at = Ui.LinkText(Languages.Clock(t), () => { tab = "transcript"; jumpTo = t; ShowDetail(); }, 13);
        at.VerticalAlignment = VerticalAlignment.Top; at.Margin = new Thickness(16, 2, 0, 0);
        var head = new DockPanel();
        DockPanel.SetDock(at, Dock.Right);
        head.Children.Add(at);
        head.Children.Add(Ui.Text(MeetingList.Asked(a), 15, Palette.Ink));
        var card = Ui.Stack(8, head);
        if (a.Sent is not { } sent)
        {
            card.Children.Add(Ui.Text(a.NoProfile ? "Nenhum trecho das notas." : "Nenhum trecho das notas: só o perfil.", 13, Palette.Secondary));
        }
        else
        {
            var pieces = Ui.Text(sent, 13, Palette.Body);
            pieces.Visibility = Visibility.Collapsed;
            var box = new Border { Background = Palette.Page, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Child = pieces, Visibility = Visibility.Collapsed };
            var label = $"Ver os trechos das notas ({sent.Length.ToString("N0", Br)} caracteres)";
            TextBlock? toggle = null;
            toggle = Ui.LinkText(label, () =>
            {
                var open = box.Visibility != Visibility.Visible;
                box.Visibility = pieces.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                toggle!.Text = open ? "Esconder os trechos" : label;
            }, 13);
            card.Children.Add(toggle);
            card.Children.Add(box);
        }
        return new Border
        {
            Background = Palette.Surface, BorderBrush = Palette.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20, 16, 20, 16), Child = card,
        };
    }

    static FrameworkElement Heading(string text, bool first = false) =>
        Spaced(Ui.Text(text, 17, Palette.Ink, FontWeights.Bold), first ? 0 : 28, top: true);

    /// Label on the left, what it says on the right, a hairline between rows.
    static FrameworkElement Table(IReadOnlyList<(string Label, string Value)> rows)
    {
        var list = new StackPanel();
        for (int i = 0; i < rows.Count; i++)
        {
            var grid = new Grid { Margin = new Thickness(0, 10, 0, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var label = Ui.Text(rows[i].Label, 14, Palette.Secondary);
            var value = Ui.Text(rows[i].Value, 14, Palette.Ink);
            Grid.SetColumn(value, 1);
            grid.Children.Add(label); grid.Children.Add(value);
            list.Children.Add(new Border { BorderBrush = Palette.Line, BorderThickness = new Thickness(0, i == 0 ? 0 : 1, 0, 0), Child = grid });
        }
        return new Border { Background = Palette.Surface, BorderBrush = Palette.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 2, 20, 2), Child = list };
    }

    static string Service(string id) => AIProvider.Find(id)?.Name ?? id;
    static string Secs(double s) => s.ToString(s < 10 ? "0.0" : "0", Br) + " s";
    static string Times(int n) => n == 1 ? "1 vez" : $"{n.ToString("N0", Br)} vezes";
    static string Minutes(double m) => m < 1 ? $"{Math.Round(m * 60)} s" : $"{m.ToString(m < 10 ? "0.0" : "0", Br)} min";
    static string Big(long n) => n < 1000 ? n.ToString(Br) : n < 1_000_000 ? $"{(n / 1000.0).ToString(n < 10_000 ? "0.0" : "0", Br)} mil" : $"{(n / 1_000_000.0).ToString("0.0", Br)} milhões";
}
