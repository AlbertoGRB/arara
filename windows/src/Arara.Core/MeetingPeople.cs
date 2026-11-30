using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Arara;

/// Fork (spec 013): the people of the meeting as the meeting app shows them (Meet, Teams, Zoom):
/// the names in its list of participants and on its captions.
public static class MeetingPeople
{
    // What a meeting app puts after a name: "(Host)", "(Você)", "[Externo]", "· Apresentando".
    static readonly Regex Tag = new(@"\s*(?:[\(\[][^\)\]]*[\)\]]|[·•|].*)\s*$");
    static readonly Regex Shape = new(@"^\p{L}[\p{L}\p{M}'’.\- ]*$");
    // The user's own tile and the app's own words, never someone's name.
    static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "you", "você", "voce", "me", "eu", "yo", "tú", "vous", "moi", "ich", "du", "presenter", "apresentação", "apresentando",
        "presentation", "presenting", "host", "anfitrião", "organizer", "organizador", "guest", "convidado", "participants", "participantes",
        "people", "pessoas", "captions", "legendas", "meeting", "reunião", "chat", "unknown", "desconhecido",
    };

    // Lower-case words a name may have: "Maria da Silva", "Ludwig van Beethoven".
    static readonly HashSet<string> Particles = new(StringComparer.Ordinal) { "da", "das", "de", "do", "dos", "e", "del", "la", "le", "di", "du", "van", "von", "der", "den", "y", "bin", "al" };

    /// A name as the meeting shows it, without its tags; null when it isn't a person's name: every
    /// word starts with a capital, but for "da", "de", "van" and the like ("Turn off microphone" isn't one).
    public static string? Clean(string shown)
    {
        var t = Regex.Replace(shown, @"\s+", " ").Trim();
        for (var before = ""; before != t;) { before = t; t = Tag.Replace(t, "").Trim(); }
        if (t.Length is < 2 or > 60 || NotNames.Contains(t) || !Shape.IsMatch(t)) return null;
        var words = t.Split(' ');
        if (words.Length > 5 || !words.All(w => char.IsUpper(w[0]) || Particles.Contains(w))) return null;
        return t;
    }

    // The user's own tile: "Alberto Gabriel (Você)", "Alberto (Host, me)".
    static readonly Regex MeTag = new(@"[\(\[][^\)\]]*\b(?:you|você|voce|me|eu|tú|vous|moi|ich)\b[^\)\]]*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// The names without tags, repeats or the user's own, in the order they were first seen.
    public static List<string> List(IEnumerable<string> shown)
    {
        var outp = new List<string>();
        foreach (var s in shown)
            if (!MeTag.IsMatch(s) && Clean(s) is { } n && !outp.Any(o => Same(o, n))) outp.Add(n);
        return outp;
    }

    /// The participant a spoken name stands for: the same name, or the only one with that first
    /// name ("Maria" → "Maria Silva"); null when none or several do.
    public static string? Match(string name, IReadOnlyList<string> people)
    {
        if (people.FirstOrDefault(p => Same(p, name)) is { } exact) return exact;
        var said = Key(name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (said.Length == 0) return null;
        var found = people.Where(p => Key(p).Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } w && w.Take(said.Length).SequenceEqual(said)).ToList();
        return found.Count == 1 ? found[0] : null;
    }

    /// The participant someone hands the word to by name: "Maria, what do you think?", "Over to
    /// you, João", "Any questions, Ana?" Only names on the list count, by their first name, with or
    /// without accents. "Thanks, Maria", "Maria, muito obrigado" and "Maria, that was great" don't:
    /// they come after Maria spoke. A name first counts with a question, a request ("Maria, tell
    /// us…") or a hand-over ("go ahead"), at the start of a sentence; thanking someone else and
    /// handing over ("Thanks. Over to you, Maria") counts.
    public static string? Addressed(string text, IReadOnlyList<string> people)
    {
        var t = Key(text);
        foreach (var p in people)
        {
            var first = Regex.Escape(Key(p).Split(' ')[0]);
            var thanked = new Regex(Thanks + @"(?:\s+(?:so much|a lot|muito|mesmo))?\s*[,!.]?\s*" + first + @"\b|\b" + first + @"\s*[,!.]?\s*(?:muito\s+)?" + Thanks, RegexOptions.CultureInvariant);
            if (thanked.IsMatch(t)) continue;
            var at = new Regex(@"(?:^|[.!?]\s+)(?:(?:hi|hey|ok|okay|so|and|now|oi|ola|entao|e|agora|bueno|alors)[,\s]+)?" + first + @"(?:\s*\?\s*$|\s*,\s*(?!" + Later + @")(?:please |por favor )?(?:" + Asks + @")\b|\s*,(?!" + Later + @").*\?\s*$)"
                + @"|\b(?:to you|with you|over to|com voce|para voce|contigo|a vous)[,\s]+" + first + @"\s*[.?!]*$"
                + @"|,\s*" + first + @"\s*\?$",
                RegexOptions.CultureInvariant);
            if (at.IsMatch(t)) return p;
        }
        return null;
    }

    // Lower case, no accents (Key): thanking, which comes after someone spoke; what asks someone to
    // speak, right after their name.
    const string Thanks = @"\b(?:thank you|thanks|thank|obrigad[oa]s?|valeu|gracias|merci|danke)";
    // Only requests: a question word without the question mark ("Maria, como eu disse…"), "fala"
    // alone ("João, fala comigo depois"), "pode" alone ("pode deixar", "pode ser") or "conte comigo"
    // doesn't hand the word over.
    const string Asks = @"can you|could you|would you|will you|can we|could we|do you|did you|are you|have you|what do you think|what about you"
        + @"|tell us|tell me|walk us|walk me|talk to us|talk to me|talk about|share|explain|describe|give us|give me|show us|show me|introduce"
        + @"|go ahead|your turn|over to you|the floor is yours"
        + @"|(?:voce )?(?:pode|poderia)(?: nos| me| se| pra gente| para a gente)? (?:falar|comentar|contar|explicar|mostrar|compartilhar|apresentar|descrever|dizer|detalhar|responder|comecar|continuar|seguir"
        + @"|dar(?! certo| errado| conta| tchau| um tempo| uma pausa)|passar(?!\s*[,.!]|\s*$| na frente| mal)|trazer|ir(?=\s*[.!]|\s*$| em frente| adiante)"
        + @"|prosseguir|resumir|complementar|elaborar|abrir(?! mao))"
        + @"|(?:me |nos )?conta (?:pra|para|como(?! certo| errado| ponto| falta)|um pouco|sobre|mais|ai)|me conta|nos conta|(?:me |nos )?conte (?:pra|para|como|um pouco|sobre|mais)|me conte|nos conte"
        + @"|(?:me |nos )?fal[ae] (?:um pouco|sobre|da|do|de|pra gente|para a gente|ai|mais)|o que voce acha|o que acha|qual (?:e )?(?:a )?sua opiniao"
        + @"|explica|explique|descreve|descreva|mostra|mostre|apresenta|apresente|me diz|sua vez|fique a vontade"
        + @"|puedes|podrias|cuentanos|adelante|tu peux|pourrais|a toi|a vous";
    // A request put off isn't the word now, in the clause right after the name: "give me a second,",
    // "me conta depois", "talk to me after the call", "fala mais tarde comigo". "Later" further on
    // doesn't put it off: "go ahead, we'll take questions later", "conta como ficou depois",
    // "give us a second example". Spec 021: any request verb with up to 3 small words before the
    // time ("pode responder depois", "me conta amanhã", "explica isso depois", "tell us more
    // later"), a wait ("one second", "só um minuto", "hold that thought", "deixa isso pra
    // depois") and a promise to come back ("we'll come back to you", "já volto com você"); a
    // question too ("Maria, pode responder depois?").
    const string When = @"(?:depois|mais tarde|outra hora|em outro momento|outro dia|amanha|semana que vem|na proxima|numa proxima|no final"
        + @"|later|tomorrow|next time|another time|some other time|offline|at the end|after (?:the|this) (?:call|meeting))";
    const string Later = @"[^.?!,]*?\b(?:give (?:me|us) (?:a |one )?(?:sec|second|seconds|minute|minutes|moment|min)(?=\s*(?:[,.!]|$)|\s+(?:to|while|please|and)\b)"
        + @"|(?:just |so )?(?:one|a|um|uma) (?:sec|second|moment|minute|segundo|minuto|momento|instante)(?=\s*(?:[,.!?]|$))"
        + @"|hold (?:on|that thought|that)\b|(?:segura|segure) (?:ai|essa|um pouco)\b|(?:deixa|deixe|vamos deixar) (?:isso |essa |essa pergunta |o resto )?(?:pra|para) depois"
        + @"|(?:we'?ll|we will|i'?ll|i will|let'?s) (?:come back|get back|return) to (?:you|that|it|this)\b"
        + @"|(?:ja |a gente |eu )?(?:volto|voltamos|retomo|retomamos) (?:em|a|pra|para|com) (?:voce|isso|ti)\b"
        + @"|(?:conta|conte|contar|fala|fale|falar|explica|explique|explicar|mostra|mostre|mostrar|manda|mande|mandar|responde|responda|responder"
        + @"|comenta|comente|comentar|detalha|detalhe|detalhar|tell|show|send|talk|ping|explain|answer|share|walk)"
        + @"(?: (?:me|us|to me|to us|comigo|pra mim|para mim|com a gente|pra gente|para a gente|isso|isto|essa|esse|aquilo|mais|more|about it|about that"
        + @"|that|this|it|the rest|o resto|melhor|direito|sobre isso)){0,3} " + When + @"\b)";

    /// What a meeting app's captions show, as (who, what they said): a name on its own line and
    /// the text under it (Meet, Teams), or "Name: text" on one line (Zoom). A line is a name when
    /// it is on the list, or, without a list, when it is shaped like one (capitalised words with
    /// no ending mark). With a list, a line shaped like a name that isn't on it (someone who came
    /// in later), or the user's own label ("Você"), ends the turn before it: what follows isn't
    /// the last named person's.
    public static List<(string Name, string Text)> Pairs(IReadOnlyList<string> texts, IReadOnlyList<string> people)
    {
        var outp = new List<(string, string)>();
        string? who = null;
        foreach (var raw in texts)
        {
            var t = Regex.Replace(raw, @"\s+", " ").Trim();
            if (t.Length == 0) continue;
            var colon = Regex.Match(t, @"^([^:]{2,60}):\s+(.+)$");
            if (colon.Success && Me(colon.Groups[1].Value)) { who = null; continue; }
            if (colon.Success && Named(colon.Groups[1].Value, people) is { } said)
            {
                who = said;
                outp.Add((said, colon.Groups[2].Value));
                continue;
            }
            if (colon.Success && Shaped(colon.Groups[1].Value) is not null) { who = null; continue; }
            if (Me(t)) { who = null; continue; }
            if (Named(t, people) is { } name) { who = name; continue; }
            if (people.Count > 0 && Shaped(t) is not null) { who = null; continue; }
            if (who is not null && Words(t).Count >= 2) outp.Add((who, t));
        }
        return outp;
    }

    static string? Named(string text, IReadOnlyList<string> people) =>
        people.Count > 0 ? Clean(text) is { } c ? Match(c, people) : null : Shaped(text);

    /// A line shaped like a name ("Priya Nair", "Carlos"): capitalised words, at most four, with no
    /// ending mark. A common word or phrase ("Yes", "Thank You", "Resumindo: …") isn't one: it stays
    /// in the turn it is in.
    static string? Shaped(string text) =>
        Clean(text) is { } n && !Regex.IsMatch(text.TrimEnd(), @"[.?!,;…]$") && n.Split(' ').Length <= 4 && !Common.Contains(Key(n)) ? n : null;

    // Lower case, no accents (Key): what a caption line may say on its own that no one is called.
    static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "yes", "yeah", "yep", "no", "nope", "ok", "okay", "right", "sure", "great", "cool", "nice", "perfect", "exactly", "absolutely",
        "correct", "agreed", "sorry", "true", "indeed", "totally", "definitely", "awesome", "thank you", "of course", "no problem", "got it",
        "thanks", "so", "well", "hello", "hi", "hey", "alright", "anyway", "basically", "summary", "note", "question", "answer", "important",
        "nota", "obs", "pergunta", "resposta", "importante", "atencao", "cuidado", "aviso", "dica", "exemplo", "observacao", "resumo", "conclusao",
        "sim", "nao", "isso", "certo", "beleza", "claro", "exato", "exatamente", "resumindo", "enfim", "entao", "bom", "otimo", "perfeito",
        "legal", "ta", "oi", "ola", "obrigado", "obrigada", "valeu", "pois", "tipo", "olha", "verdade", "fechado", "uhum", "aham", "combinado",
        "tranquilo", "show", "massa", "opa", "desculpa", "desculpe", "com certeza", "tudo bem", "tudo certo", "pois e", "por favor", "muito obrigado",
        "muito obrigada", "muito bem", "bom dia", "boa tarde", "boa noite",
        "si", "vale", "bueno", "gracias", "claro que si", "oui", "non", "merci", "ja", "nein", "danke", "also", "gut",
    };

    // The label a meeting app gives the user's own captions.
    static readonly HashSet<string> MeLabels = new(StringComparer.OrdinalIgnoreCase) { "you", "você", "voce", "eu", "me", "yo", "tú", "vous", "moi", "ich", "du" };

    static bool Me(string text) => MeLabels.Contains(text.Trim()) || (text.Length <= 60 && MeTag.IsMatch(text) && Clean(text) is not null);

    static bool Same(string a, string b) => Key(a) == Key(b);

    /// Lower case, no accents: "João" and "joao" are one name.
    static string Key(string s)
    {
        var d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
        return Regex.Replace(b.ToString(), @"\s+", " ");
    }

    /// The words of a sentence, the same way for a caption and a line: lower case, no accents.
    public static HashSet<string> Words(string text) =>
        Regex.Matches(Key(text), @"\p{L}[\p{L}'’]*|\d+").Select(m => m.Value).ToHashSet();
}

