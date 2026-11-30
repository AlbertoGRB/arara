using System.Text;

namespace Arara;

/// The repository's LICENSE, NOTICE and LICENSE-APACHE, inside the app so Configurações › Sobre
/// says who made the Arara, under which license and what it is built on, without internet. The
/// thanks are read from the NOTICE, so they live in one place.
public static class Legal
{
    public const string License = "LICENSE", Notice = "NOTICE", Apache = "LICENSE-APACHE";
    public const string LicenseFile = "Licença do Arara.txt", CreditsFile = "Créditos do Arara.txt";

    /// One of the three files, or null in a build made without it.
    public static string? Read(string name)
    {
        using var s = typeof(Legal).Assembly.GetManifestResourceStream(name);
        if (s is null) return null;
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    /// The paragraph under the "Agradecimentos" line of a NOTICE, on one line; null without one.
    public static string? Thanks(string? notice)
    {
        if (notice is null) return null;
        var lines = notice.Replace("\r", "").Split('\n');
        int at = Array.FindIndex(lines, l => l.Trim() == "Agradecimentos");
        if (at < 0) return null;
        var text = string.Join(" ", lines.Skip(at + 1).TakeWhile(l => l.Trim().Length > 0).Select(l => l.Trim()));
        return text.Length > 0 ? text : null;
    }

    /// Writes the files, one after the other, as `fileName` in `folder` (over an older one), for
    /// Notepad to open; its path, or null when one is missing or it can't be written.
    public static string? Save(string folder, string fileName, params string[] names)
    {
        var parts = names.Select(Read).ToArray();
        if (parts.Length == 0 || parts.Any(p => p is null)) return null;
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, fileName);
            var text = string.Join("\n\n" + new string('-', 76) + "\n\n", parts.Select(p => p!.TrimEnd()));
            File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n", new UTF8Encoding(true));
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"legal: not written ({e.GetType().Name})");
            return null;
        }
    }
}
