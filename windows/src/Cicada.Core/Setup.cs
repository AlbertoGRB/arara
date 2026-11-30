namespace Cicada;

/// What a launch of the release exe should do. The downloaded installer is Cicada.exe under another name:
/// a copy that isn't the installed one installs itself into the user's folder (no admin), so
/// autostart, the Start menu and updates always point at one place.
public static class SetupPlan
{
    public enum Step
    {
        /// This is the installed copy (or a dev build): start as usual.
        Run,
        /// Nothing installed: ask, then copy in.
        Install,
        /// An older version is installed: offer to replace it.
        Upgrade,
        /// The same or a newer version is installed: open that one instead (never downgrade).
        Open,
    }

    public static Step Decide(bool dev, string running, string installed, string? installedVersion, string version)
    {
        if (dev || Same(running, installed)) return Step.Run;
        if (installedVersion is null) return Step.Install;
        return IsNewer(version, installedVersion) ? Step.Upgrade : Step.Open;
    }

    /// Dotted numeric versions: "2.10.0" is newer than "2.9.1".
    public static bool IsNewer(string a, string b)
    {
        var x = a.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        var y = b.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            int l = i < x.Length ? x[i] : 0, r = i < y.Length ? y[i] : 0;
            if (l != r) return l > r;
        }
        return false;
    }

    /// Windows paths: case-insensitive, `..` and `/` resolved.
    public static bool Same(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    /// The fork's name in every language (spec 001); the files and paths stay "Cicada".
    public static string ShortcutName(string language) => "Copiloto de Conversa";
    /// Every name a shortcut may have had, so a reinstall in another language leaves only one.
    public static readonly string[] ShortcutNames = ["Copiloto de Conversa", "知了", "Cicada"];
    /// Settings › Apps sorts and searches by name.
    public const string DisplayName = "Copiloto de Conversa";
}
