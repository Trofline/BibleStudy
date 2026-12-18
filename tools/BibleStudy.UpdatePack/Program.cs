using BibleStudy.Core;

// Used by release.ps1: lists a finished program folder and makes the pack with its new files.
//   BibleStudy.UpdatePack <folder> <rid> <version> <output folder> [manifest of the previous release] [--tag <release tag>]
//                          --tag beta: the pack goes into the rolling beta release (release.ps1 -BetaChannel), not into "v<version>"
//   BibleStudy.UpdatePack bundle <release folder> <version> <file.bsupdate>   one local update file of all systems (release.ps1 -Beta)
if (args.Length == 4 && args[0] == "bundle")
{
    var rids = DeltaUpdate.BundleLocal(args[1], args[2], args[3]);
    Console.WriteLine($"{Path.GetFileName(args[3])}: {string.Join(", ", rids)}, {new FileInfo(args[3]).Length / 1048576.0:0.0} MB");
    return 0;
}
string? tag = null;
var at = Array.IndexOf(args, "--tag");
if (at >= 0)
{
    if (at + 1 >= args.Length) { Console.Error.WriteLine("--tag needs a value"); return 2; }
    tag = args[at + 1];
    args = [.. args[..at], .. args[(at + 2)..]];
}
if (args.Length < 4) { Console.Error.WriteLine("usage: <folder> <rid> <version> <output folder> [previous manifest]"); return 2; }
var (folder, rid, version, output) = (args[0], args[1], args[2], args[3]);
var previous = args.Length > 4 && File.Exists(args[4]) ? DeltaUpdate.ParseManifest(File.ReadAllText(args[4])) : null;
var manifest = DeltaUpdate.BuildPack(folder, rid, version, previous, output, tag);
var json = DeltaUpdate.WriteManifest(manifest);
File.WriteAllText(Path.Combine(folder, DeltaUpdate.ManifestName), json);
File.WriteAllText(Path.Combine(output, DeltaUpdate.ManifestAsset(rid, version)), json);
var fresh = manifest.Files.Where(f => f.Tag == (tag ?? "v" + version)).ToList();
Console.WriteLine($"{rid}: {manifest.Files.Count} files, {fresh.Count} new, pack {fresh.Sum(f => f.Length) / 1048576.0:0.0} MB{(previous is null ? " (no previous manifest: everything is new)" : "")}");
foreach (var f in fresh.Take(25)) Console.WriteLine("  " + f.Path);
if (fresh.Count > 25) Console.WriteLine($"  … and {fresh.Count - 25} more");
return 0;
