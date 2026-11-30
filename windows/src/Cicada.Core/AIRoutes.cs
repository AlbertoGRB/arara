namespace Cicada;

/// One function's services in order (spec 006): the principal, then the reserve. A call goes to
/// the first one that can take it; when it fails because the service is out (no connection, time
/// out, a refused key, no credit, an HTTP error) the next one gets the same call. A service that
/// failed is tried last for `Rest` seconds, so the calls after it don't wait for it to fail again.
/// A reply in the wrong shape (Parse, Hijacked) is the answer's fault, not the service's: no switch.
public sealed class AIRoute
{
    public const double Rest = 60;

    readonly Func<IReadOnlyList<LingClient>> chain;
    readonly Func<DateTime> now;
    readonly Dictionary<string, DateTime> resting = [];
    readonly object gate = new();

    /// "ouvir" or "sugestões": the logs' name for it.
    public string Function { get; }
    /// The service that answered last (its provider id), null before the first answer.
    public string? Answered { get; private set; }
    /// The last service that failed and when, for "Ling falhou às 14:32".
    public (string Service, DateTimeOffset At)? LastFailure { get; private set; }
    public event Action? Changed;

    public AIRoute(string function, Func<IReadOnlyList<LingClient>> chain, Func<DateTime>? now = null)
    {
        Function = function;
        this.chain = chain;
        this.now = now ?? (() => DateTime.UtcNow);
    }

    /// The chain without repeats: the principal first.
    public IReadOnlyList<LingClient> Chain() => chain().DistinctBy(c => c.Provider.Id).ToList();

    /// The order the next call tries: services without a usable key are left out (all of them
    /// when none has one, so the call says why), and one resting goes after the others.
    public IReadOnlyList<LingClient> Order()
    {
        var all = Chain();
        var usable = all.Where(c => c.Usable).ToList();
        if (usable.Count == 0) return all;
        var t = now();
        lock (gate) return usable.OrderBy(c => resting.TryGetValue(c.Provider.Id, out var until) && until > t ? 1 : 0).ToList();
    }

    /// Who the next call goes to first (the screen's "em uso").
    public string? InUse => Order() is [var first, ..] ? first.Provider.Id : null;

    /// The reserve is the one in use.
    public bool OnReserve => Chain() is [var principal, ..] && InUse is { } id && id != principal.Provider.Id;

    public static bool Switches(LingException e) => e.Failure is not (LingException.Kind.Parse or LingException.Kind.Hijacked);

    public async Task<T> Run<T>(Func<LingClient, Task<T>> call, CancellationToken cancel = default)
    {
        var order = Order();
        if (order.Count == 0) throw new LingException(LingException.Kind.NoKey);
        for (int i = 0; ; i++)
        {
            var c = order[i];
            try
            {
                var result = await call(c);
                Succeeded(c.Provider.Id);
                return result;
            }
            catch (LingException e) when (Switches(e))
            {
                Failed(c.Provider.Id);
                if (i == order.Count - 1 || cancel.IsCancellationRequested) throw;
                Log.Debug($"ai route {Function}: {c.Provider.Id} failed ({e.Message}), trying {order[i + 1].Provider.Id}");
            }
        }
    }

    /// Fork (speed): the principal first; when it hasn't answered in `after(principal)` seconds, or
    /// its answer isn't `good`, the next one is asked the same and the first good answer is taken
    /// (a readable one that isn't good is kept for when neither is). Measured 2026-11-26: OpenAI
    /// heard a stretch in 1.1–1.9 s, but one in 11 s, and two short ones came back in a shape the
    /// parser couldn't read. The slower call isn't cancelled: its answer is just not used.
    public async Task<T> Race<T>(Func<LingClient, Task<T>> call, Func<LingClient, double> after, Func<T, bool> good, CancellationToken cancel = default)
    {
        var order = Order();
        if (order.Count < 2) return await Run(call, cancel);
        var (first, second) = (order[0], order[1]);
        var a = Attempt(first, call);
        await Task.WhenAny(a, Task.Delay(TimeSpan.FromSeconds(after(first)), cancel));
        T? kept = default; bool hasKept = false;
        LingException? error = null;
        void Note(Outcome<T> o) { if (o.Error is { } e) error ??= e; else if (!hasKept) { kept = o.Value; hasKept = true; } }
        var pending = new List<Task<Outcome<T>>>();
        if (a.IsCompleted)
        {
            var o = await a;
            if (o.Error is null && good(o.Value)) return o.Value;
            Note(o);
        }
        else pending.Add(a);
        cancel.ThrowIfCancellationRequested();
        // A reply in the wrong shape (Parse, Hijacked, or one `good` refuses) is the answer's fault:
        // the principal is asked once more, with the reserve, and the first good answer is taken.
        var unreadable = a.IsCompleted && (error is null || !Switches(error));
        var why = !a.IsCompleted ? $"not back in {after(first):0.#} s" : unreadable ? "unreadable, asked again" : "failed";
        Log.Debug($"ai route {Function}: {first.Provider.Id} {why}, asking {second.Provider.Id} too");
        pending.Add(Attempt(second, call));
        // An answer in the wrong shape is the answer's, not the service's: asked once more, it
        // usually comes right, and sooner than the reserve (OpenAI 1.1–1.9 s, Ling 2.4–5.8 s).
        if (unreadable) pending.Add(Attempt(first, call));
        while (pending.Count > 0)
        {
            var done = await Task.WhenAny(pending);
            pending.Remove(done);
            var o = await done;
            if (o.Error is null && good(o.Value)) return o.Value;
            Note(o);
        }
        if (hasKept) return kept!;
        throw error!;
    }

