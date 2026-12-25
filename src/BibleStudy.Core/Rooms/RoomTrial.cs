namespace BibleStudy.Core.Rooms;

/// <summary>
/// Notes on the disk which place is just being drawn by the graphics card for the first moments. If the app ends in the middle of it (a crash there
/// leaves no error behind), the note stays, and from then on this version of the app draws that place without the graphics card: coarser, but it opens.
/// </summary>
public sealed class RoomTrial(string file, string version)
{
    string Line(string place) => $"{version} {place}";

    HashSet<string> Read()
    {
        // what an older version noted no longer counts: the new one may do better
        try { return File.Exists(file) ? [.. File.ReadAllLines(file).Where(l => l.StartsWith(version + " ", StringComparison.Ordinal))] : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    void Write(HashSet<string> lines)
    {
        try { if (lines.Count > 0) File.WriteAllLines(file, lines); else File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // then the place is simply tried again
    }

    /// <summary>Before a place is drawn: false when the app ended the last time it was tried.</summary>
    public bool Begin(string place)
    {
        var lines = Read(); if (!lines.Add(Line(place))) return false;
        Write(lines); return true;
    }

    /// <summary>The place has been drawn for a while: all is well.</summary>
    public void Passed(string place) { var lines = Read(); if (lines.Remove(Line(place))) Write(lines); }
}
