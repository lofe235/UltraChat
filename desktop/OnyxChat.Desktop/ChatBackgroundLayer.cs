using System.Windows;
using System.Windows.Media;

namespace OnyxChat;

/// <summary>
/// Фон чата: мягкая подложка + узор Telegram, залитый градиентом через маску.
/// Рисуется как один элемент, поэтому перекраска и градиент не зависят от темы
/// и одинаково работают в чате и в превью настроек.
/// </summary>
public sealed class ChatBackgroundLayer : FrameworkElement
{
    public static readonly DependencyProperty PresetProperty = DependencyProperty.Register(
        nameof(Preset),
        typeof(string),
        typeof(ChatBackgroundLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public string? Preset
    {
        get => (string?)GetValue(PresetProperty);
        set => SetValue(PresetProperty, value);
    }

    public ChatBackgroundLayer()
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ThemeManager.Changed -= OnThemeChanged;
        ThemeManager.Changed += OnThemeChanged;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
        => ThemeManager.Changed -= OnThemeChanged;

    private void OnThemeChanged(string theme) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        var bounds = new Rect(0, 0, width, height);
        dc.DrawRectangle(ChatBackgrounds.GetBackground(Preset), null, bounds);

        if (ChatBackgrounds.GetDoodle(Preset) is { } doodle)
        {
            // Мелкий повторяющийся тайл, как в Telegram: дудлы не растягиваются
            // на всё окно, а идут плотным узором.
            const double tileWidth = 320.0;
            var image = doodle.Image;
            var tileHeight = tileWidth * image.Height / image.Width;

            var mask = new ImageBrush(image)
            {
                TileMode = TileMode.Tile,
                Viewbox = new Rect(0, 0, image.Width, image.Height),
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, tileWidth, tileHeight),
                ViewportUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
            };
            mask.Freeze();

            dc.PushOpacityMask(mask);
            dc.DrawRectangle(doodle.Tint, null, bounds);
            dc.Pop();
        }
    }
}