/// Fork (spec 013): how the reader knows the meeting window's panels, and what its dev shape file
/// (uiadump, for calibrating the reader) may say of a name.
public static class MeetingShape
{
    // What the captions' panel and the participants' list are called, in the apps' languages.
    public static readonly string[] CaptionWords = ["legenda", "caption", "subtítulo", "subtitulo", "subtitle", "transcri"];
    public static readonly string[] PeopleWords = ["participante", "participant", "pessoas", "people", "in this call", "nesta chamada", "in the meeting", "na reunião"];

    public static bool Has(string name, string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// A node's name in the shape file: written out only for a container (not a leaf) with a short
    /// name holding the apps' words ("Participants (3)"); otherwise how many words it has. A caption
    /// line is a leaf, so nothing said in the meeting reaches the file.
    public static string Label(string name, bool container, bool leaf)
    {
        if (name.Length == 0) return "";
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return container && !leaf && words <= 4 && (Has(name, CaptionWords) || Has(name, PeopleWords)) ? $" \"{name}\"" : $" «{words} palavras»";
    }
}

/// Fork (spec 013): which voice is whose name, from the meeting app's captions. Each line of the
/// other side is set against the captions of the last minute and a half: the name whose caption
/// holds most of its words gets a vote for the line's voice. A name spoken to ("Maria, what do you
/// think?") gives half a vote to the next other voice. Two votes, twice any other name's, settle it.
public sealed class CaptionVotes
{
    /// Seconds a caption stays to be matched.
    public const double Keep = 90;
    /// The share of a line's words a caption must hold, and by how much it must beat another name's.
    public const double Holds = 0.6, Margin = 0.2;
    /// Seconds a name spoken to waits for someone else to answer.
    public const double Answer = 15;

