using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BibleStudy.Core.Canvas;

namespace BibleStudy.App;

/// <summary>A canvas drawn small for the list: its cards as little sheets with lines for their words, its arrows, its pictures.</summary>
sealed class CanvasPreview(CanvasBoard board, Func<string, IImage?> picture) : Control
{
    public override void Render(DrawingContext ctx)
    {
        IBrush Res(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;
        if (board.Bounds() is not { } b) return;
        var room = new Rect(Bounds.Size).Deflate(14);
        var zoom = Math.Min(0.45, Math.Min(room.Width / b.W, room.Height / b.H));
        var pan = new Vector(room.Center.X - (b.X + b.W / 2.0) * zoom, room.Center.Y - (b.Y + b.H / 2.0) * zoom);
        using var _ = ctx.PushClip(new Rect(Bounds.Size));
        using var __ = ctx.PushTransform(new Matrix(zoom, 0, 0, zoom, pan.X, pan.Y));
        var line = new SolidColorBrush(((ISolidColorBrush)Res("BsMuted")).Color, 0.45);
        var drawn = false;
        foreach (var c in board.InOrder)
        {
            if (!c.IsArea && !drawn) { Arrows(); drawn = true; }
            var box = CanvasLook.Box(c);
            ctx.DrawRectangle(CanvasLook.Ground(this, c), new Pen(CanvasLook.Edge(this, c), Math.Max(1.2, 0.9 / zoom)), box, 14, 14);
            if (c.IsArea) continue;
            if (c.Kind == CanvasKind.Picture)
            {
                if (picture(c.Ref) is { } image) using (ctx.PushClip(new RoundedRect(box, 14))) ctx.DrawImage(image, box);
                continue;
            }
            var inside = box.Deflate(14);
            if (inside.Width <= 0) continue;
            var y = inside.Y;
            if (c.Kind != CanvasKind.Text) { ctx.DrawRectangle(new SolidColorBrush(((ISolidColorBrush)Res("BsAccent")).Color, 0.7), null, new Rect(inside.X, y, inside.Width * 0.45, 9), 4, 4); y += 20; }
            var words = Math.Max(12, c.Text.Length + c.Ref.Length) * 7.0;
            for (; y + 8 <= inside.Bottom + 6 && words > 0; y += 19, words -= inside.Width)
                ctx.DrawRectangle(line, null, new Rect(inside.X, y, Math.Clamp(words, 20, inside.Width), 8), 4, 4);
        }
        if (!drawn) Arrows();
        void Arrows()
        {
            foreach (var a in board.Arrows.Values)
                CanvasLook.DrawArrow(ctx, CanvasLook.Curve(CanvasLook.Box(board.Cards[a.From]), CanvasLook.Box(board.Cards[a.To])), CanvasLook.Line(this, a), a.Ends, Math.Max(2, 1.2 / zoom));
        }
    }
}
