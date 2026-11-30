namespace Arara;

/// Fork (005, Primeiros Passos / Conexões): everything a call needs on one page, each green,
/// yellow or red with what to do. Built from plain facts the app gathers, so the rules are tested
/// without devices or keys. Portuguese only, as the fork's own screens are.
public static class Connections
{
    /// Ok: ready. Warn: works, but look (a reserve covers, not checked yet, an optional part off).
    /// Fail: the call misses it.
    public enum State { Ok, Warn, Fail }

    /// One row. `Page` is where it is fixed: a settings page ("ai", "base", "speak", "privacy") or
    /// "onboarding:<step>" for the first steps' test.
    public sealed record Row(string Id, string Title, State State, string Detail, string Page);

    /// A service's key as the app knows it. Busy: the key is fine and the service is busy or erred
    /// (it passes by itself). Failed: only the user can fix it.
    public enum Key { None, Unchecked, Checking, Ok, Busy, Failed }

    public sealed record Service(string Name, Key Key, string? Problem = null);

    public sealed record Facts
    {
        public required Service Hear { get; init; }
        public Service? HearReserve { get; init; }
        public required Service Suggest { get; init; }
        public Service? SuggestReserve { get; init; }
        /// The voice's principal as said ("OpenAI · marin", "sua voz"), and its service (none for Windows').
        public required string Voice { get; init; }
        public Service? VoiceService { get; init; }
        public bool VoiceIsOwn { get; init; }
        public bool OwnVoiceRecorded { get; init; }
        /// Languages set apart to the user's own voice while the principal is another ("en").
        public IReadOnlyList<string> OwnVoiceLanguages { get; init; } = [];
        public bool Speak { get; init; }
        /// Windows' default playback device: what the call is heard from.
        public string? Speakers { get; init; }
        public bool SpeakersAreCable { get; init; }
        public string? Mic { get; init; }
        public string? VoiceOut { get; init; }
        public bool VoiceOutIsCable { get; init; }
        public bool CableInstalled { get; init; }
        public bool VaultOn { get; init; }
        /// The vault's name when one is found.
        public string? Vault { get; init; }
        public int VaultNotes { get; init; }
        public bool Profile { get; init; }
        public bool ExportOn { get; init; }
        public string? ExportFolder { get; init; }
        public string? ExportProblem { get; init; }
        /// Fork (010): the calls on now, as said ("Discord", "Chrome (navegador)").
        public IReadOnlyList<string> InCall { get; init; } = [];
        /// Spec 019: the programs reading CABLE Output now (the meeting app hearing Arara), as said.
        public IReadOnlyList<string> CableHeardBy { get; init; } = [];
        /// Programs other than Arara playing into CABLE Input: their sound goes to the room, and the
        /// user hears nothing from them.
        public IReadOnlyList<string> CablePlayedBy { get; init; } = [];
        public bool MicBluetooth { get; init; }
        /// The mic passing into the cable is echo-cancelled; null while it isn't passing.
        public bool? RelayEchoCancelled { get; init; }
        /// Where the call plays is a loudspeaker the mic hears (CableRoute.Loud).
        public bool CallOnSpeakers { get; init; }
        /// Why the mic couldn't be passed into the cable.
        public string? RelayProblem { get; init; }
    }

    /// In the order a call uses them: hear, answer, the base, the call's sound, my voice out, the record.
    public static List<Row> Build(Facts f) =>
    [
        ServiceRow("hear", "Ouvir e traduzir", f.Hear, f.HearReserve),
        ServiceRow("suggest", "Sugestões de resposta", f.Suggest, f.SuggestReserve),
        Base(f),
        Call(f),
        Mic(f),
        Voice(f),
        Out(f),
        Export(f),
    ];

    static Row ServiceRow(string id, string title, Service main, Service? reserve)
    {
        var (state, detail) = Said(main);
        var covered = reserve is { Key: Key.Ok or Key.Busy };
        if (reserve is not null)
        {
            detail += $" · reserva: {reserve.Name}" + reserve.Key switch { Key.None => " (sem chave)", Key.Failed => " (com problema)", _ => "" };
            if (state == State.Fail && covered) { state = State.Warn; detail += ", que cobre por enquanto"; }
        }
        return new(id, title, state, detail, "ai");
    }