    sealed class Entry(string name, string text, double seen)
    {
        public string Name = name, Text = text;
        public double Seen = seen;
        public HashSet<string> Words = MeetingPeople.Words(text);
    }

    readonly object gate = new();
    readonly List<Entry> recent = [];
    // Per voice, per line: a line that grows (SessionStore.Words again) replaces its own vote.
    readonly Dictionary<int, Dictionary<string, (string Name, double Weight)>> votes = [];
    readonly HashSet<int> settled = [];
    (int Voice, string Name, double At)? spokenTo;

    /// The captions on screen now (MeetingPeople.Pairs), at `now` seconds on any clock. A caption
    /// that grew in place replaces the one it grew from.
    public void Saw(IEnumerable<(string Name, string Text)> captions, double now)
    {
        lock (gate)
        {
            foreach (var (name, text) in captions)
            {
                var same = recent.FindLast(e => e.Name == name && (text.StartsWith(e.Text, StringComparison.Ordinal) || e.Text.StartsWith(text, StringComparison.Ordinal)));
                if (same is null) recent.Add(new Entry(name, text, now));
                else
                {
                    if (text.Length > same.Text.Length) { same.Text = text; same.Words = MeetingPeople.Words(text); }
                    same.Seen = now;
                }
            }
            recent.RemoveAll(e => now - e.Seen > Keep);
        }
    }

