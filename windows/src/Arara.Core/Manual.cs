namespace Arara;

/// Fork (spec 018): the user manual (docs/manual), inside the app so "Abrir o manual" works
/// without internet. scripts/manual-pdf.ps1 makes the PDF from the Markdown.
public static class Manual
{
    public const string FileName = "Manual do Arara.pdf";

    /// The PDF, or null in a build made before it existed.
    public static byte[]? Bytes()
    {
        using var s = typeof(Manual).Assembly.GetManifestResourceStream("manual.pdf");
        if (s is null) return null;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    /// Writes the PDF into `folder`, over an older one; its path, or null when there is none or it
    /// can't be written.
    public static string? Save(string folder)
    {
        if (Bytes() is not { } pdf) return null;
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, FileName);
            File.WriteAllBytes(path, pdf);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"manual: not written ({e.GetType().Name})");
            return null;
        }
    }
}
