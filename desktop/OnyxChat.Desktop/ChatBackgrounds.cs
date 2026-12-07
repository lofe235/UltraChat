using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OnyxChat;

/// <summary>
/// Двадцать фонов чата: десять мягких градиентных и десять узорных.
/// Все рисунки строятся сразу на всё полотно (без маленького повторяющегося
/// тайла), поэтому не видно «квадратиков» и стыков.
/// </summary>
public static class ChatBackgrounds
{
    public sealed record Preset(string Id, string Name, bool Pattern);

    public static readonly Preset[] All =
    {
        new("none", "Без узора", false),
        new("mist", "Туман", false),
        new("aurora", "Аврора", false),
        new("ash", "Пепел", false),
        new("flow", "Течение", false),
        new("haze", "Дымка", false),
        new("dusk", "Сумерки", false),
        new("frost", "Иней", false),
        new("silk", "Шёлк", false),
        new("depth", "Глубина", false),

        new("tg1", "Узор 1", true),
        new("tg2", "Узор 2", true),
        new("tg3", "Узор 3", true),
        new("tg4", "Узор 4", true),
        new("tg5", "Узор 5", true),
        new("tg6", "Узор 6", true),
        new("tg7", "Узор 7", true),
        new("tg8", "Узор 8", true),
        new("tg9", "Узор 9", true),
        new("tg10", "Узор 10", true),
        new("tg11", "Узор 11", true),
        new("tg12", "Узор 12", true),
        new("tg13", "Узор 13", true),
        new("tg14", "Узор 14", true),
        new("tg15", "Узор 15", true),
        new("tg16", "Узор 16", true),
        new("tg17", "Узор 17", true),
        new("tg18", "Узор 18", true),
        new("tg19", "Узор 19", true),
        new("tg20", "Узор 20", true),
        new("tg21", "Узор 21", true),
        new("tg22", "Узор 22", true),
        new("tg23", "Узор 23", true),
        new("tg24", "Узор 24", true),
        new("tg25", "Узор 25", true),
        new("tg26", "Узор 26", true),
        new("tg27", "Узор 27", true),
        new("tg28", "Узор 28", true),
        new("tg29", "Узор 29", true),
        new("tg30", "Узор 30", true),
        new("tg31", "Узор 31", true),
    };

    private static readonly Dictionary<string, Brush> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static void Invalidate() => Cache.Clear();

