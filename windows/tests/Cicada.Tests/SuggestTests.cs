// Tests for the fork's suggestions (specs/002). Helpers here are the fork's own.
using System.Text.RegularExpressions;
using Cicada;

static partial class Tests
{
    // MARK: 002 · perfil

    public static void ProfileIsNeverVersioned()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Path.Exists(Path.Combine(dir.FullName, ".git"))) dir = dir.Parent;
        Check(dir is not null, "inside the repository");
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var found = Directory.EnumerateFiles(dir!.FullName, "profile.md", options).ToList();
        Equal(0, found.Count, $"no profile.md in the repository ({string.Join(", ", found)})");
        var ignore = File.ReadAllLines(Path.Combine(dir.FullName, ".gitignore")).Select(l => l.Trim());
        Check(ignore.Contains("profile.md"), ".gitignore blocks profile.md");
        Check(File.Exists(Path.Combine(dir.FullName, "windows", "profile.example.md")), "the template is versioned");
    }
}
