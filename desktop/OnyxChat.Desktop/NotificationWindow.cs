using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace OnyxChat;

/// <summary>
/// Всплывающее уведомление в духе Telegram Desktop: широкая тёмная плашка
/// с круглым аватаром, именем отправителя, текстом и крестиком.
/// Появляется поверх всех окон, не забирает фокус, клик открывает чат.
/// </summary>
public sealed class OnyxNotificationWindow : Window
{
    private readonly System.Windows.Threading.DispatcherTimer _timer;
    private bool _closing;

    public event Action? Clicked;

    public OnyxNotificationWindow(string name, string text, string avatarKey, string avatarUrl)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        ShowActivated = false;
        Width = 440;

        var card = new Border
        {
            CornerRadius = new CornerRadius(0),
            Background = new SolidColorBrush(Color.FromRgb(0x23, 0x2E, 0x3C)),
            Padding = new Thickness(14, 13, 10, 13),
            Margin = new Thickness(10),
            Effect = new DropShadowEffect
            {
                BlurRadius = 26,
                ShadowDepth = 5,
                Direction = 270,
                Opacity = 0.55,
                Color = Colors.Black,
            },
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // аватар
        var avatar = new Grid { Width = 64, Height = 64, VerticalAlignment = VerticalAlignment.Center };
        var avatarBase = new Border { CornerRadius = new CornerRadius(32) };
        if (!string.IsNullOrWhiteSpace(avatarKey))
        {
            var brush = new AvatarBrushConverter().Convert(avatarKey, typeof(Brush), null, CultureInfo.CurrentCulture);
            if (brush is Brush b) avatarBase.Background = b;
        }
        avatar.Children.Add(avatarBase);

        if (!string.IsNullOrWhiteSpace(avatarUrl))
        {
            var photo = new Border { CornerRadius = new CornerRadius(32) };
            var brush = new PhotoBrushConverter().Convert(avatarUrl, typeof(Brush), null, CultureInfo.CurrentCulture);
            if (brush is Brush b) photo.Background = b;
            if (photo.Background != null) avatar.Children.Add(photo);
        }
        if (avatar.Children.Count == 1)
        {
            avatar.Children.Add(new TextBlock
            {
                Text = Profile.InitialsOf(name),
                FontSize = 21,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        grid.Children.Add(avatar);

        // текст
        var lines = new StackPanel
        {
            Margin = new Thickness(16, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var title = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(name) ? "OnyxChat" : name,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xF4, 0xF8)),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        lines.Children.Add(title);

        var preview = new TextBlock
        {
            Text = text,
            FontSize = 13.5,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(0xC5, 0xCF, 0xD9)),
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 42,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        lines.Children.Add(preview);

        Grid.SetColumn(lines, 1);
        grid.Children.Add(lines);

        // крестик
        var close = new TextBlock
        {
            Text = "✕",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0xB5, 0xC1)),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(8, 2, 8, 10),
            Cursor = Cursors.Hand,
            ToolTip = "Закрыть",
        };
        close.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            CloseAnimated();
        };
        Grid.SetColumn(close, 2);
        grid.Children.Add(close);

        card.Child = grid;
        Content = card;

        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) =>
        {
            Clicked?.Invoke();
            CloseAnimated();
        };

        var area = SystemParameters.WorkArea;
        Width = Math.Min(440, area.Width - 32);
        Left = area.Right - Width - 16;
        Top = area.Bottom - 140;

        Opacity = 0;
        card.RenderTransform = new TranslateTransform(0, 14);
        Loaded += (_, _) =>
        {
            Top = SystemParameters.WorkArea.Bottom - ActualHeight - 12;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            card.RenderTransform.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(240))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                });
        };

        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            CloseAnimated();
        };
        _timer.Start();
    }

    private void CloseAnimated()
    {
        if (_closing) return;
        _closing = true;
        _timer.Stop();
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(150));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }
}
