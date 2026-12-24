using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using SkiaSharp;

namespace BibleStudy.App;

/// <summary>
/// Soft shadows that cost a phone next to nothing while the page scrolls. The shadow of a border (BoxShadow) is blurred again in every frame, and for
/// each one the graphics chip has to switch to a picture of its own and back; the tiles of the start page took two thirds of the whole frame that way.
/// Here the shadow is blurred once, into a small picture of its corners and edges, and then only laid around the control, stretched to its size.
/// Tiles of the same kind share one picture. Only on phones: a PC draws the blurred ones without trouble.
/// </summary>
sealed class PhoneShadow
{
    /// <summary>The shadow of a border (or of the inside of a button) on a phone, in place of its BoxShadow.</summary>
    public static readonly AttachedProperty<BoxShadows> ShadowProperty = AvaloniaProperty.RegisterAttached<PhoneShadow, Control, BoxShadows>("Shadow");
    static readonly AttachedProperty<PhoneShadow?> OwnProperty = AvaloniaProperty.RegisterAttached<PhoneShadow, Control, PhoneShadow?>("Own");

    static PhoneShadow() => ShadowProperty.Changed.AddClassHandler<Control>((c, _) =>
    {
        if (c.GetValue(OwnProperty) is { } own) own.Update();
        else if (c.GetValue(ShadowProperty).Count > 0) c.SetValue(OwnProperty, new PhoneShadow(c));
    });

    /// <summary>Gives a border this shadow: on a phone as a picture, on a PC as it always was.</summary>
    public static void Set(Border border, BoxShadows shadow)
    {
        if (!AppPlatform.IsMobile) { border.BoxShadow = shadow; return; }
        border.BoxShadow = default;   // the shadow that a style may give it, too
        border.SetValue(ShadowProperty, shadow);
    }

    /// <summary>Gives a border the shadow with this name from the theme.</summary>
    public static void Bind(Border border, IObservable<object?> resource)
    {
        if (!AppPlatform.IsMobile) { border.Bind(Border.BoxShadowProperty, resource); return; }
        border.BoxShadow = default;
        border.Bind(ShadowProperty, resource);
    }

    readonly Control _on;
    CompositionCustomVisual? _visual;

    PhoneShadow(Control on)
    {
        _on = on;
        on.AttachedToVisualTree += (_, _) => Update();
        on.DetachedFromVisualTree += (_, _) => { if (_visual is not null) ElementComposition.SetElementChildVisual(_on, null); _visual = null; };
        on.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.BoundsProperty || e.Property == Border.CornerRadiusProperty || e.Property == ContentPresenter.CornerRadiusProperty) Update();
        };
        Update();
    }

    void Update()
    {
        if (TopLevel.GetTopLevel(_on) is not { } top) return;
        if (_visual is null)
        {
            if (ElementComposition.GetElementVisual(_on)?.Compositor is not { } compositor) return;
            _visual = compositor.CreateCustomVisual(new Painter());
            _visual.ClipToBounds = false;   // the shadow lies outside of the control
            ElementComposition.SetElementChildVisual(_on, _visual);
        }
        var size = _on.Bounds.Size;
        var corner = _on switch { Border b => b.CornerRadius, ContentPresenter p => p.CornerRadius, _ => default };
        _visual.Size = new Vector(size.Width, size.Height);
        _visual.SendHandlerMessage(ShadowPicture.For(_on.GetValue(ShadowProperty), corner.TopLeft, size, top.RenderScaling) ?? (object)"none");
    }

    sealed class Painter : CompositionCustomVisualHandler
    {
        ShadowPicture? _picture;

        public override void OnMessage(object message)
        {
            var next = message as ShadowPicture;
            if (ReferenceEquals(next, _picture)) return;
            _picture = next;
            Invalidate();
        }

        public override Rect GetRenderBounds() => new Rect(default, new Size(EffectiveSize.X, EffectiveSize.Y)).Inflate(_picture?.Reach ?? 0);

        public override void OnRender(ImmediateDrawingContext context)
        {
            if (_picture is not { } picture || context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
            using var lease = feature.Lease();
            picture.Draw(lease.SkCanvas, new Size(EffectiveSize.X, EffectiveSize.Y), lease.CurrentOpacity);
        }
    }
}

/// <summary>The picture of a shadow: four corners and a strip of each edge, hollow where the control itself is.</summary>
sealed class ShadowPicture
{
    static readonly ConcurrentDictionary<(BoxShadows, double, double, double), ShadowPicture> Made = new();

