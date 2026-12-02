using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Arara;

/// A piece of a note: the note's name, the heading it sits under ("" before the first) and its
/// text, already cleaned.
public sealed record VaultPiece(string Note, string Heading, string Text);

/// Where the base comes from: the vault, its folders that go in, the notes left out by name, and
/// the folder the app exports meetings to (never read, even inside a chosen folder). Spec 023:
/// `Answers`, the user's answers to the questions without base, is read even inside it.
public sealed record VaultSource(string Root, IReadOnlyList<string> Folders, IReadOnlyList<string> Skip, string? Exclude, string? Answers = null);

/// Fork (spec 008): the user's Obsidian vault as the base for the answers. Only the chosen
/// folders' own notes are read, not their subfolders; each note is cut at its headings, and
/// e-mails, phones, CPF, CNPJ and keys are taken out before a piece can leave the PC. For each
/// question the pieces that talk about it are picked on the PC (BM25), within Budget.
public sealed class VaultBase
{
    /// Characters of notes that go with one question, and at most this many pieces.
    public const int Budget = 5000;
    public const int MaxPieces = 6;
    /// Pieces of one note per question: the others get a turn.
    public const int PerNote = 2;
    const int PieceSize = 1200;
    /// A heading with a line under it ("Links", "Pasta") says too little to answer with.
    const int MinPiece = 80;

    readonly Func<VaultSource?> source;
    readonly object gate = new();
    string? signature;
    Index? index;

    public VaultBase(Func<VaultSource?> source) => this.source = source;

    /// The vault to read: the chosen folder when it exists; else the vault the meetings are
    /// exported into (the user's own, not Obsidian's sandbox); else the first one Obsidian knows.
    public static string? Root(string chosen, string exportFolder = "", IReadOnlyList<string>? vaults = null)
    {
        if (chosen.Length > 0) return Directory.Exists(chosen) ? chosen : null;
        vaults ??= FolderExportFormat.ObsidianVaults();
        return (exportFolder.Length > 0 ? FolderExportFormat.Vault(exportFolder, vaults) : null) ?? vaults.FirstOrDefault();
    }

    /// Notes and pieces in the base now; (0, 0) with no vault.
    public (int Notes, int Pieces) Size()
    {
        var i = Current();
        return i is null ? (0, 0) : (i.Notes, i.Pieces.Count);
    }

