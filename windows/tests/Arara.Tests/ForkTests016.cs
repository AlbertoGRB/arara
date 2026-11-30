// Tests for the name (016): the app's files are under Arara, and the old name is gone.
using Arara;

static partial class Tests
{
    // MARK: 016 · Arara

    public static void TheAppKeepsItsFilesUnderArara()
    {
        var home = Environment.GetEnvironmentVariable("ARARA_HOME");
        var dev = Paths.Dev;
        try
        {
            Environment.SetEnvironmentVariable("ARARA_HOME", null);
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            Paths.Dev = false;
            Equal(Path.Combine(appData, "Arara"), Paths.Root, "release data");
            Paths.Dev = true;
            Equal(Path.Combine(appData, "Arara Dev"), Paths.Root, "dev data");
        }
        finally
        {
            Environment.SetEnvironmentVariable("ARARA_HOME", home);
            Paths.Dev = dev;
        }
        Equal("Arara", Path.GetFileName(FolderExportFormat.DocumentsFolder), "meetings in Documents");
        Equal("Arara", SetupPlan.DisplayName, "Settings › Apps");
    }

    /// The old name is gone from what goes public: code, project files, translations, scripts.
    /// Built from pieces, so this file doesn't trip itself. The fork's first name counts only with a
    /// capital C, as a name on screen: the lowercase one is the mutex's id and stays.
    public static void NoOldNameIsLeft()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !(File.Exists(Path.Combine(dir.FullName, ".gitignore")) && Directory.Exists(Path.Combine(dir.FullName, "windows")))) dir = dir.Parent;
        Check(dir is not null, "inside the repository");
        string[] old = ["ci" + "cada", new string([(char)0x77E5, (char)0x4E86]), "wqu" + "guru"];
        var sep = Path.DirectorySeparatorChar;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var files = new[] { Path.Combine(dir!.FullName, "windows"), Path.Combine(dir.FullName, "Resources") }
            .SelectMany(root => Directory.EnumerateFiles(root, "*", options))
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}build{sep}"))
            .Where(f => f.Contains($"{sep}windows{sep}") || f.Contains($".lproj{sep}Localizable.strings"))
            .Where(f => Path.GetExtension(f) is ".cs" or ".csproj" or ".props" or ".manifest" or ".strings" or ".stringsdict" or ".ps1" or ".py" or ".md" or ".tsv" or ".json");
        var found = files.Where(f => File.ReadAllText(f) is var t && (old.Any(o => t.Contains(o, StringComparison.OrdinalIgnoreCase)) || t.Contains("Copi" + "loto", StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(dir.FullName, f)).ToList();
        Check(found.Count == 0, "the old name in: " + string.Join(", ", found));
    }
}
