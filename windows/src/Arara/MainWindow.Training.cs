using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Arara.App;

/// Spec 025: "Treinar", the preparation's fifth tab. The app reads each likely question aloud on the
/// speakers, records the answer from the talk key's microphone (bars and a clock, at most three
/// minutes), hears it as a meeting's speech is heard, and at the end asks for each answer's
/// feedback: the job's requirements it showed, the facts of the user's notes it left out, its time.
/// The note goes to the export folder's Treino, which the base never reads. Not while a meeting is
/// heard: the microphone and the AI are the meeting's. Texts are Portuguese.
sealed partial class MainWindow
{
    enum TrainPhase { Setup, Preparing, Asking, Recording, Hearing, Reviewing, Done, Failed }

    TrainPhase trainPhase;
    string trainLanguage = "", trainCount = "5";
    string? trainPrep, trainProblem, trainNotice, trainNote;
    TrainingRun? trainRun;
    List<PrepQuestion> trainQuestions = [];
    int trainIndex;
    DeviceRecorder? trainRecorder;
    DispatcherTimer? trainTimer;
    DateTime trainStarted;
    CancellationTokenSource? trainCancel;
    TextBlock? trainClock;
    Rectangle[] trainBars = [];
    readonly VoiceMeter trainMeter = new();

    /// What the training tab shows, for the page's key: a change redraws it.
    string TrainKey() => $"{trainPhase}|{trainPrep}|{trainIndex}|{trainRun?.Answers.Count}|{trainProblem}|{trainNotice}|{trainLanguage}|{trainCount}|{trainNote}|{app.Listen.Listening}";

    /// The training's language: the one chosen, else the one the user speaks into calls, else Portuguese.
    string TrainLanguage => trainLanguage.Length > 0 ? trainLanguage
        : TrainingWork.LanguageChoices.Contains(app.Speak.Target.Split('-')[0]) ? app.Speak.Target.Split('-')[0] : "pt";

    void TrainRedraw() { if (pageHost.Content == prepView && prepTab == "treino") ShowPrepPage(); }

    FrameworkElement Training(InterviewPrep p)
    {
        trainClock = null; trainBars = [];
        // Another preparation chosen: its own training, from the start.
        if (trainPrep != p.Id)
        {
            HaltTraining();
            trainPrep = p.Id;
            trainPhase = TrainPhase.Setup; trainRun = null; trainNote = null; trainProblem = null; trainNotice = null;
        }
        return trainPhase switch
        {
            TrainPhase.Setup => TrainSetup(p),
            TrainPhase.Done => TrainSummary(p),
            TrainPhase.Failed => TrainFailed(p),
            _ => TrainLive(),
        };
    }

