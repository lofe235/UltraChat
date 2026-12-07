using System.Windows;
using System.Windows.Media;

namespace OnyxChat;

/// <summary>
/// Палитры приложения. Меняем кисти в ресурсах приложения, а XAML ссылается
/// на них через DynamicResource — поэтому тема переключается на лету.
/// </summary>
public static class ThemeManager
{
    public static readonly (string Id, string Name, string Hint)[] Themes =
    {
        ("onyx", "Сталь", "Холодный сине-стальной акцент"),
        ("mono", "Монохром", "Графит и белый, без цвета"),
        ("moss", "Изумруд", "Глубокий зелёный акцент"),
        ("indigo", "Индиго", "Сине-фиолетовый акцент"),
        ("rose", "Роза", "Приглушённый розово-винный"),
        ("day", "Светлая", "Тёплая светлая тема"),
    };

    public static string Current { get; private set; } = "onyx";
    public static event Action<string>? Changed;

    /// <summary>Базовый цвет фона текущей темы — нужен генератору фонов чата.</summary>
    public static Color BackgroundColor { get; private set; } = Color.FromRgb(0x07, 0x09, 0x0C);
    public static Color AccentColor { get; private set; } = Color.FromRgb(0x8F, 0xB6, 0xD9);
    public static Color TextColor { get; private set; } = Color.FromRgb(0xF2, 0xF6, 0xFA);

    private sealed record Palette(
        string Bg, string Panel, string Panel2, string Raise, string Raise2,
        string Stroke, string Stroke2, string Text, string Text2, string Text3,
        string Accent, string Accent2, string Green, string Red, string Ink,
        string Own1, string Own2, string Grad1, string Grad2,
        string Dim, string Hover, string Line, string RedDim);

    private static readonly Dictionary<string, Palette> Palettes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["onyx"] = new(
            "#07090C", "#0B0E13", "#10151B", "#151C24", "#1B242E",
            "#222D39", "#2D3B4A", "#F2F6FA", "#A4B0BD", "#6B7886",
            "#8FB6D9", "#B9D9F6", "#5ED6A8", "#F07178", "#081018",
            "#21384D", "#162536", "#A8CCED", "#5B86B0",
            "#228FB6D9", "#338FB6D9", "#528FB6D9", "#22F07178"),
        ["mono"] = new(
            "#08090B", "#0C0D10", "#111317", "#17191E", "#1F2228",
            "#262A31", "#343941", "#F1F3F6", "#A7ACB3", "#767B84",
            "#D6D9DE", "#F2F4F7", "#6FD39A", "#F07178", "#0A0B0D",
            "#2B2F36", "#1C1F24", "#D6D9DE", "#9EA4AC",
            "#22D6D9DE", "#33D6D9DE", "#52D6D9DE", "#22F07178"),
        ["moss"] = new(
            "#060A08", "#0A100D", "#0E1511", "#131C16", "#19241C",
            "#25342A", "#314538", "#EFF6F1", "#A3B6A9", "#6E8477",
            "#7ED9A8", "#B5F0CF", "#6FE0A6", "#F07178", "#06120C",
            "#1C3A2B", "#12261C", "#B5F0CF", "#5FA37E",
            "#227ED9A8", "#337ED9A8", "#527ED9A8", "#22F07178"),
        ["indigo"] = new(
            "#08080D", "#0C0B15", "#11101C", "#171523", "#1E1B2C",
            "#292640", "#363252", "#F1F0FA", "#AEA9C6", "#7D7996",
            "#A6A0F5", "#CFC9FF", "#5FD6A0", "#F25D68", "#0C0918",
            "#2D2A50", "#1E1B38", "#CFC9FF", "#7A73C4",
            "#22A6A0F5", "#33A6A0F5", "#52A6A0F5", "#22F25D68"),
        ["rose"] = new(
            "#0B0709", "#110C11", "#160F15", "#1C141B", "#241A21",
            "#33232E", "#422F3B", "#F7EFF4", "#B9A6B0", "#87727D",
            "#E39AB4", "#F7C6D5", "#5FD6A0", "#F25D68", "#160A10",
            "#3A2230", "#281722", "#F7C6D5", "#B06C88",
            "#22E39AB4", "#33E39AB4", "#52E39AB4", "#22F25D68"),
        ["day"] = new(
            "#F4F1EA", "#FFFFFF", "#FBF9F4", "#F0ECE3", "#E6E0D3",
            "#E4DED2", "#D6CEC0", "#1B1712", "#5E584E", "#8E877B",
            "#2F5F82", "#4E86AD", "#2E9E68", "#D33A42", "#FFFFFF",
            "#DCE8F1", "#C7DAE8", "#4E86AD", "#2F5F82",
            "#1F2F5F82", "#2E2F5F82", "#662F5F82", "#22D33A42"),
    };

    public static bool IsLight => Current == "day";

    public static void Apply(string? themeId)
    {
        var id = string.IsNullOrWhiteSpace(themeId) ? "onyx" : themeId.Trim().ToLowerInvariant();
        if (!Palettes.TryGetValue(id, out var palette)) palette = Palettes["onyx"];

        var app = Application.Current;
        if (app == null) return;

        var resources = app.Resources;
        resources["BgBrush"] = Brush(palette.Bg);
        resources["PanelBrush"] = Brush(palette.Panel);
        resources["Panel2Brush"] = Brush(palette.Panel2);
        resources["RaiseBrush"] = Brush(palette.Raise);
        resources["Raise2Brush"] = Brush(palette.Raise2);
        resources["StrokeBrush"] = Brush(palette.Stroke);
        resources["Stroke2Brush"] = Brush(palette.Stroke2);
        resources["TextBrush"] = Brush(palette.Text);
        resources["Text2Brush"] = Brush(palette.Text2);
        resources["Text3Brush"] = Brush(palette.Text3);
        resources["AmberBrush"] = Brush(palette.Accent);
        resources["Amber2Brush"] = Brush(palette.Accent2);
        resources["AmberDimBrush"] = Brush(palette.Dim);
        resources["AmberHoverBrush"] = Brush(palette.Hover);
        resources["AmberLineBrush"] = Brush(palette.Line);
        resources["GreenBrush"] = Brush(palette.Green);
        resources["RedBrush"] = Brush(palette.Red);
        resources["RedDimBrush"] = Brush(palette.RedDim);
        resources["InkBrush"] = Brush(palette.Ink);

        resources["OwnBubbleBrush"] = Gradient(palette.Own1, palette.Own2);
        resources["AmberGradBrush"] = Gradient(palette.Grad1, palette.Grad2);

        Current = id;
        BackgroundColor = ToColor(palette.Bg);
        AccentColor = ToColor(palette.Accent);
        TextColor = ToColor(palette.Text);
        ChatBackgrounds.Invalidate();
        Changed?.Invoke(id);
    }

    public static string NameOf(string id)
    {
        foreach (var (themeId, name, _) in Themes)
            if (string.Equals(themeId, id, StringComparison.OrdinalIgnoreCase)) return name;
        return "Сталь";
    }

    public static string HintOf(string id)
    {
        foreach (var (themeId, _, hint) in Themes)
            if (string.Equals(themeId, id, StringComparison.OrdinalIgnoreCase)) return hint;
        return "";
    }

    private static SolidColorBrush Brush(string hex) => new(ToColor(hex));

    private static Color ToColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static LinearGradientBrush Gradient(string from, string to)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
        };
        brush.GradientStops.Add(new GradientStop(ToColor(from), 0));
        brush.GradientStops.Add(new GradientStop(ToColor(to), 1));
        brush.Freeze();
        return brush;
    }
}