    readonly (SKImage mask, SKColor color)[] _layers;   // the shape at full strength, coloured only when it is laid down: a faint colour rounded into a picture would shift
    readonly int _fixed, _strip;   // the pixels of a corner, and of the strip between two corners that is stretched
    readonly float _scale;

    /// <summary>How far the shadow reaches beyond the control.</summary>
    public double Reach { get; }

    public static ShadowPicture? For(BoxShadows shadows, double corner, Size size, double scale)
    {
        var half = Math.Min(size.Width, size.Height) / 2;
        if (shadows.Count == 0 || half < 1) return null;
        corner = Math.Min(corner, half);
        // the blur also softens the edge towards the inside; a control smaller than that gets a picture with less of it
        double inner = 0;
        for (var i = 0; i < shadows.Count; i++) inner = Math.Max(inner, 3 * Sigma(shadows[i]) + Math.Max(0, -shadows[i].Spread) + Math.Max(Math.Abs(shadows[i].OffsetX), Math.Abs(shadows[i].OffsetY)));
        inner = Math.Floor(Math.Min(corner + inner, half));
        if (Made.Count > 200) Made.Clear();   // colours and sizes are few; this is only for a day of trying them all
        return Made.GetOrAdd((shadows, corner, Math.Max(inner, corner), scale), static k => new ShadowPicture(k.Item1, k.Item2, k.Item3, k.Item4));
    }

    static double Sigma(BoxShadow s) => s.Blur <= 0 ? 0 : 0.288675 * s.Blur + 0.5;   // as Avalonia blurs a BoxShadow of this radius

    ShadowPicture(BoxShadows shadows, double corner, double inner, double scale)
    {
        for (var i = 0; i < shadows.Count; i++)
        {
            var s = shadows[i];
            Reach = Math.Max(Reach, 3 * Sigma(s) + s.Spread + Math.Max(Math.Abs(s.OffsetX), Math.Abs(s.OffsetY)));
        }
        _scale = (float)scale;
        var reach = (int)Math.Ceiling(Reach * scale);
        Reach = reach / scale;
        _fixed = reach + (int)Math.Ceiling(inner * scale);
        _strip = 4;
        var side = 2 * _fixed + _strip;
        var box = SKRect.Create(reach, reach, side - 2 * reach, side - 2 * reach);
        var radius = (float)(corner * scale);
        _layers = new (SKImage, SKColor)[shadows.Count];
        for (var i = 0; i < shadows.Count; i++)
        {
            var s = shadows[i];
            using var surface = SKSurface.Create(new SKImageInfo(side, side, SKColorType.Alpha8, SKAlphaType.Premul));
            var canvas = surface.Canvas;
            var spread = (float)(s.Spread * scale);
            var cast = box; cast.Inflate(spread, spread); cast.Offset((float)s.OffsetX, (float)s.OffsetY);   // Avalonia moves a shadow by whole pixels of the screen, whatever the scale; so the cards keep their look
            var round = Math.Max(0, radius + spread);
            using var blur = s.Blur > 0 ? SKImageFilter.CreateBlur((float)(Sigma(s) * scale), (float)(Sigma(s) * scale)) : null;
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true, ImageFilter = blur };
            canvas.DrawRoundRect(cast, round, round, paint);
            using var hollow = new SKPaint { BlendMode = SKBlendMode.Clear, IsAntialias = true };
            canvas.DrawRoundRect(box, radius, radius, hollow);
            _layers[i] = (surface.Snapshot(), new SKColor(s.Color.R, s.Color.G, s.Color.B, s.Color.A));
        }
    }

    public void Draw(SKCanvas canvas, Size size, double opacity)
    {
        var target = new SKRect((float)(-Reach * _scale), (float)(-Reach * _scale), (float)((size.Width + Reach) * _scale), (float)((size.Height + Reach) * _scale));
        canvas.Save();
        canvas.Scale(1 / _scale);
        // one pixel of the strip on either side stays with its corner, so the stretching never reaches into it
        var middle = new SKRectI(_fixed + 1, _fixed + 1, _fixed + _strip - 1, _fixed + _strip - 1);
        for (var i = _layers.Length - 1; i >= 0; i--)
        {
            var (mask, color) = _layers[i];
            using var paint = new SKPaint { Color = color.WithAlpha((byte)Math.Clamp(Math.Round(opacity * color.Alpha), 0, 255)) };
            canvas.DrawImageNinePatch(mask, middle, target, SKFilterMode.Linear, paint);
        }
        canvas.Restore();
    }
}
