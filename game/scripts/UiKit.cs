using Godot;

namespace ThePlanner;

/// <summary>Small helpers that give all screens the same 1979 look.</summary>
public static class UiKit
{
    public static StyleBoxFlat Box(Color bg, Color border, int borderWidth = 1, int radius = 6, int padX = 14, int padY = 8)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthBottom = borderWidth, BorderWidthTop = borderWidth, BorderWidthLeft = borderWidth, BorderWidthRight = borderWidth,
            CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
            ContentMarginLeft = padX, ContentMarginRight = padX, ContentMarginTop = padY, ContentMarginBottom = padY,
        };
    }

    public static PanelContainer Panel(Color? bg = null, Color? border = null, int padX = 14, int padY = 8)
    {
        var p = new PanelContainer();
        p.AddThemeStyleboxOverride("panel", Box(bg ?? Palette.Panel, border ?? Palette.PanelBorder, 1, 6, padX, padY));
        return p;
    }

    public static Label Text(string text, int size, Color color, bool wrap = false)
    {
        var l = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        if (wrap)
        {
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
        return l;
    }

    public static Button Button(string text, Action onPressed, int fontSize = 15, Color? bg = null, Color? fg = null)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 32) };
        b.AddThemeFontSizeOverride("font_size", fontSize);
        var normal = Box(bg ?? new Color("3a302a"), Palette.PanelBorder, 1, 4, 10, 4);
        var hover = Box((bg ?? new Color("3a302a")).Lightened(0.12f), Palette.Mustard, 1, 4, 10, 4);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);
        b.AddThemeColorOverride("font_color", fg ?? Palette.Cream);
        b.AddThemeColorOverride("font_hover_color", fg ?? Palette.Cream);
        b.AddThemeColorOverride("font_pressed_color", fg ?? Palette.Cream);
        b.Pressed += onPressed;
        return b;
    }

    public static OptionButton Choice(IEnumerable<string> items, int selected, Action<int> onSelected, int fontSize = 14)
    {
        var o = new OptionButton { FocusMode = Control.FocusModeEnum.None, FitToLongestItem = false };
        foreach (var it in items) o.AddItem(it);
        o.Selected = selected;
        o.AddThemeFontSizeOverride("font_size", fontSize);
        o.AddThemeStyleboxOverride("normal", Box(new Color("2f2722"), Palette.PanelBorder, 1, 4, 8, 3));
        o.AddThemeStyleboxOverride("hover", Box(new Color("3d332c"), Palette.Mustard, 1, 4, 8, 3));
        o.AddThemeStyleboxOverride("pressed", Box(new Color("3d332c"), Palette.Mustard, 1, 4, 8, 3));
        o.AddThemeColorOverride("font_color", Palette.Cream);
        o.AddThemeColorOverride("font_hover_color", Palette.Cream);
        o.ItemSelected += i => onSelected((int)i);
        return o;
    }

    /// <summary>Uses a symbol only when the font can draw it, otherwise a plain fallback.</summary>
    public static string Glyph(string symbol, string fallback) =>
        ThemeDB.FallbackFont.HasChar(symbol[0]) ? symbol : fallback;
}
