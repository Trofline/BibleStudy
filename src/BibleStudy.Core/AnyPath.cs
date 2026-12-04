namespace BibleStudy.Core;

/// <summary>Paths that travel between devices: a path written on Windows ("C:\Kreis\Römer 8.pdf") is read on a phone, a Mac or Linux too.</summary>
public static class AnyPath
{
    /// <summary>
    /// The file name of a path from any device. Path.GetFileName splits only at the separators of the device it runs on, so on a phone, a Mac or
    /// Linux it gives the whole Windows path back.
    /// </summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
}