    /// One service in words: how its key stands.
    static (State, string) Said(Service s) => s.Key switch
    {
        Key.None => (State.Fail, $"Falta a chave da {s.Name}"),
        Key.Failed => (State.Fail, $"{s.Name}: {s.Problem ?? "a chave não passou na conferência"}"),
        Key.Checking => (State.Warn, $"{s.Name} · conferindo a chave…"),
        Key.Unchecked => (State.Warn, $"{s.Name} · chave ainda não conferida"),
        Key.Busy => (State.Warn, $"{s.Name}: {s.Problem ?? "ocupada agora"}; a chave está certa"),
        _ => (State.Ok, $"{s.Name} · chave conferida"),
    };

    /// What a failed check means, in Portuguese.
    public static string Problem(AICheck.Reason why) => why switch
    {
        AICheck.Reason.Unreachable => "sem conexão com o serviço",
        AICheck.Reason.BadAddress => "endereço inválido",
        AICheck.Reason.InvalidKey => "a chave foi recusada",
        AICheck.Reason.MgmtKey => "é uma chave de gerenciamento, não de uso",
        AICheck.Reason.NoCredit => "sem crédito na conta",
        AICheck.Reason.NoModel => "o modelo não foi encontrado",
        AICheck.Reason.NoJSON => "o modelo não devolve JSON",
        AICheck.Reason.Deaf => "o modelo não ouve áudio",
        AICheck.Reason.Busy => "ocupada agora",
        _ => "erro no serviço",
    };

    static Row Base(Facts f)
    {
        const string title = "Base das respostas";
        var profile = f.Profile ? " e o profile.md" : "";
        if (f.VaultOn && f.Vault is { } v)
            return f.VaultNotes > 0
                ? new("base", title, State.Ok, $"Cofre «{v}» · {f.VaultNotes} {(f.VaultNotes == 1 ? "nota" : "notas")}{profile}", "base")
                : new("base", title, f.Profile ? State.Warn : State.Fail, $"Cofre «{v}» sem notas nas pastas escolhidas{(f.Profile ? "; só o profile.md" : "")}", "base");
        var why = f.VaultOn ? "Nenhum cofre do Obsidian encontrado" : "Cofre desligado";
        return f.Profile
            ? new("base", title, State.Warn, $"{why}; só o profile.md", "base")
            : new("base", title, State.Fail, $"{why} e sem profile.md: as sugestões não têm de onde sair", "base");
    }

    static Row Call(Facts f)
    {
        const string title = "Som da chamada";
        if (f.Speakers is null) return new("call", title, State.Fail, "Nenhum alto-falante: o app não tem o que ouvir", "onboarding:1");
        if (f.SpeakersAreCable) return new("call", title, State.Fail, $"O som do PC está indo para o {f.Speakers}: você não ouve a chamada", "speak");
        if (f.CablePlayedBy.Count > 0)
            return new("call", title, State.Fail, $"{Join(f.CablePlayedBy)} toca no CABLE Input: você não ouve a chamada; no app, escolha seus fones ou a caixa como alto-falante", "speak");
        var on = f.InCall.Count > 0 ? $" · em chamada: {string.Join(", ", f.InCall)}" : "";
        return new("call", title, State.Ok, $"{f.Speakers} · o app ouve o que toca aqui{on}", "onboarding:1");
    }

    // The microphone, the voice and its output only matter when the speech is interpreted.
    static State Needed(Facts f) => f.Speak ? State.Fail : State.Warn;

    static string Join(IReadOnlyList<string> names) => string.Join(", ", names);

    /// Spec 019: any mic works; what the row says is how it reaches the call.
    static Row Mic(Facts f)
    {
        const string title = "Seu microfone";
        if (f.Mic is not { } m) return new("mic", title, Needed(f), "Nenhum microfone encontrado", "speak");
        if (f.RelayProblem is { } p) return new("mic", title, State.Fail, $"{m}: {p}", "speak");
        if (f.RelayEchoCancelled == false && f.CallOnSpeakers)
            return new("mic", title, State.Warn, $"{m} · sem cancelamento de eco e a chamada sai na caixa de som: a outra pessoa pode se ouvir; use fones", "speak");
        var bluetooth = f.MicBluetooth ? " · Bluetooth: na chamada o fone fica em viva-voz, com som de telefone" : "";
        var through = f.CableHeardBy.Count > 0 ? " · passa para a chamada pelo VB-Cable" : "";
        return new("mic", title, State.Ok, m + bluetooth + through, "speak");
    }

