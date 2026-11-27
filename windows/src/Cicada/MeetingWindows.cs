using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace Cicada;

/// Fork (spec 013): reads the meeting app's window (Meet in a browser, Teams, Zoom) through Windows
/// UI Automation, as a screen reader does: the text of its captions and its list of participants.
/// Nothing there is clicked or changed. What it reads is the meeting's content: never logged.
static class MeetingWindows
{
    public sealed record Reading(string? App, IReadOnlyList<string> People, IReadOnlyList<string> Captions);
    public static readonly Reading Nothing = new(null, [], []);

    static readonly string[] Browsers = ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi"];
    // What the captions' panel and the participants' list are called, in the apps' languages.
    static readonly string[] CaptionWords = ["legenda", "caption", "subtítulo", "subtitulo", "subtitle", "transcri"];
    static readonly string[] PeopleWords = ["participante", "participant", "pessoas", "people", "in this call", "nesta chamada", "in the meeting", "na reunião"];
    // Containers only: "Ativar legendas" is a button, not the captions.
    static readonly ControlType[] Containers = [ControlType.Group, ControlType.Pane, ControlType.Custom, ControlType.List, ControlType.Tree, ControlType.Document, ControlType.Window, ControlType.DataGrid, ControlType.Table];
    const int Most = 6000, LastCaptions = 40;

    /// The meeting windows open now, by app.
    public static List<(string App, IntPtr Window)> Find()
    {
        var found = new List<(string, IntPtr)>();
        foreach (var (h, process, title) in TopWindows())
        {
            var p = process.ToLowerInvariant();
            string? app = p switch
            {
                "zoom" => "Zoom",
                "ms-teams" or "teams" => "Teams",
                _ when Browsers.Contains(p) && (title.StartsWith("Meet ", StringComparison.Ordinal) || title.Contains("Google Meet") || title.Contains("meet.google.com")) => "Meet",
                _ when Browsers.Contains(p) && title.Contains("Microsoft Teams") => "Teams",
                _ when Browsers.Contains(p) && title.Contains("Zoom") => "Zoom",
                _ => null,
            };
            if (app is not null) found.Add((app, h));
        }
        return found;
    }

    /// The captions and the participants of every meeting window, read in one go each.
    public static Reading Read()
    {
        string? app = null;
        var people = new List<string>();
        var captions = new List<string>();
        foreach (var (name, window) in Find())
        {
            if (Tree(window) is not { } root) continue;
            app ??= name;
            var nodes = Flatten(root);
            foreach (var box in nodes.Where(n => Container(n) && Has(n.Name, PeopleWords)))
                people.AddRange(Descendants(box).Where(d => d.Type == ControlType.ListItem || d.Type == ControlType.TreeItem || d.Type == ControlType.DataItem).Select(d => d.Name));
            if (captions.Count == 0 && nodes.FirstOrDefault(n => Container(n) && Has(n.Name, CaptionWords) && Descendants(n).Count(d => d.Name.Length > 0) >= 2) is { } panel)
                captions.AddRange(Descendants(panel).Where(d => d.Type != ControlType.Button && d.Name.Length > 0 && d.Name != panel.Name && d.Children.Count == 0).Select(d => d.Name).TakeLast(LastCaptions));
        }
        return app is null ? Nothing : new Reading(app, people, captions);
    }

    /// The windows' shape for calibrating the reader (dev): types, classes and ids, each name as
    /// how many words it has, except the apps' own words for captions and participants.
    public static string Shape()
    {
        var b = new StringBuilder();
        foreach (var (app, window) in Find())
        {
            b.AppendLine($"# {app}");
            if (Tree(window) is { } root) Write(b, root, 0);
        }
        return b.Length == 0 ? "nenhuma janela de reunião aberta\n" : b.ToString();

        static void Write(StringBuilder b, Node n, int depth)
        {
            var label = n.Name.Length == 0 ? "" : Has(n.Name, CaptionWords) || Has(n.Name, PeopleWords) ? $" \"{n.Name}\"" : $" «{n.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length} palavras»";
            b.Append(' ', depth * 2).Append(n.Type.ProgrammaticName.Replace("ControlType.", "")).Append(n.Class.Length > 0 ? $" .{n.Class}" : "").Append(n.Id.Length > 0 ? $" #{n.Id}" : "").AppendLine(label);
            foreach (var c in n.Children) Write(b, c, depth + 1);
        }
    }

    sealed record Node(string Name, ControlType Type, string Class, string Id, List<Node> Children);

    /// The window's whole tree in one call (a cached subtree), so reading it is quick.
    static Node? Tree(IntPtr window)
    {
        try
        {
            var cache = new CacheRequest { TreeScope = TreeScope.Element | TreeScope.Descendants, TreeFilter = Automation.RawViewCondition, AutomationElementMode = AutomationElementMode.None };
            cache.Add(AutomationElement.NameProperty);
            cache.Add(AutomationElement.ControlTypeProperty);
            cache.Add(AutomationElement.ClassNameProperty);
            cache.Add(AutomationElement.AutomationIdProperty);
            AutomationElement root;
            using (cache.Activate()) root = AutomationElement.FromHandle(window);
            var count = 0;
            return Copy(root, ref count);
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException) { return null; }
    }

    static Node Copy(AutomationElement e, ref int count)
    {
        var c = e.Cached;
        var node = new Node(c.Name ?? "", c.ControlType ?? ControlType.Custom, c.ClassName ?? "", c.AutomationId ?? "", []);
        if (++count > Most) return node;
        foreach (AutomationElement child in e.CachedChildren)
        {
            node.Children.Add(Copy(child, ref count));
            if (count > Most) break;
        }
        return node;
    }

    static List<Node> Flatten(Node root)
    {
        var all = new List<Node>();
        void Walk(Node n) { all.Add(n); foreach (var c in n.Children) Walk(c); }
        Walk(root);
        return all;
    }

    static List<Node> Descendants(Node n) => Flatten(n).Skip(1).ToList();
    static bool Container(Node n) => Containers.Contains(n.Type);
    static bool Has(string name, string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));

    // MARK: Windows

    delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

    static List<(IntPtr Window, string Process, string Title)> TopWindows()
    {
        var windows = new List<(IntPtr, uint, string)>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            var s = new StringBuilder(512);
            if (GetWindowText(h, s, s.Capacity) == 0) return true;
            GetWindowThreadProcessId(h, out var pid);
            windows.Add((h, pid, s.ToString()));
            return true;
        }, IntPtr.Zero);
        var names = new Dictionary<uint, string>();
        var outp = new List<(IntPtr, string, string)>();
        foreach (var (h, pid, title) in windows)
        {
            if (!names.TryGetValue(pid, out var name))
            {
                try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch (ArgumentException) { name = ""; }
                names[pid] = name;
            }
            outp.Add((h, name, title));
        }
        return outp;
    }
}