    readonly record struct Outcome<T>(T Value, LingException? Error);

    async Task<Outcome<T>> Attempt<T>(LingClient c, Func<LingClient, Task<T>> call)
    {
        try
        {
            var value = await call(c);
            Succeeded(c.Provider.Id);
            return new(value, null);
        }
        catch (LingException e)
        {
            if (Switches(e)) Failed(c.Provider.Id);
            return new(default!, e);
        }
    }

    void Succeeded(string id)
    {
        bool changed;
        lock (gate)
        {
            changed = Answered != id;
            Answered = id;
            resting.Remove(id);
        }
        if (changed)
        {
            Log.Debug($"ai route {Function}: answered by {id}");
            Changed?.Invoke();
        }
    }

    void Failed(string id)
    {
        lock (gate) resting[id] = now().AddSeconds(Rest);
        LastFailure = (id, DateTimeOffset.Now);
        Changed?.Invoke();
    }

    /// Settings changed (another service, a key): what failed before says nothing about the new chain.
    public void Reset()
    {
        lock (gate) { resting.Clear(); Answered = null; }
        LastFailure = null;
        Changed?.Invoke();
    }
}

/// The AI services by function (spec 006). `main` is the service in use (AiProvider): it hears,
/// translates and writes the notes, as before. Every other service a function names gets a client
/// of its own when first asked, with its own key file, check and start gate.
public sealed class AIServices
{
    readonly LingClient main;
    readonly AppSettings settings;
    readonly Func<string, LingClient> make;
    readonly Dictionary<string, LingClient> others = [];

    public AIRoute Hear { get; }
    public AIRoute Suggest { get; }
    /// Any client or route changed (a check finished, a reserve took over).
    public event Action? Changed;

    public AIServices(LingClient main, AppSettings settings, Func<string, LingClient> make, Func<DateTime>? now = null)
    {
        this.main = main; this.settings = settings; this.make = make;
        Hear = new AIRoute("ouvir", () => Chain(settings.AiProvider, settings.HearBackup), now);
        Suggest = new AIRoute("sugestões", () => Chain(settings.SuggestMain, settings.SuggestBackup), now);
        Hear.Changed += () => Changed?.Invoke();
        Suggest.Changed += () => Changed?.Invoke();
    }

    /// The services that can hear and those that can write a suggestion, in the menus' order.
    public static readonly string[] Hearers = ["ling", "openai"];
    public static readonly string[] Writers = ["openai", "ling", "gemini", "claude", "deepseek"];

    IReadOnlyList<LingClient> Chain(params string[] ids) =>
        ids.Where(id => AIProvider.Find(id) is not null).Select(For).ToList();

    /// The client for a service: the one in use, or its own.
    public LingClient For(string id)
    {
        if (id == settings.AiProvider) return main;
        lock (others)
        {
            if (others.TryGetValue(id, out var c)) return c;
            others[id] = c = make(id);
            c.Changed += () => Changed?.Invoke();
            return c;
        }
    }

    /// The service in use, its key or its address changed: every client kept reads its key again.
    public void KeysChanged()
    {
        List<LingClient> kept;
        lock (others) kept = [.. others.Values];
        foreach (var c in kept) c.KeyChanged();
    }

    /// The clients made so far, besides the main one (to check them at launch).
    public IReadOnlyList<LingClient> Others() { lock (others) return others.Values.Where(c => c != main && c.Provider.Id != settings.AiProvider).ToList(); }

    /// The user's own voice is Ling's: whichever client Ling has.
    public LingClient Cloner => For("ling");

    /// The voice that speaks when the user's own can't (VoiceBackup "openai:marin"): the client and
    /// the voice, or null for none (Windows' voice speaks).
    public (LingClient Client, string Voice)? VoiceReserve =>
        settings.VoiceBackup.Split(':', 2) is [var id, var voice] && AIProvider.Find(id) is { HasVoices: true } ? (For(id), voice) : null;
}
