// Tests for spec 018 of the Arara fork: the install folder and the user manual.
using System.Text.RegularExpressions;
using Arara;

static partial class Tests
{
    static DirectoryInfo Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !(File.Exists(Path.Combine(dir.FullName, ".gitignore")) && Directory.Exists(Path.Combine(dir.FullName, "windows")))) dir = dir.Parent;
        return dir ?? throw new InvalidOperationException("not inside the repository");
    }

    public static void TheFoldersCableInstallerPinsTheAppsPackage()
    {
        var script = Path.Combine(Repo().FullName, "windows", "pacote", "instalar-vb-cable.ps1");
        Check(File.Exists(script), "the folder's VB-Cable installer is versioned");
        var text = File.ReadAllText(script);
        Check(text.Contains(VirtualCable.PackageUrl), "it downloads the VB-Audio package the app downloads");
        Check(text.Contains(VirtualCable.PackageSha256, StringComparison.OrdinalIgnoreCase), "and checks the same SHA-256 before running anything");
        Check(File.Exists(Path.Combine(Repo().FullName, "windows", "pacote", "Instalar VB-Cable.cmd")), "with a file to double-click");
    }

    public static void TheManualUsesEveryPictureAndOnlyThoseThatExist()
    {
        var manual = Path.Combine(Repo().FullName, "docs", "manual");
        var text = File.ReadAllText(Path.Combine(manual, "manual.md"));
        var cited = Regex.Matches(text, @"\]\((img/[^)\s]+)\)").Select(m => m.Groups[1].Value).ToHashSet();
        var files = Directory.EnumerateFiles(Path.Combine(manual, "img")).Select(f => "img/" + Path.GetFileName(f)).ToHashSet();
        Check(cited.Count > 0, "the manual is illustrated");
        Equal("", string.Join(", ", cited.Except(files).Order()), "every picture it cites exists");
        Equal("", string.Join(", ", files.Except(cited).Order()), "every picture in the folder is used");
    }

    public static void TheManualGoesInsideTheApp()
    {
        var pdf = Manual.Bytes();
        Check(pdf is { Length: > 1000 } && pdf[0] == '%' && pdf[1] == 'P' && pdf[2] == 'D' && pdf[3] == 'F', "the PDF is inside the app");
        var folder = Path.Combine(Paths.Root, "manual-018-test");
        try
        {
            var saved = Manual.Save(folder);
            Equal(Path.Combine(folder, Manual.FileName), saved, "written where the app opens it from");
            Equal(pdf!.Length, (int)new FileInfo(saved!).Length, "whole");
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    public static void TheLicenseAndCreditsGoInsideTheApp()
    {
        Check(Legal.Read(Legal.License) is { } license && license.Contains("Alberto Gabriel") && license.Contains("LICENSE-APACHE"), "the Arara's license, pointing at the Apache text");
        Check(Legal.Read(Legal.Apache)?.Contains("Apache License") == true, "the Apache text the base project's code keeps");
        Check(Legal.Thanks(Legal.Read(Legal.Notice))?.StartsWith("Agradeço") == true, "the thanks come from the NOTICE");
        Equal("Linha um e linha dois.", Legal.Thanks("Arara\r\n\r\nAgradecimentos\r\nLinha um\r\n  e linha dois.\r\n\r\nOutro parágrafo."), "only its paragraph, on one line");
        Equal(null, Legal.Thanks("Arara\nsem a seção"), "none without the heading");
        var folder = Path.Combine(Paths.Root, "legal-test");
        try
        {
            var saved = Legal.Save(folder, Legal.CreditsFile, Legal.Notice, Legal.Apache);
            Equal(Path.Combine(folder, Legal.CreditsFile), saved, "written where the app opens it from");
            var text = File.ReadAllText(saved!);
            Check(text.Contains("Agradecimentos") && text.Contains("Apache License"), "the credits, then the Apache text");
            Equal(null, Legal.Save(folder, "x.txt", "NO-SUCH-FILE"), "nothing for a file the build lacks");
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }
}