    static Row Voice(Facts f)
    {
        const string title = "Voz traduzida";
        if (!f.Speak) return new("voice", title, State.Warn, "Interpretação desligada: sua fala não sai traduzida em voz", "speak");
        if (f.VoiceIsOwn && !f.OwnVoiceRecorded) return new("voice", title, State.Fail, "A voz principal é a sua, mas ela ainda não foi gravada", "speak");
        if (f.VoiceService is { Key: Key.None or Key.Failed } s) return new("voice", title, State.Fail, $"{f.Voice} · {Said(s).Item2}", "ai");
        if (!f.VoiceIsOwn && f.OwnVoiceLanguages.Count > 0)
            return new("voice", title, State.Warn, $"{f.Voice} · {string.Join(", ", f.OwnVoiceLanguages)} com a sua voz, que leva de 3 a 8 s para começar", "ai");
        return new("voice", title, State.Ok, f.Voice, "ai");
    }

    static Row Out(Facts f)
    {
        const string title = "Saída da voz";
        if (f.VoiceOut is not { } o) return new("out", title, Needed(f), "VB-Cable não instalado e nenhuma saída escolhida", "speak");
        if (f.VoiceOutIsCable)
        {
            // Spec 019: who reads the cable's other end is known; a call on another mic misses it.
            if (f.CableHeardBy.Count > 0) return new("out", title, State.Ok, $"{o} · {Join(f.CableHeardBy)} ouve o CABLE Output", "speak");
            if (f.Speak && f.InCall.Count > 0)
                return new("out", title, State.Fail, $"{Join(f.InCall)} não está no CABLE Output: a outra pessoa não ouve você pelo Arara; no app da chamada, escolha CABLE Output como microfone", "speak");
            return new("out", title, State.Ok, $"{o} · na chamada, escolha CABLE Output como microfone", "speak");
        }
        // Another output is a choice (another sound system), but the call hears the voice only
        // through the cable or what that choice feeds.
        return new("out", title, State.Warn, f.CableInstalled
            ? $"{o} · a voz sai aqui, não na chamada; para a outra pessoa ouvir, escolha CABLE Input"
            : $"{o} · a voz sai aqui, não na chamada; para a outra pessoa ouvir, instale o VB-Cable", "speak");
    }

    static Row Export(Facts f)
    {
        const string title = "Salvar no Obsidian";
        if (!f.ExportOn) return new("export", title, State.Warn, "Desligado: as chamadas não vão para o cofre", "privacy");
        if (f.ExportProblem is { } p) return new("export", title, State.Fail, $"{f.ExportFolder}: {p}", "privacy");
        return new("export", title, State.Ok, $"{f.ExportFolder} · chamadas, respostas e perguntas sem base", "privacy");
    }

    static readonly (string Title, string[] Ids)[] GroupIds =
    [
        ("Para ouvir", ["hear", "call"]),
        ("Para responder", ["suggest", "base"]),
        ("Para falar no outro idioma", ["mic", "voice", "out"]),
        ("Para guardar", ["export"]),
    ];

    /// Spec 015: the page's four groups, each row in the call's order; a row no group names
    /// still shows, under "Outras" at the end.
    public static List<(string Title, List<Row> Rows)> Groups(IReadOnlyList<Row> rows)
    {
        var groups = GroupIds.Select(g => (g.Title, rows.Where(r => g.Ids.Contains(r.Id)).ToList())).ToList();
        groups.Add(("Outras", rows.Where(r => !GroupIds.Any(g => g.Ids.Contains(r.Id))).ToList()));
        return groups.Where(g => g.Item2.Count > 0).ToList();
    }

    /// The line over the list.
    public static string Summary(IReadOnlyList<Row> rows)
    {
        var fail = rows.Count(r => r.State == State.Fail);
        var warn = rows.Count(r => r.State == State.Warn);
        if (fail > 0) return fail == 1 ? "Falta 1 coisa para a chamada" : $"Faltam {fail} coisas para a chamada";
        return warn == 0 ? "Tudo pronto para a chamada" : warn == 1 ? "Pronto, com 1 aviso" : $"Pronto, com {warn} avisos";
    }
}
