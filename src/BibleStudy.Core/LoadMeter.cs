using System.Text.RegularExpressions;

namespace BibleStudy.Core;

/// <summary>
/// How far a row of downloads is. The parts are weighed by their size, so 400 MB count for more than 3 MB; what is done of the running part is
/// read from its own message ("12/66", "43 %"). Also says about how long the rest takes, from the speed so far.
/// </summary>
public sealed partial class LoadMeter(double totalMb, DateTime start)
{
    double _done, _size, _part;

    public double TotalMb { get; } = Math.Max(1, totalMb);
    public double DoneMb => Math.Min(TotalMb, _done + _size * _part);
    /// <summary>0 to 1.</summary>
    public double Share => DoneMb / TotalMb;

    public void Begin(double sizeMb) { _size = Math.Max(0, sizeMb); _part = 0; }

    /// <summary>A message of the running part. The bar never goes back (a part in two steps starts to count again).</summary>
    public void Report(string message) { if (PartOf(message) is { } p && p > _part) _part = p; }

    /// <summary>The running part is loaded.</summary>
    public void End() { _done += _size; Skip(); }

    /// <summary>The running part did not come: it does not count as loaded.</summary>
    public void Skip() { _size = 0; _part = 0; }

    /// <summary>About how long the rest takes; null as long as there is too little to judge by.</summary>
    public TimeSpan? Left(DateTime now)
    {
        var seconds = (now - start).TotalSeconds;
        return seconds < 4 || DoneMb < 5 ? null : TimeSpan.FromSeconds((TotalMb - DoneMb) * seconds / DoneMb);
    }

    /// <summary>"12/66 Kapitel" is 0.18, "FFmpeg 43 %" is 0.43; null when the message holds neither.</summary>
    public static double? PartOf(string message)
    {
        if (Count().Match(message) is { Success: true } c && double.Parse(c.Groups[2].Value) is > 0 and var total) return Math.Clamp(double.Parse(c.Groups[1].Value) / total, 0, 1);
        if (Percent().Match(message) is { Success: true } p) return Math.Clamp(double.Parse(p.Groups[1].Value) / 100, 0, 1);
        return null;
    }

    [GeneratedRegex(@"([0-9]{1,7})\s*/\s*([0-9]{1,7})")] private static partial Regex Count();
    [GeneratedRegex(@"([0-9]{1,3})\s*%")] private static partial Regex Percent();
}
