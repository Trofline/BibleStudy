global using System.Numerics;
using BibleStudy.App; using BibleStudy.Core.Rooms; using SkiaSharp; using UIKit; using Foundation;
UIApplication.Main(args, null, typeof(ProbeDelegate));
[Register("ProbeDelegate")]
public class ProbeDelegate : UIApplicationDelegate
{
    public override bool FinishedLaunching(UIApplication a, NSDictionary? o)
    {
        Task.Run(() => {
            var only = Environment.GetEnvironmentVariable("ROOM") ?? "tabernacle";
            try {
                Console.WriteLine($"[probe] {only} dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled}");
                _ = RoomTextures.All; Console.WriteLine($"[probe] {only} textures");
                var plain = Room.Build(only, false); Console.WriteLine($"[probe] {only} tree {plain.Tree.All.Count}");
                var r = Room.Build(only); Console.WriteLine($"[probe] {only} light {r.Tree.All.Sum(f => f.Points.Length)}");
                var p = new RoomPainter(); using var s = SKSurface.Create(new SKImageInfo(390, 450));
                foreach (var sp in r.Spots) { p.Paint(s.Canvas, r, new RoomEye(sp.At + new Vector3(0, Room.Eye, 0), sp.Yaw, sp.Pitch, 360, new(195, 225)), 390, 450, 0.3f, -1, false, 0, false); Console.WriteLine($"[probe] {only} {sp.Id} {p.Triangles}"); }
                Console.WriteLine("[probe] all done");
            } catch (Exception e) { Console.WriteLine("[probe] FAILED " + e); }
        });
        return true;
    }
}