    /// The pieces for a question, written for the prompt; null when there is no vault at all.
    /// The pieces as the prompt takes them, how many, and the notes they are from (spec 009: the
    /// meeting's file links them).
    public (string Text, int Count, IReadOnlyList<string> Notes)? Notes(string question)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        if (Current() is not { } i) return null;
        var found = i.Find(question);
        var text = Format(found);
        Log.Debug($"vault: {found.Count} pieces, {text.Length} chars in {watch.ElapsedMilliseconds} ms");
        return (text, found.Count, found.Select(p => p.Note).Distinct().ToList());
    }

    /// The pieces for a question (the dev pipe's "vault find").
    public IReadOnlyList<VaultPiece> Find(string question) => Current()?.Find(question) ?? [];

    public static string Format(IEnumerable<VaultPiece> pieces)
    {
        var b = new StringBuilder();
        foreach (var p in pieces)
        {
            b.Append("### ").Append(p.Note);
            if (p.Heading.Length > 0) b.Append(" › ").Append(p.Heading);
            b.Append('\n').Append(p.Text).Append("\n\n");
        }
        return b.ToString().TrimEnd();
    }

    /// Read again only when a note was added, removed or changed.
    Index? Current()
    {
        if (source() is not { } s) return null;
        var files = NoteFiles(s);
        var sign = s.Root + "|" + string.Join("|", files.Select(f => $"{f}:{File.GetLastWriteTimeUtc(f).Ticks}"));
        lock (gate)
        {
            if (sign == signature && index is not null) return index;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var pieces = new List<VaultPiece>();
            foreach (var f in files)
            {
                try { pieces.AddRange(Pieces(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Debug($"vault: a note not read {e.GetType().Name}"); }
            }
            index = new Index(pieces, files.Count);
            signature = sign;
            Log.Debug($"vault: read {files.Count} notes, {pieces.Count} pieces in {watch.ElapsedMilliseconds} ms");
            return index;
        }
    }

    /// The chosen folders' own .md notes, without the skipped ones and the export folder.
    public static List<string> NoteFiles(VaultSource s)
    {
        var skip = s.Skip.Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var root = Path.GetFullPath(s.Root);
        var exclude = s.Exclude is { Length: > 0 } ex ? Path.GetFullPath(ex) : null;
        var files = new List<string>();
        foreach (var folder in s.Folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // A folder is a path inside the vault: "..\" can't reach out of it.
            var dir = Path.GetFullPath(Path.Combine(root, folder.Replace('/', Path.DirectorySeparatorChar)));
            if (!FolderExportFormat.Under(dir, root) || !Directory.Exists(dir)) continue;
            if (exclude is not null && FolderExportFormat.Under(dir, exclude)) continue;
            files.AddRange(Directory.GetFiles(dir, "*.md", SearchOption.TopDirectoryOnly)
                .Where(f => !skip.Contains(Path.GetFileNameWithoutExtension(f))).Order(StringComparer.Ordinal));
        }
        // The answers are the user's own words, wherever the export folder is; a note with only
        // its question gives no piece.
        if (s.Answers is { Length: > 0 } answers && Directory.Exists(answers))
            files.AddRange(Directory.GetFiles(Path.GetFullPath(answers), "*.md", SearchOption.TopDirectoryOnly)
                .Where(f => !skip.Contains(Path.GetFileNameWithoutExtension(f)) && !files.Contains(f, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.Ordinal));
        return files;
    }

    // MARK: Pieces

    static readonly Regex Front = new(@"\A---[ \t]*\r?\n.*?\r?\n---[ \t]*(\r?\n|\z)", RegexOptions.Singleline);
    static readonly Regex Fence = new(@"^[ \t]*(```|~~~).*?^[ \t]*\1[^\n]*$", RegexOptions.Singleline | RegexOptions.Multiline);
    static readonly Regex Comment = new(@"<!--.*?-->|%%.*?%%", RegexOptions.Singleline);
    static readonly Regex Embed = new(@"!\[\[[^\]]*\]\]|!\[[^\]]*\]\([^)]*\)");
    static readonly Regex WikiLink = new(@"\[\[([^\]|#]*)(?:#[^\]|]*)?(?:\|([^\]]*))?\]\]");
    static readonly Regex MdLink = new(@"\[([^\]]+)\]\([^)]*\)");
    static readonly Regex Heading = new(@"^#{1,6}[ \t]+(.+?)[ \t#]*$");

    /// A note cut at its headings, cleaned; pieces under 40 characters are left out and longer
    /// ones than PieceSize are cut at their paragraphs.
    public static List<VaultPiece> Pieces(string note, string text)
    {
        text = Front.Replace(text, "", 1);
        text = Fence.Replace(text, "");
        text = Comment.Replace(text, "");
        text = Embed.Replace(text, "");
        text = WikiLink.Replace(text, m => m.Groups[2].Success && m.Groups[2].Value.Trim().Length > 0 ? m.Groups[2].Value : m.Groups[1].Value);
        text = MdLink.Replace(text, "$1");
        text = Clean(text);
        var pieces = new List<VaultPiece>();
        var heading = "";
        var body = new StringBuilder();
        void Close()
        {
            foreach (var part in Split(body.ToString())) pieces.Add(new VaultPiece(note, heading, part));
            body.Clear();
        }
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var h = Heading.Match(raw.Trim());
            if (h.Success) { Close(); heading = h.Groups[1].Value.Replace("**", "").Trim(); continue; }
            body.Append(raw.TrimEnd()).Append('\n');
        }
        Close();
        return pieces;
    }

    static IEnumerable<string> Split(string body)
    {
        var paragraphs = Regex.Split(body.Trim(), @"\n[ \t]*\n+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var b = new StringBuilder();
        foreach (var p in paragraphs.SelectMany(Cut))
        {
            if (b.Length > 0 && b.Length + 1 + p.Length > PieceSize) { if (b.Length >= MinPiece) yield return b.ToString(); b.Clear(); }
            if (b.Length > 0) b.Append('\n');
            b.Append(p);
        }
        if (b.Length >= MinPiece) yield return b.ToString();
    }

    /// A paragraph longer than a piece, cut at the last space before PieceSize.
    static IEnumerable<string> Cut(string p)
    {
        while (p.Length > PieceSize)
        {
            var at = p.LastIndexOf(' ', PieceSize);
            if (at < PieceSize / 2) at = PieceSize;
            yield return p[..at].Trim();
            p = p[at..].Trim();
        }
        if (p.Length > 0) yield return p;
    }

    // MARK: Personal data

    static readonly (Regex Pattern, string With)[] Private =
    [
        (new(@"\b(?:sk|pk|rk)-[A-Za-z0-9_-]{16,}"), "[chave]"),
        (new(@"\beyJ[A-Za-z0-9_-]{20,}(?:\.[A-Za-z0-9_-]+)*"), "[chave]"),
        (new(@"\bgh[pousr]_[A-Za-z0-9]{20,}\b"), "[chave]"),
        (new(@"\bAKIA[A-Z0-9]{16}\b"), "[chave]"),
        (new(@"\bxox[abprs]-[A-Za-z0-9-]{10,}"), "[chave]"),
        // Supabase (sbp_), Stripe (rk_live_…) and the like: a short prefix, an underscore, a long tail with digits.
        (new(@"\b[a-z]{2,8}_(?:[a-z]{2,8}_)?(?=[A-Za-z0-9]*\d)[A-Za-z0-9]{20,}\b"), "[chave]"),
        (new(@"\bAIza[0-9A-Za-z_-]{35}\b"), "[chave]"),
        // The password in a link ("postgres://user:abc123@host", "redis://:abc123@cache"), up to the
        // last "@", since a password can have "@" or "/" in it ("p@ss@host").
        (new(@"(?i)\b([a-z][a-z0-9+.-]*://[^\s:/@]*:)\S*@"), "$1[removido]@"),
        // An API key's value, whatever it looks like (spec 008: "api_key=").
        (new(@"(?i)(?<![A-Za-z0-9])(api[_ -]?key|access[_ -]?key)(?![A-Za-z0-9])([^:=\n]{0,30}?[:=][ \t]*)(?:""[^""\n]*""|'[^'\n]*'|`[^`\n]*`|[^\s""'`]+)"), "$1$2[removido]"),
        // A token's, when it looks like one (8+ characters with a digit) or is quoted: "token: JWT em
        // cookie" stays.
        (new(@"(?i)(?<![A-Za-z0-9])(token)(?![A-Za-z0-9])([^:=\n]{0,30}?[:=][ \t]*)(?:""[^""\n]*""|'[^'\n]*'|`[^`\n]*`|(?=[^\s""'`]{8,})(?=[^\s""'`]*\d)[^\s""'`]+)"), "$1$2[removido]"),
        (new(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b"), "[chave]"),
        (new(@"\b[A-Fa-f0-9]{32,}\b"), "[chave]"),
        (new(@"\b(?=[A-Za-z0-9_-]*\d)(?=[A-Za-z0-9_-]*[A-Z])(?=[A-Za-z0-9_-]*[a-z])[A-Za-z0-9_-]{32,}\b"), "[chave]"),
        (new(@"(https?://[^\s?#)\]]+)\?[^\s)\]]*"), "$1"),
        (new(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}"), "[e-mail]"),
        (new(@"\b\d{2}\.?\d{3}\.?\d{3}/?\d{4}-?\d{2}\b"), "[CNPJ]"),
        (new(@"\b\d{3}\.?\d{3}\.?\d{3}-?\d{2}\b"), "[CPF]"),
        (new(@"(?:\+?55[ \t]?)?\(?\b\d{2}\)?[ \t.-]?9?\d{4}[ \t.-]?\d{4}\b"), "[telefone]"),
        // Without the area code: a mobile ("91234-5678") and a landline ("3241-5566"), wherever they
        // are, in lists too ("3241-5566/5567", "3241-5566,3241-5567"). A span of years ("2025-2026"),
        // of round thousands ("2000-5000"), ports and screen sizes, and numbers that count something
        // ("2048 4096 bits", "2500-3000 reais") stay.
        (new(@"(?<![\w.$-])9\d{4}[ \t.-]\d{4}\b(?:/\d{2,5}\b)*(?![.-]\d)"), "[telefone]"),
        (new(@"(?i)(?<![\w.$-])(?<!\b(?:portas?|ports?|resolu[cç][aã]o|resolution)[ \t]+)(?!(?:19|20)\d{2}[ \t.-](?:19|20)\d{2}\b)(?![2-5]000[ \t.-]\d000\b)[2-5]\d{3}[ \t.-]\d{4}\b(?:/\d{2,5}\b)*(?![.-]\d)" +
            @"(?![ \t]+(?:pacientes|clientes|usu[aá]rios|users|pessoas|people|patients|customers|alunos|empresas|cl[ií]nicas|bits|bytes|[kmg]b|ms|px|pixels|linhas|lines|registros|records|rows|requisi[cç][oõ]es|requests|pedidos|orders|tokens|caracteres|characters|palavras|words|testes|tests|horas|hours|dias|days|reais|d[oó]lares|dollars)\b)"), "[telefone]"),
    ];

    /// Keys, e-mails, CNPJ, CPF and phones out; a link keeps its address without its query.
    public static string Clean(string text)
    {
        text = Passwords(text);
        foreach (var (pattern, with) in Private) text = pattern.Replace(text, with);
        return text;
    }

    // MARK: Passwords

    const string Removed = "[removido]";

    // The word, on its own ("Senha", "senhas", "senha1", "Passwords") or glued to a name however
    // code and config glue it ("adminPassword", "DBPassword", "dbpassword", "userPWD",
    // "confirmarsenha", "campoDeSenha"). "Desenha", "resenha", "secretaria", "secretário" and
    // "secretamente" aren't passwords. Spec 021: in the other languages too (contraseña, mot de
    // passe, Passwort, 密码, パスワード, 비밀번호), but not 암호화 (encryption).
    const string PasswordWords = @"(?<![dDrR][eE])(?i:senha)|(?<=[\p{L}\p{N}])Senha|(?i:password|passwd|pwd|secret(?!ar|ár|amente)|contrase(?:ñ|n)a|mot de passe|passwort|kennwort)"
        + @"|(?<![\p{L}\p{N}])(?i:mdp)(?![\p{L}\p{N}])|密码|密碼|口令|パスワード|暗証番号|비밀번호|패스워드|암호(?!화)";
    static readonly Regex PasswordWord = new(PasswordWords);

    // Spec 021: "A senha é abc", "senha do Wi-Fi do escritório é abc", "my password is abc", "la
    // contraseña es abc", "le mot de passe est abc", "das Passwort ist abc": a verb up to 4 words
    // after the word, where a colon would be. Not past a comma or a table's "|" ("a tela de senha,
    // que foi feita em React").
    static readonly Regex Verb = new(@"\G(?:[ \t]+[^\s.!?;:=：＝,|]{1,30}){0,4}?[ \t]+(?i:é|eh|era|foi|será|sera|is|was|es|est|ist|war)(?![\p{L}\p{N}'’])");
    // 密码是abc, パスワードはabc, 비밀번호는 abc: the particle right after the word.
    static readonly Regex Particle = new(@"\G[ \t]*(?:是|为|為|は|는|은)");
    // <password>abc</password>, <senha><![CDATA[abc]]></senha>: the value between the tags.
    static readonly Regex XmlValue = new(@"(?s)(?<open><(?<tag>[\w:.-]*?(?:" + PasswordWords + @")[\w:.-]*)(?:\s[^<>]*)?>)(?:<!\[CDATA\[.*?\]\]>|[^<]){1,2000}?(?<close></\k<tag>\s*>)");
    // A Markdown table: "| Serviço | Senha |", its rule "|---|---|", its rows.
    static readonly Regex TableRow = new(@"^[ \t>]*\|.*\|[ \t]*\r?$");
    static readonly Regex TableRule = new(@"^[ \t>]*\|?[ \t:|-]*-{3,}[ \t:|-]*\r?$");

    static readonly Regex ListItem = new(@"^[ \t]*(?:>[ \t]*)*(?:[-*+]|\d+[.)])[ \t]+(?:\[[ xX]\][ \t]+)?");
    static readonly Regex Blank = new(@"^[ \t>]*\r?$");
    // Blank, in a callout too ("> "), or a rule ("---").
    static readonly Regex Filler = new(@"^[ \t>]*(?:(?:[-*_=][ \t]*){3,})?\r?$");
    static readonly Regex FenceLine = new(@"^[ \t>]*(?:```|~~~)");
    static readonly Regex HeadingLine = new(@"^[ \t>]*#{1,6}[ \t]");
    // Formatting around a label ("<mark>Senha:</mark>").
    static readonly Regex TagAt = new(@"\G(?i:</?(?:mark|b|strong|i|em|u|s|del|span|code|kbd|font|small|sup|sub)\b[^<>]{0,200}>)");
    static readonly Regex LoneCr = new(@"\r(?!\n)");

    /// A password's value goes, always (Alberto, 29/11/2026): every exception for how passwords
    /// are handled ("Hash de senha: bcrypt") let one through. Line by line: the first ":" or "="
    /// after the word, whatever the label before it ("Senha do Wi-Fi do escritório:"), and the
    /// value up to the end of the sentence, quotes and lists and all ("Senhas: abc, def"). A line
    /// that ends at the colon, or has only formatting after it ("**Senha:**", "==Senha:==",
    /// "Senha: ⬇️", "password: |"), has its value below it. A line with no colon after the word has
    /// none after a later one either. An old Mac line end ("\r") counts as one.
    ///
    /// Spec 021: a verb where the colon would be ("A senha é abc"), the full-width colon of Chinese
    /// and Japanese ("密码：abc"), a password column or a password cell in a table, and the value
    /// of an XML element go too. Each line is built once, so a line with thousands of labels costs
    /// one pass, not one per label.
    static string Passwords(string text)
    {
        text = XmlValue.Replace(text, m => m.Groups["open"].Value + Removed + m.Groups["close"].Value);
        var lines = LoneCr.Replace(text, "\n").Split('\n');
        int tableEnd = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > tableEnd && TableRow.IsMatch(lines[i])) tableEnd = Table(lines, i);
            var line = lines[i];
            var built = new StringBuilder();
            int from = 0, cursor = 0, below = i, sepAt = -1;
            bool colons = true;
            while (from < line.Length && PasswordWord.Match(line, from) is { Success: true } m)
            {
                int after = m.Index + m.Length, v;
                // The first separator after the word is the first one after an earlier word too,
                // while it lies ahead: found once for all the words before it.
                if (colons && sepAt < after) { sepAt = Separator(line, after); colons = sepAt >= 0; }
                int sep = colons ? sepAt : -1;
                var verb = Verb.Match(line, after);
                if (!verb.Success) verb = Particle.Match(line, after);
                if (verb.Success && (sep < 0 || verb.Index + verb.Length <= sep))
                {
                    // Nothing after the verb on the line ("A senha é⏎abc"): the value is below, as after a colon.
                    v = verb.Index + verb.Length;
                    if (!HasValue(line, v)) { below = Below(lines, i); break; }
                }
                else if (sep >= 0)
                {
                    if (!HasValue(line, sep + 1)) { below = Below(lines, i); break; }
                    v = sep + 1;
                }
                else { from = after; continue; }
                while (v < line.Length && (line[v] is '*' or '_' or '=' or ':' or '：' || line[v] != '\r' && char.IsWhiteSpace(line[v]))) v++;
                int end = v + ValueEnd(line, v);
                built.Append(line, cursor, v - cursor).Append(Removed);
                cursor = from = Math.Max(end, v);
            }
            if (cursor > 0) lines[i] = built.Append(line, cursor, line.Length - cursor).ToString();
            i = Math.Max(i, below);
        }
        return string.Join('\n', lines);
    }

    // A letter or digit from `at` on, formatting tags ("</mark>") aside: a value on the same line.
    // Stops at the first one, so a line of many labels isn't read again for each.
    static bool HasValue(string line, int at)
    {
        for (int i = at; i < line.Length; i++)
        {
            if (line[i] == '<' && TagAt.Match(line, i) is { Success: true } t) { i += t.Length - 1; continue; }
            if (char.IsLetterOrDigit(line[i])) return true;
        }
        return false;
    }

    // The first ":" or "=" from `start` (full width too: "：", "＝"); the "://" of a link isn't one.
    static int Separator(string line, int start)
    {
        for (int i = start; i < line.Length; i++)
            if (line[i] is '=' or '：' or '＝' || line[i] == ':' && !line.AsSpan(i + 1).StartsWith("//")) return i;
        return -1;
    }

    // Spec 021: a table from its first row at `at`. Under a header with a password column
    // ("| Serviço | Senha |"), that column's cells; in any row, the cells right of a password cell
    // ("| Senha | abc |"). Returns the table's last line.
    static int Table(string[] lines, int at)
    {
        var secret = new HashSet<int>();
        int k = at;
        if (at + 1 < lines.Length && TableRule.IsMatch(lines[at + 1]) && lines[at + 1].Contains('|'))
        {
            Cells(lines[at], (c, cell) => { if (PasswordWord.IsMatch(cell)) secret.Add(c); return false; });
            k = at + 2;
        }
        for (; k < lines.Length && TableRow.IsMatch(lines[k]); k++)
        {
            int key = -1;
            lines[k] = Cells(lines[k], (c, cell) =>
            {
                if (secret.Contains(c) || key >= 0) return true;
                if (PasswordWord.IsMatch(cell)) key = c;
                return false;
            });
        }
        return k - 1;
    }

    // The row with the cells `clear` says yes to (by column, left to right) as "[removido]".
    static string Cells(string line, Func<int, string, bool> clear)
    {
        var cr = Cr(line);
        var body = line[..^cr.Length];
        int start = body.IndexOf('|');
        var parts = body[start..].Split('|');
        for (int c = 1; c < parts.Length - 1; c++)
            if (clear(c - 1, parts[c]) && parts[c].Trim().Length > 0) parts[c] = " " + Removed + " ";
        return body[..start] + string.Join('|', parts) + cr;
    }

    // Where the value starting at `v` ends: at the end of the sentence (". ", a final "." or the end
    // of the line), with a quoted part taken whole ("\"a. b\"").
    static int ValueEnd(string line, int v)
    {
        int i = v;
        while (i < line.Length && line[i] != '\r')
        {
            char c = line[i];
            if (c is '"' or '\'' or '`' && line.IndexOf(c, i + 1) is var close && close > i) { i = close + 1; continue; }
            if (c == '.' && (i + 1 == line.Length || char.IsWhiteSpace(line[i + 1])) || c == '。') break;
            i++;
        }
        while (i > v && line[i - 1] is ' ' or '\t') i--;
        return i - v;
    }

    // The value under a label, after up to 2 blank lines or a rule: a code block whole, the list
    // under it, or the next line with what goes with it. Labels right under it ("Senhas:⏎Gmail:⏎
    // abc⏎GitHub:⏎def") pass the value down, each of them. A heading ("# Login", not
    // "#Inova2024") isn't a value. Returns the last line it took.
    static int Below(string[] lines, int at)
    {
        bool labels = false;
        while (true)
        {
            int j = Next(lines, at);
            if (j >= lines.Length || Filler.IsMatch(lines[j]) || HeadingLine.IsMatch(lines[j])) return at;
            if (FenceLine.IsMatch(lines[j]))
            {
                int k = j + 1;
                for (; k < lines.Length && !FenceLine.IsMatch(lines[k]); k++) Clear(lines, k);
                return Math.Min(k, lines.Length - 1);
            }
            bool item = ListItem.IsMatch(lines[j]);
            if (!item && EndsAtColon(lines[j])) { at = j; labels = true; continue; }
            int last = item ? List(lines, at, j) : Lines(lines, at, j), n = Next(lines, last);
            if (!labels || n >= lines.Length || ListItem.IsMatch(lines[n]) || !EndsAtColon(lines[n])) return last;
            at = n;
        }
    }

    static int Next(string[] lines, int at)
    {
        int j = at + 1;
        while (j < lines.Length && j <= at + 2 && Filler.IsMatch(lines[j])) j++;
        return j;
    }

    static bool EndsAtColon(string line) => line.TrimEnd().TrimEnd('*', '_', '=', '`') is var t && (t.EndsWith(':') || t.EndsWith('：'));

    // "Gmail: abc", "user=abc", "邮箱：abc".
    static readonly Regex Account = new(@"^[^:=：＝]{1,40}(?:[=：＝]|:(?!//))[ \t]*\S");

    // The line at `j` and the lines indented under it ("password: |⏎  abc⏎  def"), or, when it
    // names an account ("Senhas:⏎Gmail: abc"), the account lines right after it ("GitHub: def").
    static int Lines(string[] lines, int at, int j)
    {
        int depth = Depth(lines[j]), last = j;
        bool deeper = depth > Depth(lines[at]), accounts = Account.IsMatch(lines[j]);
        Clear(lines, j);
        for (int k = j + 1; k < lines.Length && !Blank.IsMatch(lines[k]) && (deeper ? Depth(lines[k]) >= depth : accounts && Account.IsMatch(lines[k])); k++)
        {
            Clear(lines, k);
            last = k;
        }
        return last;
    }

    // The list from `j` under the label at `at`, its blank lines and continuations too ("- Gmail⏎
    // abc"): the whole list, or under a list item the items deeper than it, or all of its level
    // when the first one is at it ("- Senhas:⏎- Gmail: abc⏎- GitHub: def").
    static int List(string[] lines, int at, int j)
    {
        int label = ListItem.IsMatch(lines[at]) ? Depth(lines[at]) : -1, first = Depth(lines[j]);
        int min = label < 0 ? 0 : first > label ? label + 1 : first, last = j, item = j;
        for (int k = j; k < lines.Length; k++)
        {
            var m = ListItem.Match(lines[k]);
            if (m.Success && Depth(lines[k]) >= min) { lines[k] = m.Value + Removed + Cr(lines[k]); item = k; }
            else if (!m.Success && !Blank.IsMatch(lines[k]) && Depth(lines[k]) > Depth(lines[item])) Clear(lines, k);
            else if (Blank.IsMatch(lines[k]) && k + 1 < lines.Length && ListItem.IsMatch(lines[k + 1]) && Depth(lines[k + 1]) >= min) continue;
            else break;
            last = k;
        }
        return last;
    }

    static void Clear(string[] lines, int k) => lines[k] = lines[k][..Depth(lines[k])] + Removed + Cr(lines[k]);

    // Spaces, tabs and the ">" of a callout.
    static int Depth(string line)
    {
        int i = 0;
        while (i < line.Length && line[i] is ' ' or '\t' or '>') i++;
        return i;
    }

    static string Cr(string line) => line.EndsWith('\r') ? "\r" : "";

    // MARK: Search

    static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        // Portuguese, folded
        "a", "o", "e", "as", "os", "de", "da", "do", "das", "dos", "em", "no", "na", "nos", "nas", "um", "uma", "uns", "umas",
        "para", "pra", "por", "com", "sem", "que", "se", "como", "mais", "mas", "ou", "ao", "aos", "foi", "ser", "ter", "tem",
        "seu", "sua", "seus", "suas", "meu", "minha", "voce", "voces", "eu", "ele", "ela", "isso", "esse", "essa", "este", "esta",
        "qual", "quais", "quando", "onde", "porque", "sobre", "ja", "nao", "sim", "muito", "ate", "tambem", "entre", "fale", "conte",
        // English
        "the", "an", "and", "or", "of", "to", "in", "on", "for", "with", "without", "what", "how", "why", "when", "where", "which",
        "who", "is", "are", "was", "were", "do", "does", "did", "can", "could", "would", "will", "have", "has", "had", "you", "your",
        "me", "my", "we", "our", "they", "their", "this", "that", "these", "those", "about", "tell", "describe", "explain", "give",
        "some", "any", "it", "its", "be", "been", "from", "at", "by", "as", "so", "if", "not", "us", "please",
        // Spanish
        "el", "la", "los", "las", "una", "y", "del", "en", "con", "por", "como", "cual", "cuando", "donde", "tu", "su", "sus", "mi",
        "es", "fue", "tiene", "tienes", "usted", "te", "lo", "le", "cuentame", "hablame",
        // Words every interview question has, which say nothing about which note it is about.
        "projeto", "project", "experiencia", "experience", "trabalho", "trabalhou", "trabalhar", "work", "worked", "working",
        "usou", "usar", "uso", "use", "used", "using", "built", "build", "construiu", "construir", "fez", "fazer", "feito",
        "done", "make", "made", "proyecto", "experiencia", "trabajo", "trabajaste", "usaste",
    };

    /// What a question names and what the notes say instead: "database" is "Supabase", "Postgres",
    /// "RLS" in them. Each word of the question adds its tools at half weight.
    static readonly Dictionary<string, string[]> Topics = Expand(new()
    {
        ["database db banco sql dados"] = "supabase postgres postgresql sql migração rls schema tabela índice query",
        ["automation automação automatizar workflow automatización"] = "n8n workflow webhook cron robô fila evolution whatsapp",
        ["frontend front interface ui ux tela"] = "react next.js tailwind shadcn componente tela",
        ["backend back api servidor server"] = "api node hono fastapi rota endpoint supabase",
        ["mobile aplicativo android ios"] = "expo react native eas android ios",
        ["ai ia inteligência intelligence llm gpt"] = "openai gpt llm claude agente prompt",
        ["test teste testing qa"] = "vitest playwright tdd teste e2e",
        ["deploy infra infraestrutura cloud devops"] = "railway vercel docker github actions ci deploy",
        ["payment pagamento pago"] = "stripe mercado pago pix asaas pagamento",
        ["security segurança lgpd privacy privacidade seguridad"] = "rls lgpd auth segurança criptografia",
        ["integration integração integración"] = "api webhook soc clickup piperun integração",
        ["desktop windows"] = "c# .net wpf desktop",
    });

    static Dictionary<string, string[]> Expand(Dictionary<string, string> raw)
    {
        var topics = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (keys, tools) in raw)
        {
            var with = Words(tools).Distinct().ToArray();
            foreach (var k in Words(keys)) topics[k] = [.. topics.GetValueOrDefault(k, []).Concat(with).Distinct()];
        }
        return topics;
    }

    /// The question's words, weight 1, and the tools its topics name, weight 0.5.
    static Dictionary<string, double> Terms(string question)
    {
        var terms = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var w in Words(question)) terms[w] = 1;
        foreach (var w in terms.Keys.ToList())
            foreach (var t in Topics.GetValueOrDefault(w, []))
                if (!terms.ContainsKey(t)) terms[t] = 0.5;
        return terms;
    }

    /// Lowercase words without accents; "C#" and ".NET" kept as words, plurals cut.
    public static List<string> Words(string text)
    {
        var t = text.ToLowerInvariant().Replace("c#", " csharp ").Replace("f#", " fsharp ").Replace(".net", " dotnet ");
        var folded = new StringBuilder(t.Length);
        foreach (var ch in t.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) folded.Append(ch);
        var words = new List<string>();
        foreach (var w in Regex.Split(folded.ToString(), "[^a-z0-9]+"))
        {
            if (w.Length < 2 || Stop.Contains(w)) continue;
            var s = Stem(w);
            if (!Stop.Contains(s)) words.Add(s);
        }
        return words;
    }

    /// The singular, roughly, in Portuguese and English: "automações" and "automação" are one word.
    static string Stem(string w)
    {
        if (w.Length <= 3) return w;
        if (w.EndsWith("oes") || w.EndsWith("aes")) return w[..^3] + "ao";
        if (w.EndsWith("ais")) return w[..^3] + "al";
        if (w.EndsWith("eis")) return w[..^3] + "el";
        if (w.EndsWith("ns")) return w[..^2] + "m";
        if (w.EndsWith("ies")) return w[..^3] + "y";
        if (w.EndsWith("ss") || w.EndsWith("us")) return w;
        return w.EndsWith('s') ? w[..^1] : w;
    }

    sealed class Index
    {
        public readonly List<VaultPiece> Pieces;
        public readonly int Notes;
        readonly List<Dictionary<string, int>> counts = [];
        readonly List<int> lengths = [];
        readonly Dictionary<string, int> docs = [];
        readonly double average;

        public Index(List<VaultPiece> pieces, int notes)
        {
            Pieces = pieces; Notes = notes;
            foreach (var p in pieces)
            {
                // The note's name and the heading count twice: they say what the piece is about.
                var title = Words(p.Note.Replace('-', ' ') + " " + p.Heading);
                var words = title.Concat(title).Concat(Words(p.Text)).ToList();
                var c = new Dictionary<string, int>();
                foreach (var w in words) c[w] = c.GetValueOrDefault(w) + 1;
                counts.Add(c); lengths.Add(words.Count);
                foreach (var w in c.Keys) docs[w] = docs.GetValueOrDefault(w) + 1;
            }
            average = lengths.Count == 0 ? 1 : Math.Max(1, lengths.Average());
        }

        /// The best pieces (BM25), those at least a third as good as the best, at most PerNote
        /// of one note, within Budget.
        public List<VaultPiece> Find(string question)
        {
            var terms = Terms(question);
            if (terms.Count == 0 || Pieces.Count == 0) return [];
            const double k1 = 1.2, b = 0.75;
            var n = Pieces.Count;
            var scored = new List<(int i, double score)>();
            for (int i = 0; i < n; i++)
            {
                double score = 0;
                foreach (var (t, weight) in terms)
                {
                    if (!counts[i].TryGetValue(t, out var tf)) continue;
                    var df = docs[t];
                    var idf = Math.Log(1 + (n - df + 0.5) / (df + 0.5));
                    score += weight * idf * tf * (k1 + 1) / (tf + k1 * (1 - b + b * lengths[i] / average));
                }
                if (score > 0) scored.Add((i, score));
            }
            if (scored.Count == 0) return [];
            scored.Sort((x, y) => y.score.CompareTo(x.score));
            var floor = scored[0].score / 3;
            var picked = new List<VaultPiece>();
            var perNote = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var used = 0;
            foreach (var (i, score) in scored)
            {
                if (score < floor || picked.Count == MaxPieces) break;
                var p = Pieces[i];
                var size = p.Text.Length + p.Note.Length + p.Heading.Length + 8;
                if (used + size > Budget || perNote.GetValueOrDefault(p.Note) == PerNote) continue;
                picked.Add(p); used += size;
                perNote[p.Note] = perNote.GetValueOrDefault(p.Note) + 1;
            }
            return picked;
        }
    }
}