    FrameworkElement TrainSetup(InterviewPrep p)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text("Treine em voz alta antes da entrevista: o Arara lê cada pergunta provável desta vaga, você responde no microfone e, no fim, vê o que a vaga pede que você cobriu, que fatos das suas notas ficaram de fora e quanto tempo levou cada resposta.", 14, Palette.Body));
        var questions = TrainingWork.Pick(p, null).Count;
        if (questions == 0)
        {
            stack.Children.Add(Spaced(Ui.Text("Esta preparação não tem perguntas para treinar.", 14, Palette.Secondary), 14, top: true));
            return stack;
        }
        var language = Ui.Choice(TrainingWork.LanguageChoices.Select(c => (c, Capital(TrayText.LanguageName(c)))), TrainLanguage, v => { trainLanguage = v; TrainRedraw(); });
        var counts = new List<(string, string)> { ("3", "3 perguntas"), ("5", "5 perguntas") };
        counts = counts.Where(c => int.Parse(c.Item1) < questions).ToList();
        counts.Add(("all", $"Todas ({questions})"));
        if (!counts.Any(c => c.Item1 == trainCount)) trainCount = "all";
        var count = Ui.Choice(counts, trainCount, v => { trainCount = v; TrainRedraw(); });
        stack.Children.Add(Spaced(ChoiceRows(["Idioma", "Perguntas"], [language, count]), 16, top: true));
        var mic = app.OwnVoiceMic()?.Name;
        var speakers = app.PreviewOut()?.Name;
        stack.Children.Add(Spaced(Ui.Text($"Microfone: {mic ?? "nenhum"} · Alto-falante: {speakers ?? "nenhum"}", 13, Palette.Secondary), 12, top: true));

        var listening = app.Listen.Listening;
        var start = Ui.Button("Começar o treino", () => _ = StartTraining(p), Ui.Kind.Primary, Icons.Mic, 40);
        start.IsEnabled = !listening && mic is not null;
        stack.Children.Add(Spaced(Ui.Row(8, start), 18, top: true));
        if (listening) stack.Children.Add(Spaced(Ui.Text("Pare de ouvir a reunião para treinar: o microfone e a IA estão com ela.", 13, Palette.WarnIcon), 10, top: true));
        else if (mic is null) stack.Children.Add(Spaced(Ui.Text("Nenhum microfone: escolha um em Configurações › Microfone.", 13, Palette.WarnIcon), 10, top: true));
        stack.Children.Add(Spaced(Ui.Text(app.TrainingFolder is { } folder
            ? $"Sua voz vai para o serviço de IA para virar texto, como numa reunião. O treino fica numa nota em {FolderExportFormat.ShortPath(folder)}, que a base das respostas não lê."
            : "Sua voz vai para o serviço de IA para virar texto, como numa reunião. Escolha a pasta do Obsidian em Configurações › Privacidade e inicialização para o treino ficar numa nota.", 12, Palette.Tertiary), 14, top: true));
        return stack;
    }

    /// Rows of a label and a control.
    static FrameworkElement ChoiceRows(IReadOnlyList<string> labels, IReadOnlyList<FrameworkElement> controls)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < labels.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = Ui.Text(labels[i], 14, Palette.Secondary);
            label.VerticalAlignment = VerticalAlignment.Center;
            var control = controls[i];
            control.HorizontalAlignment = HorizontalAlignment.Left;
            control.Margin = new Thickness(0, i == 0 ? 0 : 8, 0, 0);
            label.Margin = control.Margin;
            Grid.SetRow(label, i); Grid.SetRow(control, i); Grid.SetColumn(control, 1);
            grid.Children.Add(label); grid.Children.Add(control);
        }
        return grid;
    }

    static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// A question being asked, answered or heard, and the review after the last one.
    FrameworkElement TrainLive()
    {
        var stack = new StackPanel();
        if (trainPhase == TrainPhase.Preparing)
        {
            stack.Children.Add(Ui.Text($"Traduzindo as perguntas para o {TrayText.LanguageName(trainRun?.Language ?? "pt")}…", 15, Palette.Body));
            stack.Children.Add(Spaced(Ui.Row(8, Ui.Button("Cancelar", () => StopTraining(keep: false), height: 36)), 16, top: true));
            return stack;
        }
        if (trainPhase == TrainPhase.Reviewing)
        {
            stack.Children.Add(Ui.Text("Analisando as respostas…", 15, Palette.Body));
            stack.Children.Add(Spaced(Ui.Text("Cada resposta é comparada com os requisitos da vaga e com os fatos das suas notas.", 13, Palette.Secondary), 6, top: true));
            return stack;
        }
        var q = trainQuestions[trainIndex];
        var asked = trainRun!.Language == "pt" ? q.Question : trainAsked.ElementAtOrDefault(trainIndex) ?? q.Question;
        stack.Children.Add(Ui.Text($"Pergunta {trainIndex + 1} de {trainQuestions.Count}", 13, Palette.Secondary));
        stack.Children.Add(Spaced(Ui.Text(asked, 20, Palette.Ink, FontWeights.Bold), 6, top: true));
        if (asked != q.Question) stack.Children.Add(Spaced(Ui.Text(q.Question, 13, Palette.Secondary), 6, top: true));

        var card = new StackPanel();
        switch (trainPhase)
        {
            case TrainPhase.Asking:
                card.Children.Add(Ui.Text("Ouvindo a pergunta…", 14, Palette.Body));
                card.Children.Add(Spaced(Ui.Row(8,
                    Ui.Button("Responder já", () => app.StopPreview(), Ui.Kind.Primary, height: 36),
                    Ui.Button("Encerrar o treino", () => _ = EndTraining(), Ui.Kind.Subtle, height: 36)), 12, top: true));
                break;
            case TrainPhase.Recording:
                var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Height = VoiceMeter.High };
                trainBars = Enumerable.Range(0, VoiceMeter.Bars).Select(_ => new Rectangle { Width = 4, Height = VoiceMeter.Low, RadiusX = 2, RadiusY = 2, Fill = Palette.Live, Margin = new Thickness(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center }).ToArray();
                foreach (var b in trainBars) bars.Children.Add(b);
                trainClock = Ui.Text(TrainingWork.Clock((DateTime.UtcNow - trainStarted).TotalSeconds) + " / " + TrainingWork.Clock(TrainingWork.MaxAnswer), 14, Palette.Ink, FontWeights.SemiBold, wrap: false);
                trainClock.Margin = new Thickness(12, 0, 0, 0);
                card.Children.Add(Ui.Row(0, Ui.Text("Gravando a sua resposta", 14, Palette.Body), new Border { Width = 14 }, bars, trainClock));
                card.Children.Add(Spaced(Ui.Row(8,
                    Ui.Button("Terminei", () => _ = FinishAnswer(skip: false), Ui.Kind.Primary, Icons.Check, 36),
                    Ui.Button("Pular", () => _ = FinishAnswer(skip: true), height: 36),
                    Ui.Button("Encerrar o treino", () => _ = EndTraining(), Ui.Kind.Subtle, height: 36)), 12, top: true));
                break;
            default:
                card.Children.Add(Ui.Text("Transcrevendo a resposta…", 14, Palette.Body));
                break;
        }
        if (trainNotice is { } notice) card.Children.Add(Spaced(Ui.Text(notice, 13, Palette.WarnIcon), 10, top: true));
        stack.Children.Add(Spaced(Sheet(card), 18, top: true));
        return stack;
    }

    List<string> trainAsked = [];

    public string? TrainState => trainPhase == TrainPhase.Setup ? null
        : $"{trainPhase} {trainIndex}/{trainQuestions.Count}{(trainProblem is { } why ? ": " + why : "")}";

    FrameworkElement TrainFailed(InterviewPrep p)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(trainProblem ?? "O treino parou.", 14, Palette.Danger));
        stack.Children.Add(Spaced(Ui.Row(8, Ui.Button("Voltar", () => { trainPhase = TrainPhase.Setup; trainProblem = null; TrainRedraw(); }, height: 36)), 14, top: true));
        return stack;
    }

    FrameworkElement TrainSummary(InterviewPrep p)
    {
        var run = trainRun!;
        var stack = new StackPanel();
        var answered = run.Answers.Where(a => !a.Skipped).ToList();
        stack.Children.Add(Ui.Text($"{answered.Count} {(answered.Count == 1 ? "resposta" : "respostas")} em {TrayText.LanguageName(run.Language)} · {TrainingWork.Clock(answered.Sum(a => a.Seconds))} falando", 15, Palette.Ink, FontWeights.Bold));
        stack.Children.Add(Spaced(Ui.Text("O retorno é da IA, sobre a transcrição da sua fala. Os fatos certos são os das suas notas.", 13, Palette.Secondary), 6, top: true));
        stack.Children.Add(Spaced(Ui.Row(8, Ui.Button("Treinar de novo", () => { trainPhase = TrainPhase.Setup; trainRun = null; trainNote = null; TrainRedraw(); }, Ui.Kind.Primary, height: 36)), 14, top: true));
        // Everything is read here; the note only goes to Obsidian, which the app doesn't open.
        if (trainNote is { } note && File.Exists(note)) stack.Children.Add(Spaced(Ui.Text($"Salvo no Obsidian, em {FolderExportFormat.ShortPath(System.IO.Path.GetDirectoryName(note) ?? "")}.", 13, Palette.Success), 10, top: true));
        if (trainNotice is { } notice) stack.Children.Add(Spaced(Ui.Text(notice, 13, Palette.WarnIcon), 10, top: true));
        for (int i = 0; i < run.Answers.Count; i++) stack.Children.Add(Spaced(TrainCard(i, run.Answers[i]), 12, top: true));
        return stack;
    }

    static FrameworkElement TrainCard(int i, TrainingAnswer a)
    {
        var head = new DockPanel();
        if (!a.Skipped)
        {
            var time = Ui.Badge($"{TrainingWork.Clock(a.Seconds)} · {TrainingWork.Pace(a.Seconds)}", a.Seconds is >= 30 and <= 120 ? Palette.SuccessBg : Palette.WarnBg, a.Seconds is >= 30 and <= 120 ? Palette.Success : Palette.WarnIcon);
            time.Margin = new Thickness(16, 0, 0, 0); time.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(time, Dock.Right);
            head.Children.Add(time);
        }
        head.Children.Add(Ui.Text($"{i + 1}. {a.Question}", 15, Palette.Ink, FontWeights.Bold));
        var card = Ui.Stack(8, head);
        if (a.Skipped) { card.Children.Add(Ui.Text("Pulada.", 13, Palette.Secondary)); return Sheet(card); }
        card.Children.Add(Ui.Text(a.Said.Length > 0 ? $"Você disse: {a.Said}" : "Nada foi ouvido.", 13, Palette.Body));
        if (a.SaidPt.Length > 0 && a.SaidPt != a.Said) card.Children.Add(Ui.Text(a.SaidPt, 13, Palette.Secondary));
        if (a.Problem is { } problem) card.Children.Add(Ui.Text($"Sem retorno: {problem}", 13, Palette.WarnIcon));
        else
        {
            if (a.Covered.Count > 0) card.Children.Add(Ui.Text("Cobriu: " + string.Join("; ", a.Covered), 13, Palette.Success));
            if (a.Missed.Count > 0) card.Children.Add(Ui.Text("Ficou de fora (das suas notas): " + string.Join("; ", a.Missed), 13, Palette.Ink));
            if (a.Comment.Length > 0) card.Children.Add(Ui.Text(a.Comment, 13, Palette.Body));
        }
        return Sheet(card);
    }

    // MARK: Running it

    async Task StartTraining(InterviewPrep p)
    {
        if (app.Listen.Listening) return;
        StopTraining(keep: false);
        var cancel = trainCancel = new CancellationTokenSource();
        trainPrep = p.Id;
        trainQuestions = TrainingWork.Pick(p, trainCount == "all" ? null : int.Parse(trainCount));
        trainRun = new TrainingRun { Company = p.Company, Role = p.Role, Language = TrainLanguage, StartedAt = DateTimeOffset.Now };
        trainAsked = trainQuestions.Select(q => q.Question).ToList();
        trainIndex = 0; trainNote = null; trainProblem = null; trainNotice = null;
        if (trainRun.Language != "pt")
        {
            trainPhase = TrainPhase.Preparing;
            TrainRedraw();
            var (system, user) = TrainingWork.TranslatePrompt(trainAsked, trainRun.Language);
            List<string>? translated = null;
            try
            {
                var json = await app.Services.Suggest.Run(c => c.Chat(system, user, Priority.Notes, json: true, maxTokens: 1500, timeout: TrainingWork.Timeout, cancel: cancel.Token, step: "treino"), cancel.Token);
                translated = TrainingWork.Translated(json, trainAsked.Count);
            }
            catch (Exception e) when (e is LingException or OperationCanceledException or TimeoutException) { Log.Debug($"training: translation failed {e.GetType().Name}"); }
            if (cancel.IsCancellationRequested) return;
            if (translated is null) { TrainFail($"Não deu para traduzir as perguntas para o {TrayText.LanguageName(trainRun.Language)}. Tente de novo, ou treine em português."); return; }
            trainAsked = translated;
        }
        await Ask(cancel.Token);
    }

    async Task Ask(CancellationToken cancel)
    {
        trainPhase = TrainPhase.Asking;
        trainNotice = null;
        TrainRedraw();
        var said = await app.SayAloud(trainAsked[trainIndex], trainRun!.Language);
        if (cancel.IsCancellationRequested || trainPhase != TrainPhase.Asking) return;
        // "Responder já" stops the voice on purpose; only one that never started is said.
        if (!said && app.PreviewOut() is null) trainNotice = "Nenhum alto-falante: leia a pergunta na tela.";
        StartRecording(cancel);
    }

    void StartRecording(CancellationToken cancel)
    {
        if (app.OwnVoiceMic() is not { } mic) { TrainFail("Nenhum microfone: escolha um em Configurações › Microfone."); return; }
        var r = new DeviceRecorder(mic.Id);
        r.Start();
        if (r.Error is { } err) { TrainFail(err == "denied" ? "O Windows não deixou o Arara usar o microfone." : $"Não deu para abrir o microfone: {err}"); return; }
        trainRecorder = r;
        trainStarted = DateTime.UtcNow;
        trainPhase = TrainPhase.Recording;
        TrainRedraw();
        trainTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        trainTimer.Tick += (_, _) =>
        {
            if (trainRecorder is not { } rec || cancel.IsCancellationRequested) return;
            // Left the page: the training stops, no question is read to an empty room.
            if (pageHost.Content != prepView || prepTab != "treino") { StopTraining(keep: false); return; }
            var seconds = (DateTime.UtcNow - trainStarted).TotalSeconds;
            if (seconds >= 2.5 && rec.Captured == 0 && app.FakeMic is null)
            {
                Log.Debug("training: the microphone sends nothing");
                TrainFail($"O microfone “{mic.Name}” não está mandando som. Desligue e ligue o fone de novo, ou escolha outro em Configurações › Microfone.");
                return;
            }
            var heights = trainMeter.Next(rec.Level);
            for (int i = 0; i < trainBars.Length && i < heights.Length; i++) trainBars[i].Height = heights[i];
            if (trainClock is not null) trainClock.Text = TrainingWork.Clock(seconds) + " / " + TrainingWork.Clock(TrainingWork.MaxAnswer);
            if (seconds >= TrainingWork.MaxAnswer) _ = FinishAnswer(skip: false);
        };
        trainTimer.Start();
    }

    short[] StopRecorder()
    {
        trainTimer?.Stop();
        trainTimer = null;
        var pcm = trainRecorder?.Stop() ?? [];
        trainRecorder = null;
        return pcm;
    }

    async Task FinishAnswer(bool skip)
    {
        if (trainPhase != TrainPhase.Recording || trainCancel is not { } cts) return;
        var cancel = cts.Token;
        var pcm = StopRecorder();
        // The dev pipe's fakemic: the WAV is what is heard, as with the talk key.
        if (app.FakeMic is { } fake) pcm = Wav.Read(fake);
        var q = trainQuestions[trainIndex];
        var answer = new TrainingAnswer { Question = q.Question, Asked = trainAsked[trainIndex] };
        if (!skip)
        {
            // Without the last 0.3 s: the click on Terminei.
            if (pcm.Length > 4800) pcm = pcm[..^4800];
            answer.Seconds = Math.Round(pcm.Length / (double)Segmenter.Rate, 1);
            trainPhase = TrainPhase.Hearing;
            TrainRedraw();
            var language = trainRun!.Language;
            var pieces = TrainingWork.Pieces(pcm);
            var heard = await Task.WhenAll(pieces.Select(async piece =>
            {
                try { return await app.Translator.Hear(Wav.Bytes(piece), "pt", language, Priority.Speak, cancel); }
                catch (Exception e) when (e is LingException or OperationCanceledException) { Log.Debug($"training: a piece not heard {e.GetType().Name}"); return null; }
            }));
            if (cancel.IsCancellationRequested) return;
            answer.Said = string.Join(" ", heard.OfType<Heard>().Select(h => h.Original.Trim()).Where(t => t.Length > 0));
            answer.SaidPt = string.Join(" ", heard.OfType<Heard>().Select(h => (h.Translation ?? "").Trim()).Where(t => t.Length > 0));
            if (pieces.Count > 0 && heard.All(h => h is null) && pcm.Length > 0 && pcm.Max(x => Math.Abs((int)x)) >= 300) answer.Problem = "a fala não foi transcrita (o serviço de IA não respondeu).";
        }
        trainRun!.Answers.Add(answer);
        trainIndex++;
        if (trainIndex < trainQuestions.Count) await Ask(cancel);
        else await Review(cancel);
    }

    /// "Encerrar o treino": what was answered gets its feedback; nothing answered, back to the start.
    async Task EndTraining()
    {
        if (trainCancel is not { } cts) return;
        StopRecorder();
        app.StopPreview();
        if (trainRun is { } run && run.Answers.Any(a => !a.Skipped)) await Review(cts.Token);
        else StopTraining(keep: false);
    }

    async Task Review(CancellationToken cancel)
    {
        trainPhase = TrainPhase.Reviewing;
        TrainRedraw();
        var run = trainRun!;
        var prep = PrepStore.Load(trainPrep ?? "");
        await Task.WhenAll(run.Answers.Where(a => !a.Skipped && a.Problem is null).Select(async a =>
        {
            if (a.Said.Length == 0) { a.Comment = "Nada foi ouvido: confira o microfone e responda de novo num próximo treino."; return; }
            // The user's facts for the question: the vault's pieces, or the preparation's draft (made of them).
            string notes;
            try { notes = await Task.Run(() => app.Vault.Notes(a.Question)?.Text ?? ""); }
            catch (Exception e) { Log.Debug($"training: notes not read {e.GetType().Name}"); notes = ""; }
            if (notes.Trim().Length == 0) notes = prep?.Questions.FirstOrDefault(q => q.Question == a.Question)?.Draft ?? "";
            var (system, user) = TrainingWork.FeedbackPrompt(prep ?? new InterviewPrep { Company = run.Company }, a, notes);
            try
            {
                var json = await app.Services.Suggest.Run(c => c.Chat(system, user, Priority.Notes, json: true, maxTokens: TrainingWork.Tokens, timeout: TrainingWork.Timeout, cancel: cancel, step: "treino"), cancel);
                if (!TrainingWork.Fill(a, json, notes)) a.Problem = "o retorno veio num formato errado.";
            }
            catch (Exception e) when (e is LingException or OperationCanceledException or TimeoutException)
            {
                Log.Debug($"training: feedback failed {e.GetType().Name}");
                a.Problem = e is LingException { Failure: LingException.Kind.NoKey } ? "sem chave do serviço de sugestões." : "o serviço de IA não respondeu.";
            }
        }));
        if (cancel.IsCancellationRequested) return;
        trainNotice = null;
        if (app.TrainingFolder is { } folder)
        {
            try { trainNote = TrainingWork.WriteNote(run, folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Debug($"training: note not written {e.GetType().Name}");
                trainNotice = $"Não deu para gravar a nota em {FolderExportFormat.ShortPath(folder)}.";
            }
        }
        trainPhase = TrainPhase.Done;
        Log.Debug($"training: done, {run.Answers.Count} answers");
        TrainRedraw();
    }

    void TrainFail(string problem)
    {
        StopRecorder();
        app.StopPreview();
        trainCancel?.Cancel();
        trainProblem = problem;
        trainPhase = TrainPhase.Failed;
        Log.Debug("training: stopped by a problem");
        TrainRedraw();
    }

    /// Stops whatever is running (the voice, the recording, the calls on their way) and goes back
    /// to the start.
    void StopTraining(bool keep)
    {
        HaltTraining();
        if (!keep) { trainPhase = TrainPhase.Setup; trainRun = null; trainNotice = null; }
        TrainRedraw();
    }

    void HaltTraining()
    {
        trainCancel?.Cancel();
        trainCancel = null;
        StopRecorder();
        if (trainPhase is TrainPhase.Asking) app.StopPreview();
    }
}