    public static Preset? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        foreach (var preset in All)
            if (string.Equals(preset.Id, id, StringComparison.OrdinalIgnoreCase)) return preset;
        return null;
    }

    public static Brush Get(string? id)
    {
        if (TryParseDoodle(id, out var n, out var palette))
        {
            var doodleKey = $"doodle{n}:{palette.Key}";
            if (Cache.TryGetValue(doodleKey, out var doodleCached)) return doodleCached;
            var doodleBrush = DoodleSwatch(n, palette);
            Cache[doodleKey] = doodleBrush;
            return doodleBrush;
        }

        if (string.IsNullOrWhiteSpace(id)) id = "none";
        if (Find(id) == null) id = "none";

        var key = id.ToLowerInvariant();
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var brush = Build(key);
        Cache[key] = brush;
        return brush;
    }

    // ---------- цвета ----------

    private static Color Bg => ThemeManager.BackgroundColor;

    private static Color Ink => ThemeManager.IsLight
        ? Color.FromRgb(0x17, 0x13, 0x0E)
        : Color.FromRgb(0xFF, 0xFF, 0xFF);

    private static Color Accent => ThemeManager.AccentColor;

    private static Color A(Color color, double alpha)
        => Color.FromArgb((byte)Math.Clamp(Math.Round(alpha * 255), 0, 255), color.R, color.G, color.B);

    private static Color Mix(Color a, Color b, double t)
        => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t));

    private static double Rnd(ref uint seed)
    {
        seed = seed * 1664525u + 1013904223u;
        return (seed >> 8) / 16777216.0;
    }

    // ---------- фабрика ----------

    private static Brush Build(string id) => id switch
    {
        "none" => Soft(None()),
        "mist" => Soft(Mist()),
        "aurora" => Soft(Aurora()),
        "ash" => Soft(Ash()),
        "flow" => Soft(Flow()),
        "haze" => Soft(Haze()),
        "dusk" => Soft(Dusk()),
        "frost" => Soft(Frost()),
        "silk" => Soft(Silk()),
        "depth" => Soft(Depth()),

        _ => Brushes.Transparent,
    };

    // ---------- мягкие фоны ----------

    private static DrawingGroup None()
    {
        var g = Base();
        g.Children.Add(Rect(new LinearGradientBrush(A(Ink, 0.055), A(Ink, 0), 90)));
        g.Children.Add(Vignette(ThemeManager.IsLight ? 0.05 : 0.22));
        return g;
    }

    private static DrawingGroup Mist()
    {
        var g = Base();
        g.Children.Add(Glow(Accent, 0.20, new Point(0.08, 0.02), 0.62, 0.55));
        g.Children.Add(Glow(Mix(Accent, Colors.White, 0.35), 0.11, new Point(1.0, 1.0), 0.66, 0.60));
        g.Children.Add(Glow(Colors.White, 0.035, new Point(0.52, 0.46), 0.80, 0.60));
        return g;
    }

    private static DrawingGroup Aurora()
    {
        var g = Base();
        g.Children.Add(Glow(Color.FromRgb(0x5E, 0xC8, 0xC4), 0.15, new Point(0.16, 0.10), 0.52, 0.46));
        g.Children.Add(Glow(Color.FromRgb(0x7C, 0x86, 0xE8), 0.14, new Point(0.86, 0.88), 0.58, 0.52));
        g.Children.Add(Glow(Color.FromRgb(0xC0, 0x8F, 0xD8), 0.08, new Point(0.54, 0.44), 0.46, 0.40));
        g.Children.Add(Glow(Colors.White, 0.025, new Point(0.5, 0.5), 0.9, 0.7));
        return g;
    }

    private static DrawingGroup Ash()
    {
        var g = Base();
        uint seed = 0x9E3779B9;
        for (var row = 0; row < 24; row++)
        for (var col = 0; col < 40; col++)
        {
            var x = (col + 0.5) / 40.0 + (Rnd(ref seed) - 0.5) * 0.02;
            var y = (row + 0.5) / 24.0 + (Rnd(ref seed) - 0.5) * 0.03;
            var radius = 0.0004 + Rnd(ref seed) * 0.0011;
            var alpha = 0.015 + Rnd(ref seed) * 0.035;
            g.Children.Add(Dot(new Point(x, y), radius, A(Ink, alpha)));
        }
        g.Children.Add(Glow(Accent, 0.05, new Point(0.15, 0.1), 0.8, 0.6));
        return g;
    }

    private static DrawingGroup Flow()
    {
        var g = Base();
        var stripes = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
        };
        stripes.GradientStops.Add(new GradientStop(A(Colors.Black, 0), 0.00));
        for (var i = 0; i < 5; i++)
        {
            var at = 0.08 + i * 0.20;
            stripes.GradientStops.Add(new GradientStop(A(Ink, 0.03), at));
            stripes.GradientStops.Add(new GradientStop(A(Accent, 0.035), at + 0.055));
            stripes.GradientStops.Add(new GradientStop(A(Ink, 0.00), at + 0.12));
        }
        g.Children.Add(Rect(stripes));
        g.Children.Add(Glow(Accent, 0.09, new Point(0.0, 1.0), 0.6, 0.5));
        g.Children.Add(Vignette(0.16));
        return g;
    }

    private static DrawingGroup Haze()
    {
        var g = Base();
        g.Children.Add(Glow(Ink, 0.045, new Point(0.5, 0.18), 0.95, 0.16));
        g.Children.Add(Glow(Accent, 0.07, new Point(0.35, 0.52), 0.90, 0.20));
        g.Children.Add(Glow(Ink, 0.035, new Point(0.65, 0.84), 1.0, 0.18));
        g.Children.Add(Vignette(0.18));
        return g;
    }

    private static DrawingGroup Dusk()
    {
        var g = Base();
        var top = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
        };
        top.GradientStops.Add(new GradientStop(A(Color.FromRgb(0x4C, 0x4A, 0x9E), 0.13), 0));
        top.GradientStops.Add(new GradientStop(A(Colors.Black, 0), 0.55));
        g.Children.Add(Rect(top));
        g.Children.Add(Glow(Color.FromRgb(0xE0, 0x8C, 0x9E), 0.075, new Point(0.92, 1.0), 0.62, 0.55));
        g.Children.Add(Glow(Color.FromRgb(0x5E, 0x9F, 0xC8), 0.06, new Point(0.06, 0.94), 0.5, 0.45));
        return g;
    }

    private static DrawingGroup Frost()
    {
        var g = Base();
        g.Children.Add(Glow(Color.FromRgb(0xBF, 0xE2, 0xF7), 0.14, new Point(0.5, -0.05), 0.85, 0.42));
        g.Children.Add(Glow(Accent, 0.06, new Point(0.12, 0.28), 0.45, 0.40));

        var lines = new GeometryGroup();
        for (var i = 0; i < 7; i++)
        {
            var x = 0.08 + i * 0.14;
            lines.Children.Add(new LineGeometry(new Point(x, 0.0), new Point(x + 0.10, 0.34)));
            lines.Children.Add(new LineGeometry(new Point(x, 0.0), new Point(x - 0.06, 0.26)));
        }
        g.Children.Add(Stroke(lines, A(Ink, 0.035), 0.0014));
        g.Children.Add(Vignette(0.20));
        return g;
    }

    private static DrawingGroup Silk()
    {
        var g = Base();
        var silk = new LinearGradientBrush
        {
            StartPoint = new Point(0.1, 0),
            EndPoint = new Point(0.9, 1),
        };
        silk.GradientStops.Add(new GradientStop(A(Accent, 0.025), 0.00));
        silk.GradientStops.Add(new GradientStop(A(Ink, 0.07), 0.22));
        silk.GradientStops.Add(new GradientStop(A(Accent, 0.035), 0.46));
        silk.GradientStops.Add(new GradientStop(A(Ink, 0.05), 0.66));
        silk.GradientStops.Add(new GradientStop(A(Accent, 0.055), 0.86));
        silk.GradientStops.Add(new GradientStop(A(Ink, 0.02), 1.00));
        g.Children.Add(Rect(silk));
        g.Children.Add(Vignette(0.18));
        return g;
    }

    private static DrawingGroup Depth()
    {
        var g = Base();
        var center = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.42),
            GradientOrigin = new Point(0.5, 0.42),
            RadiusX = 0.72,
            RadiusY = 0.62,
        };
        center.GradientStops.Add(new GradientStop(A(Accent, 0.08), 0));
        center.GradientStops.Add(new GradientStop(A(Accent, 0.015), 0.55));
        center.GradientStops.Add(new GradientStop(A(Colors.Black, ThemeManager.IsLight ? 0.02 : 0.30), 1));
        g.Children.Add(Rect(center));
        g.Children.Add(Vignette(ThemeManager.IsLight ? 0.06 : 0.28));
        return g;
    }

    // ---------- узоры Telegram (растровые маски + градиент) ----------

    public sealed record Palette(string Key, string Name, Color[] Stops);

    public static readonly Palette[] Palettes =
    {
        new("aurora", "Аврора", new[]
        {
            Color.FromRgb(0x4F, 0xD0, 0x8A), Color.FromRgb(0x35, 0xC9, 0xC4),
            Color.FromRgb(0x4A, 0x8B, 0xF0), Color.FromRgb(0x9B, 0x6B, 0xF2),
            Color.FromRgb(0xE8, 0x6B, 0xB0),
        }),
        new("ocean", "Океан", new[]
        {
            Color.FromRgb(0x3F, 0xD0, 0xD8), Color.FromRgb(0x3A, 0x9B, 0xF0),
            Color.FromRgb(0x4A, 0x6B, 0xEA), Color.FromRgb(0x6A, 0x5B, 0xE0),
        }),
        new("sunset", "Закат", new[]
        {
            Color.FromRgb(0xF2, 0xC0, 0x5A), Color.FromRgb(0xF2, 0x9A, 0x5A),
            Color.FromRgb(0xE8, 0x6A, 0x7A), Color.FromRgb(0xB8, 0x5A, 0xE8),
        }),
        new("mint", "Мята", new[]
        {
            Color.FromRgb(0x8F, 0xE8, 0xB0), Color.FromRgb(0x4F, 0xD0, 0xB0),
            Color.FromRgb(0x35, 0xC0, 0xC8),
        }),
        new("rose", "Роза", new[]
        {
            Color.FromRgb(0xF2, 0xA0, 0xC8), Color.FromRgb(0xE8, 0x6B, 0xB0),
            Color.FromRgb(0xC4, 0x5A, 0xE8),
        }),
        new("mono", "Моно", new[]
        {
            Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xC9, 0xD4, 0xDC),
            Color.FromRgb(0x8F, 0xA0, 0xAC),
        }),
    };

    private const int DoodleCount = 31;

    private static readonly Dictionary<int, BitmapImage> FullImages = new();
    private static readonly Dictionary<int, BitmapImage> Thumbs = new();

    public static bool IsDoodle(string? id) => TryParseDoodle(id, out _, out _);

    public static string BaseId(string? id)
        => TryParseDoodle(id, out var n, out _) ? $"tg{n}" : (id ?? "none");

    public static string PaletteOf(string? id)
        => TryParseDoodle(id, out _, out var palette) ? palette.Key : "aurora";

    public static string WithPalette(string? id, string? paletteKey)
    {
        var n = TryParseDoodle(id, out var parsed, out _) ? parsed : 1;
        return $"tg{n}-{FindPalette(paletteKey).Key}";
    }

    private static Palette FindPalette(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key))
            foreach (var palette in Palettes)
                if (string.Equals(palette.Key, key, StringComparison.OrdinalIgnoreCase))
                    return palette;
        return Palettes[0];
    }

    private static bool TryParseDoodle(string? id, out int n, out Palette palette)
    {
        n = 0;
        palette = Palettes[0];
        if (string.IsNullOrWhiteSpace(id)) return false;
        id = id.Trim().ToLowerInvariant();
        if (!id.StartsWith("tg", StringComparison.Ordinal)) return false;

        var rest = id[2..];
        var dash = rest.IndexOf('-');
        var number = dash >= 0 ? rest[..dash] : rest;
        var paletteKey = dash >= 0 ? rest[(dash + 1)..] : null;
        if (!int.TryParse(number, out n) || n < 1 || n > DoodleCount) return false;

        palette = FindPalette(paletteKey);
        return true;
    }

    /// <summary>Подложка под узор: тёмный градиент в цветах палитры.</summary>
    public static Brush GetBackground(string? id)
    {
        if (!TryParseDoodle(id, out _, out var palette)) return Get(id);

        var light = ThemeManager.IsLight;
        var stops = palette.Stops;
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
        };
        brush.GradientStops.Add(new GradientStop(Mix(Bg, stops[0], light ? 0.10 : 0.16), 0.0));
        brush.GradientStops.Add(new GradientStop(Mix(Bg, stops[stops.Length / 2], light ? 0.06 : 0.10), 0.5));
        brush.GradientStops.Add(new GradientStop(Mix(Bg, stops[^1], light ? 0.10 : 0.16), 1.0));
        brush.Freeze();
        return brush;
    }

    /// <summary>Маска узора (белые линии) и градиентная заливка для неё.</summary>
    public static (BitmapSource Image, Brush Tint)? GetDoodle(string? id)
    {
        if (!TryParseDoodle(id, out var n, out var palette)) return null;

        var light = ThemeManager.IsLight;
        var alpha = light ? 0.30 : 0.46;
        var stops = palette.Stops;
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
        };
        for (var i = 0; i < stops.Length; i++)
        {
            var t = stops.Length == 1 ? 1.0 : i / (double)(stops.Length - 1);
            brush.GradientStops.Add(new GradientStop(A(stops[i], alpha), t));
        }
        brush.Freeze();
        return (GetFullImage(n), brush);
    }

    private static Brush DoodleSwatch(int n, Palette palette)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(
            new SolidColorBrush(Mix(Bg, palette.Stops[0], ThemeManager.IsLight ? 0.12 : 0.18)), null,
            new RectangleGeometry(new Rect(0, 0, 1, 1))));
        group.Children.Add(new GeometryDrawing(
            new ImageBrush(GetThumb(n)) { Stretch = Stretch.UniformToFill },
            null,
            new RectangleGeometry(new Rect(0, 0, 1, 1))));

        var brush = new DrawingBrush(group)
        {
            Viewport = new Rect(0, 0, 1, 1),
            ViewportUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = new Rect(0, 0, 1, 1),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill,
            TileMode = TileMode.None,
        };
        brush.Freeze();
        return brush;
    }

    private static BitmapImage GetFullImage(int n)
    {
        if (FullImages.TryGetValue(n, out var cached)) return cached;
        if (FullImages.Count >= 3) FullImages.Clear();
        var bitmap = LoadPng(n, 0);
        FullImages[n] = bitmap;
        return bitmap;
    }

    private static BitmapImage GetThumb(int n)
    {
        if (Thumbs.TryGetValue(n, out var cached)) return cached;
        var bitmap = LoadPng(n, 200);
        Thumbs[n] = bitmap;
        return bitmap;
    }

    private static BitmapImage LoadPng(int n, int decodeWidth)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = new Uri($"pack://application:,,,/Assets/Patterns/tg-{n}.png", UriKind.Absolute);
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (decodeWidth > 0) bitmap.DecodePixelWidth = decodeWidth;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }


    // ---------- примитивы ----------

    private static DrawingGroup Base()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(
            new SolidColorBrush(Bg),
            null,
            new RectangleGeometry(new Rect(0, 0, 1, 1))));
        return group;
    }

    private static GeometryDrawing Rect(Brush brush)
        => new(brush, null, new RectangleGeometry(new Rect(0, 0, 1, 1)));

    private static GeometryDrawing Glow(Color color, double alpha, Point center, double rx, double ry)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
        };
        brush.GradientStops.Add(new GradientStop(A(color, alpha), 0));
        brush.GradientStops.Add(new GradientStop(A(color, alpha * 0.45), 0.55));
        brush.GradientStops.Add(new GradientStop(A(color, 0), 1));
        return new GeometryDrawing(brush, null, new EllipseGeometry(center, rx, ry));
    }

    private static GeometryDrawing Vignette(double alpha)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.78,
            RadiusY = 0.72,
        };
        brush.GradientStops.Add(new GradientStop(A(Colors.Black, 0), 0));
        brush.GradientStops.Add(new GradientStop(A(Colors.Black, 0), 0.55));
        brush.GradientStops.Add(new GradientStop(A(Colors.Black, alpha), 1));
        return new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(0, 0, 1, 1)));
    }

    private static GeometryDrawing Dot(Point center, double radius, Color color)
        => new(new SolidColorBrush(color), null, new EllipseGeometry(center, radius, radius));

    private static GeometryDrawing Stroke(Geometry geometry, Color color, double thickness)
        => new(null, new Pen(new SolidColorBrush(color), thickness), geometry);

    private static DrawingBrush Soft(DrawingGroup group)
    {
        var brush = new DrawingBrush(group)
        {
            Viewport = new Rect(0, 0, 1, 1),
            ViewportUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = new Rect(0, 0, 1, 1),
            ViewboxUnits = BrushMappingMode.Absolute,
            TileMode = TileMode.None,
            Stretch = Stretch.Fill,
        };
        brush.Freeze();
        return brush;
    }
}