    /// A line of the other side, heard at `now`: the name its voice settled on, once (null before,
    /// and after). `people` is the meeting's list, for names spoken to.
    public string? Heard(TranscriptLine line, double now, IReadOnlyList<string> people)
    {
        if (line.Speaker != "them" || line.Voice is not { } voice) return null;
        lock (gate)
        {
            recent.RemoveAll(e => now - e.Seen > Keep);
            var words = MeetingPeople.Words(line.Src);
            string? held = null;
            if (words.Count >= 3)
            {
                var scores = recent.GroupBy(e => e.Name)
                    .Select(g => (Name: g.Key, Score: g.Max(e => words.Count(w => e.Words.Contains(w)) / (double)words.Count)))
                    .OrderByDescending(s => s.Score).ToList();
                if (scores.Count > 0 && scores[0].Score >= Holds && (scores.Count == 1 || scores[0].Score - scores[1].Score >= Margin))
                    held = scores[0].Name;
            }
            Vote(voice, line.Id, held, 1);
            if (spokenTo is { } s && s.Voice != voice && now - s.At <= Answer) { Vote(voice, line.Id + "~", s.Name, 0.5); spokenTo = null; }
            else if (spokenTo is { } old && now - old.At > Answer) spokenTo = null;
            if (MeetingPeople.Addressed(line.Src, people) is { } to) spokenTo = (voice, to, now);
            return Settle(voice);
        }
    }

    void Vote(int voice, string line, string? name, double weight)
    {
        if (!votes.TryGetValue(voice, out var v)) votes[voice] = v = [];
        if (name is null) v.Remove(line);
        else v[line] = (name, weight);
    }

    string? Settle(int voice)
    {
        if (settled.Contains(voice) || !votes.TryGetValue(voice, out var v) || v.Count == 0) return null;
        var ranked = v.Values.GroupBy(x => x.Name).Select(g => (Name: g.Key, Total: g.Sum(x => x.Weight))).OrderByDescending(x => x.Total).ToList();
        var next = ranked.Count > 1 ? ranked[1].Total : 0;
        if (ranked[0].Total < 2 || ranked[0].Total < 2 * next) return null;
        settled.Add(voice);
        return ranked[0].Name;
    }
}
