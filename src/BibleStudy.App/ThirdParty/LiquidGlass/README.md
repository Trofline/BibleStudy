# LiquidGlassAvaloniaUI (vendored)

Source: https://github.com/KaranocaVe/LiquidGlassAvaloniaUI, commit cde864d6efebc5b32484eb055900308ef4f65754 (v0.2.0), MIT license (see LICENSE).

It is not published on NuGet, so its sources are copied here unchanged, except:
- the SkSL shaders live in `Assets/LiquidGlass/` (so the Android and iOS heads, which compile the App sources, embed them too) and are loaded from `avares://BibleStudy.App/Assets/LiquidGlass/`.
- many changes for speed, each marked with a comment starting with `BibleStudy:`. Among them: the backdrop is drawn with fewer pixels per point when a capture takes longer than its budget (slow phones), see `LiquidGlassBackdropProvider.CaptureScaling`.

Used only by the optional "Glassy Look" setting (Design/GlassLook.cs).
