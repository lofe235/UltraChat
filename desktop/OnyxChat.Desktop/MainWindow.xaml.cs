using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using QRCoder;

namespace OnyxChat;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly VoiceRecorder _voice = new();
    private readonly AudioPlayback _audio = new();
    private readonly DispatcherTimer _recordTimer;
    private Chat? _recordingChat;
    private int _aboutClicks;
    private OnyxNotificationWindow? _popup;

    private static readonly Dictionary<string, RadioButton> AvatarSwatches = new();
    private static readonly Dictionary<string, RadioButton> ThemeSwatches = new();
    private static readonly Dictionary<string, RadioButton> BannerSwatches = new();
    private static readonly Dictionary<string, RadioButton> ChatBackgroundSwatches = new();
    private static readonly Dictionary<string, RadioButton> PaletteSwatches = new();
    private static readonly Dictionary<string, RadioButton> OnbAvatarSwatches = new();
    private static readonly Dictionary<string, RadioButton> OnbThemeSwatches = new();
    private static readonly Dictionary<string, RadioButton> OnbBannerSwatches = new();

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public MainWindow()
    {
        InitializeComponent();

        _vm = new MainViewModel();
        DataContext = _vm;

        _recordTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _recordTimer.Tick += (_, _) =>
        {
            if (!_voice.IsRecording) return;
            var elapsed = _voice.Elapsed;
            RecordTimeText.Text = $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";
            if (elapsed.TotalSeconds >= 300) StopRecordingAndSend();
        };

        AvatarSwatches["sage"] = SetSwatchSage;
        AvatarSwatches["clay"] = SetSwatchClay;
        AvatarSwatches["slate"] = SetSwatchSlate;
        AvatarSwatches["plum"] = SetSwatchPlum;
        AvatarSwatches["sand"] = SetSwatchSand;
        AvatarSwatches["steel"] = SetSwatchSteel;
        AvatarSwatches["onyx"] = SetSwatchOnyx;
        AvatarSwatches["amber"] = SetSwatchAmber;

        ThemeSwatches["onyx"] = ThemeOnyx;
        ThemeSwatches["mono"] = ThemeMono;
        ThemeSwatches["moss"] = ThemeMoss;
        ThemeSwatches["indigo"] = ThemeIndigo;
        ThemeSwatches["rose"] = ThemeRose;
        ThemeSwatches["day"] = ThemeDay;

        BannerSwatches["amber"] = BannerAmberSwatch;
        BannerSwatches["sunset"] = BannerSunsetSwatch;
        BannerSwatches["moss"] = BannerMossSwatch;
        BannerSwatches["ocean"] = BannerOceanSwatch;
        BannerSwatches["plum"] = BannerPlumSwatch;
        BannerSwatches["graphite"] = BannerGraphiteSwatch;
        BannerSwatches["rose"] = BannerRoseSwatch;

        ChatBackgroundSwatches.Clear();
        BuildBackgroundSwatches();

        OnbAvatarSwatches["sage"] = OnbAvaSage;
        OnbAvatarSwatches["clay"] = OnbAvaClay;
        OnbAvatarSwatches["slate"] = OnbAvaSlate;
        OnbAvatarSwatches["plum"] = OnbAvaPlum;
        OnbAvatarSwatches["sand"] = OnbAvaSand;
        OnbAvatarSwatches["steel"] = OnbAvaSteel;
        OnbAvatarSwatches["onyx"] = OnbAvaOnyx;
        OnbAvatarSwatches["amber"] = OnbAvaAmber;

        OnbThemeSwatches["onyx"] = OnbThemeOnyx;
        OnbThemeSwatches["mono"] = OnbThemeMono;
        OnbThemeSwatches["moss"] = OnbThemeMoss;
        OnbThemeSwatches["indigo"] = OnbThemeIndigo;
        OnbThemeSwatches["rose"] = OnbThemeRose;
        OnbThemeSwatches["day"] = OnbThemeDay;

        OnbBannerSwatches["amber"] = OnbBannerAmber;
        OnbBannerSwatches["sunset"] = OnbBannerSunset;
        OnbBannerSwatches["moss"] = OnbBannerMoss;
        OnbBannerSwatches["ocean"] = OnbBannerOcean;
        OnbBannerSwatches["plum"] = OnbBannerPlum;
        OnbBannerSwatches["graphite"] = OnbBannerGraphite;
        OnbBannerSwatches["rose"] = OnbBannerRose;

        _vm.MessageAdded += ScrollToEnd;
        _vm.PropertyChanged += OnVmPropertyChanged;
        _vm.AuthModeChanged += OnAuthModeChanged;
        ThemeManager.Changed += OnThemeChanged;
        _audio.StateChanged += AudioStateChanged;
        _audio.Ended += AudioEnded;
        _audio.Failed += AudioFailed;

        _vm.NotificationSoundRequested += PlayNotificationSound;
        _vm.MessageNotificationRaised += ShowDesktopNotification;
        Activated += (_, _) => _vm.WindowActive = true;
        Deactivated += (_, _) => _vm.WindowActive = false;
        Loaded += (_, _) =>
        {
            if (DateTime.Now is { Month: 12, Day: 2 })
                _vm.Toast("Год назад мы начали заново. Спасибо, что остался.");
        };

        SourceInitialized += (_, _) => ApplyTitleBar();
        Closed += (_, _) =>
        {
            _recordTimer.Stop();
            _voice.Dispose();
            _audio.Dispose();
        };
        Loaded += async (_, _) =>
        {
            ApplyTitleBar();
            SyncSwatchesLocal();
            await _vm.InitializeAsync();
            FocusAuthField();
            ScrollToEnd();
            if (_vm.AuthOpen) OnAuthModeChanged(_vm.Mode);
        };

        StartAutomationIfEnabled();
    }

    // ---------- окно ----------

    private void ApplyTitleBar()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var dark = ThemeManager.IsLight ? 0 : 1;
            if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
            {
                var fallback = ThemeManager.IsLight ? 0 : 1;
                DwmSetWindowAttribute(handle, 19, ref fallback, sizeof(int));
            }
        }
        catch
        {
            // на старых Windows останется системный заголовок
        }
    }

    private void OnThemeChanged(string theme)
    {
        ApplyTitleBar();
        if (SoftBgPanel != null)
        {
            ChatBackgrounds.Invalidate();
            BuildBackgroundSwatches();
            SyncSwatchesLocal();
        }
        _vm.RefreshChatBackgroundVisual();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.Page):
                NavChats.IsChecked = _vm.IsChatsPage;
                NavContacts.IsChecked = _vm.IsContactsPage;
                NavCalls.IsChecked = _vm.IsCallsPage;
                break;
            case nameof(MainViewModel.SelectedChat):
                FadeStream();
                ScrollToEnd();
                break;
            case nameof(MainViewModel.SettingsOpen):
                if (_vm.SettingsOpen)
                {
                    SyncSwatchesLocal();
                    SelectTab(_vm.SettingsTab);
                    if (SettingsCard.RenderTransform is TransformGroup group)
                    {
                        SettingsCard.BeginAnimation(OpacityProperty,
                            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                        SettingsScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                            new DoubleAnimation(0.955, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                        SettingsScale.BeginAnimation(ScaleTransform.ScaleYProperty,
                            new DoubleAnimation(0.955, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                    }
                    UpdateUnsavedHint();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        SetName.Focus();
                        SetName.SelectAll();
                    }));
                }
                break;
            case nameof(MainViewModel.AuthOpen):
                if (_vm.AuthOpen) Dispatcher.BeginInvoke(new Action(FocusAuthField));
                break;
            case nameof(MainViewModel.DraftTheme):
            case nameof(MainViewModel.DraftAvatar):
            case nameof(MainViewModel.DraftBanner):
            case nameof(MainViewModel.DraftChatBackground):
                SyncSwatchesLocal();
                if (_vm.IsOnboarding) SyncOnboardingSwatches();
                UpdateUnsavedHint();
                break;
            case nameof(MainViewModel.DraftName):
            case nameof(MainViewModel.DraftBio):
            case nameof(MainViewModel.DraftAvatarUrl):
            case nameof(MainViewModel.DraftBannerUrl):
            case nameof(MainViewModel.DraftChatBackgroundUrl):
                UpdateUnsavedHint();
                break;
            case nameof(MainViewModel.DeleteStage):
                if (_vm.DeleteStage == 1)
                    Dispatcher.BeginInvoke(new Action(() => DeleteCodeBox.Focus()));
                break;
        }
    }

    private void OnAuthModeChanged(AuthMode mode)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (AuthCard.RenderTransform is TranslateTransform transform)
            {
                var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200));
                var slide = new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                };
                AuthCard.BeginAnimation(OpacityProperty, fade);
                transform.BeginAnimation(TranslateTransform.YProperty, slide);
            }
            if (mode == AuthMode.Onboarding) SyncOnboardingSwatches();
            FocusAuthField();
        }));
    }

    private void FocusAuthField()
    {
        if (!_vm.AuthOpen) return;
        switch (_vm.Mode)
        {
            case AuthMode.Login: LoginEmail.Focus(); break;
            case AuthMode.Register: RegName.Focus(); break;
            case AuthMode.Confirm: ConfirmCode.Focus(); break;
            case AuthMode.Onboarding: OnbName.Focus(); break;
            case AuthMode.Forgot: ForgotEmail.Focus(); break;
            case AuthMode.Reset: ResetCode.Focus(); break;
            case AuthMode.Offline: ServerBox.Focus(); break;
        }
    }

    private void FadeStream()
    {
        var fade = new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(220));
        StreamScroll.BeginAnimation(OpacityProperty, fade);
    }

    private void ScrollToEnd()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { StreamScroll?.ScrollToEnd(); } catch { /* список мог ещё не создаться */ }
        }));
    }

    private static void Check(Dictionary<string, RadioButton> map, string key)
    {
        if (map.TryGetValue(key, out var swatch)) swatch.IsChecked = true;
    }

    private void SyncSwatchesLocal()
    {
        Check(AvatarSwatches, _vm.DraftAvatar);
        Check(ThemeSwatches, _vm.DraftTheme);
        Check(BannerSwatches, _vm.DraftBanner);
        var bg = string.IsNullOrWhiteSpace(_vm.DraftChatBackgroundUrl)
            ? (string.IsNullOrWhiteSpace(_vm.DraftChatBackground) ? "none" : _vm.DraftChatBackground)
            : "";
        if (!string.IsNullOrWhiteSpace(bg))
        {
            Check(ChatBackgroundSwatches, ChatBackgrounds.BaseId(bg));
            Check(PaletteSwatches, ChatBackgrounds.PaletteOf(bg));
        }
    }

    private void BuildBackgroundSwatches()
    {
        SoftBgPanel.Children.Clear();
        PatternBgPanel.Children.Clear();
        PalettePanel.Children.Clear();
        ChatBackgroundSwatches.Clear();
        PaletteSwatches.Clear();

        foreach (var preset in ChatBackgrounds.All)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("ChatBgSwatch"),
                GroupName = "ChatBgSwatch",
                Tag = preset.Id,
                ToolTip = preset.Name,
                Background = ChatBackgrounds.Get(preset.Id),
                Margin = new Thickness(0, 0, 7, 7),
            };
            swatch.Click += ChatBackgroundSwatch_Click;
            ChatBackgroundSwatches[preset.Id] = swatch;
            (preset.Pattern ? PatternBgPanel : SoftBgPanel).Children.Add(swatch);
        }

        foreach (var palette in ChatBackgrounds.Palettes)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("BannerSwatch"),
                GroupName = "ChatBgPalette",
                Tag = palette.Key,
                ToolTip = palette.Name,
                Background = PaletteSwatchBrush(palette),
                Margin = new Thickness(0, 0, 7, 7),
            };
            swatch.Click += PaletteSwatch_Click;
            PaletteSwatches[palette.Key] = swatch;
            PalettePanel.Children.Add(swatch);
        }
    }

    private static Brush PaletteSwatchBrush(ChatBackgrounds.Palette palette)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
        };
        for (var i = 0; i < palette.Stops.Length; i++)
        {
            var t = palette.Stops.Length == 1 ? 1.0 : i / (double)(palette.Stops.Length - 1);
            brush.GradientStops.Add(new GradientStop(palette.Stops[i], t));
        }
        brush.Freeze();
        return brush;
    }

    private void SyncOnboardingSwatches()
    {
        Check(OnbAvatarSwatches, _vm.DraftAvatar);
        Check(OnbThemeSwatches, _vm.DraftTheme);
        Check(OnbBannerSwatches, _vm.DraftBanner);
    }

    // ---------- навигация ----------

    private void NavChats_Click(object sender, RoutedEventArgs e) => _vm.Page = "chats";

    private void NavContacts_Click(object sender, RoutedEventArgs e) => _vm.Page = "contacts";

    private void NavCalls_Click(object sender, RoutedEventArgs e) => _vm.Page = "calls";

    private void NavSettings_Click(object sender, RoutedEventArgs e)
    {
        NavSettings.IsChecked = false;
        OpenSettings();
    }

    private void RailAvatar_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void OpenSettings()
    {
        _vm.OpenSettings();
        SyncSwatchesLocal();
    }

    private void Compose_Click(object sender, RoutedEventArgs e) => _vm.Page = "contacts";

    private void FocusSearch_Click(object sender, RoutedEventArgs e)
    {
        if (!_vm.IsChatsPage) _vm.Page = "chats";
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void Filter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string filter })
            _vm.Filter = filter;
    }

    private void Contacts_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListBox list) return;
        if (list.SelectedItem is Contact contact)
        {
            list.SelectedItem = null;
            _vm.OpenContact(contact);
        }
    }

    private void ContactsAdd_Click(object sender, RoutedEventArgs e)
    {
        _vm.OpenContactSearch();
        Dispatcher.BeginInvoke(new Action(() => ContactSearchBox.Focus()));
    }

    private void ContactSearchClose_Click(object sender, RoutedEventArgs e) => _vm.CloseContactSearch();

    private void ContactResult_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListBox list) return;
        if (list.SelectedItem is Contact contact)
        {
            list.SelectedItem = null;
            _vm.AddContact(contact);
        }
    }

    private void InfoToggle_Click(object sender, RoutedEventArgs e)
    {
        var open = !_vm.InfoOpen;
        _vm.InfoOpen = open;
        InfoCol.Width = open ? new GridLength(300) : new GridLength(0);
        InfoPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => _vm.ToggleMute();

    private void DismissNotice_Click(object sender, RoutedEventArgs e) => _vm.DismissNotice();

    // ---------- сообщения ----------

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        _vm.Send();
        InputBox.Focus();
    }

    private void InputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            _vm.Send();
            e.Handled = true;
        }
    }

    // ---------- вложения ----------

    private void AttachButton_Click(object sender, RoutedEventArgs e)
        => AttachMenu.IsOpen = !AttachMenu.IsOpen;

    private void AttachPhotoMenu_Click(object sender, RoutedEventArgs e)
    {
        AttachMenu.IsOpen = false;
        var dialog = new OpenFileDialog
        {
            Title = "Прикрепить фото",
            Filter = "Изображения|*.jpg;*.jpeg;*.png;*.webp;*.bmp|Все файлы|*.*",
        };
        if (dialog.ShowDialog(this) == true) SendMediaFile(dialog.FileName);
    }

    private void AttachAudioMenu_Click(object sender, RoutedEventArgs e)
    {
        AttachMenu.IsOpen = false;
        var dialog = new OpenFileDialog
        {
            Title = "Прикрепить аудио",
            Filter = "Аудио|*.mp3;*.wav;*.ogg;*.m4a|Все файлы|*.*",
        };
        if (dialog.ShowDialog(this) == true) SendMediaFile(dialog.FileName);
    }

    private void SendMediaFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp")
        {
            _ = _vm.SendPhotoAsync(path);
            return;
        }

        if (ext is ".mp3" or ".wav" or ".ogg" or ".m4a")
        {
            _ = _vm.SendAudioAsync(path);
            return;
        }

        _vm.Toast("Этот формат пока не поддерживается.");
    }

    private void Window_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        foreach (var file in files) SendMediaFile(file);
    }

    // ---------- голосовые сообщения ----------

    private void Mic_Click(object sender, RoutedEventArgs e)
    {
        if (_voice.IsRecording)
        {
            StopRecordingAndSend();
            return;
        }

        if (_vm.SelectedChat == null)
        {
            _vm.Toast("Сначала выберите чат.");
            return;
        }

        if (!_vm.IsOnline)
        {
            _vm.Toast("Нет связи с сервером — запись не отправить.");
            return;
        }

        try
        {
            _voice.Start();
        }
        catch
        {
            _vm.Toast("Микрофон недоступен. Проверьте доступ к нему в Windows.");
            return;
        }

        _recordingChat = _vm.SelectedChat;
        RecordTimeText.Text = "0:00";
        RecordingBar.Visibility = Visibility.Visible;
        MicGlyph.Text = "\uE71A";
        MicGlyph.Foreground = (Brush)FindResource("RedBrush");
        MicButton.ToolTip = "Остановить и отправить";
        _recordTimer.Start();
    }

    private void StopRecordingAndSend()
    {
        if (!_voice.IsRecording) return;

        _recordTimer.Stop();
        var duration = _voice.Elapsed.TotalSeconds;
        var path = _voice.Stop();
        var chat = _recordingChat;
        ResetRecordingUi();

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _vm.Toast("Запись не сохранилась.");
            return;
        }

        try
        {
            var info = new FileInfo(path);
            if (info.Length <= 44)
            {
                File.Delete(path);
                _vm.Toast("Слишком короткая запись.");
                return;
            }
        }
        catch
        {
            _vm.Toast("Не удалось прочитать запись.");
            return;
        }

        _ = SendRecordedAudioAsync(path, chat, duration);
    }

    private async Task SendRecordedAudioAsync(string path, Chat? chat, double duration)
    {
        try
        {
            await _vm.SendAudioAsync(path, chat, duration);
        }
        catch
        {
            _vm.Toast("Не удалось отправить голосовое сообщение.");
        }
        finally
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // временный файл не критичен
            }
        }
    }

    private void CancelRecording_Click(object sender, RoutedEventArgs e)
    {
        if (!_voice.IsRecording) return;
        _voice.Cancel();
        ResetRecordingUi();
        _vm.Toast("Запись отменена.");
    }

    private void ResetRecordingUi()
    {
        _recordTimer.Stop();
        RecordingBar.Visibility = Visibility.Collapsed;
        RecordTimeText.Text = "0:00";
        MicGlyph.Text = "\uE720";
        MicGlyph.ClearValue(TextBlock.ForegroundProperty);
        MicButton.ToolTip = "Записать голосовое сообщение";
        _recordingChat = null;
    }

    private string? _currentAudio;
    private Message? _playingMessage;

    private async void AudioBubble_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not string url || string.IsNullOrWhiteSpace(url))
            return;

        var message = element.DataContext as Message;

        if (_playingMessage != null && !ReferenceEquals(_playingMessage, message))
            _playingMessage.AudioPlaying = false;

        _playingMessage = message;
        _currentAudio = url;

        await _audio.ToggleAsync(url);

        if (message != null && _audio.Duration > TimeSpan.Zero)
            message.AudioDuration = _audio.Duration.TotalSeconds;
    }

    private void AudioStateChanged(bool playing)
    {
        if (_playingMessage != null) _playingMessage.AudioPlaying = playing;
    }

    private void AudioEnded()
    {
        if (_playingMessage != null) _playingMessage.AudioPlaying = false;
        _playingMessage = null;
        _currentAudio = null;
    }

    private void AudioFailed(string reason)
    {
        if (_playingMessage != null) _playingMessage.AudioPlaying = false;
        _playingMessage = null;
        _currentAudio = null;
        _vm.Toast("Не удалось проиграть аудио. " + reason);
    }

    private void AudioPlayer_MediaEnded(object sender, RoutedEventArgs e) => AudioEnded();

    private void AudioPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e) => AudioFailed("");

    // ---------- авторизация ----------

    private void AuthSubmit_Click(object sender, RoutedEventArgs e) => _ = _vm.SubmitAuthAsync();

    private void AuthField_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        _ = _vm.SubmitAuthAsync();
    }

    private void Login_Click(object sender, RoutedEventArgs e) => _vm.SwitchMode("Login");

    private void Register_Click(object sender, RoutedEventArgs e) => _vm.SwitchMode("Register");

    private void Forgot_Click(object sender, RoutedEventArgs e) => _vm.SwitchMode("Forgot");

    private void Server_Click(object sender, RoutedEventArgs e) => _vm.SwitchMode("Offline");

    private void Resend_Click(object sender, RoutedEventArgs e) => _ = _vm.ResendAsync();

    private void LoginPassword_Changed(object sender, RoutedEventArgs e)
    {
        _vm.Password = LoginPassword.Password;
        LoginPasswordHint.Visibility = LoginPassword.Password.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void RegPassword_Changed(object sender, RoutedEventArgs e)
    {
        _vm.Password = RegPassword.Password;
        RegPasswordHint.Visibility = RegPassword.Password.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void RegPassword2_Changed(object sender, RoutedEventArgs e)
    {
        _vm.Password2 = RegPassword2.Password;
        RegPassword2Hint.Visibility = RegPassword2.Password.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ResetPassword_Changed(object sender, RoutedEventArgs e)
    {
        _vm.Password = ResetPassword.Password;
        ResetPasswordHint.Visibility = ResetPassword.Password.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ConfirmCode_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox box) return;
        var digits = new string(box.Text.Where(char.IsDigit).Take(6).ToArray());
        if (digits != box.Text)
        {
            box.Text = digits;
            box.CaretIndex = digits.Length;
            return;
        }

        if (digits.Length == 6 && _vm.Mode == AuthMode.Confirm && !_vm.AuthBusy)
            _ = _vm.SubmitAuthAsync();
    }

    // ---------- настройки ----------

    private void ThemeSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string theme }) _vm.DraftTheme = theme;
    }

    private void BannerSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string banner }) _vm.UseBannerPreset(banner);
    }

    private void SetSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string avatar }) _vm.UseAvatarPreset(avatar);
    }

    private void PickAvatar_Click(object sender, RoutedEventArgs e) => PickPhoto(PhotoKind.Avatar);

    private void PickBanner_Click(object sender, RoutedEventArgs e) => PickPhoto(PhotoKind.Banner);

    private void PickChatBackground_Click(object sender, RoutedEventArgs e) => PickPhoto(PhotoKind.ChatBackground);

    private void ClearAvatar_Click(object sender, RoutedEventArgs e) => _vm.ClearAvatarPhoto();

    private void ClearBanner_Click(object sender, RoutedEventArgs e) => _vm.ClearBannerPhoto();

    private void ClearChatBackground_Click(object sender, RoutedEventArgs e) => _vm.ClearChatBackgroundPhoto();

    private void ChatBackgroundSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string preset }) return;
        if (ChatBackgrounds.IsDoodle(preset))
            preset = ChatBackgrounds.WithPalette(preset, ChatBackgrounds.PaletteOf(_vm.DraftChatBackground));
        _vm.UseChatBackgroundPreset(preset);
        SyncSwatchesLocal();
    }

    private void PaletteSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string key }) return;
        _vm.UseChatBackgroundPreset(ChatBackgrounds.WithPalette(_vm.DraftChatBackground, key));
        SyncSwatchesLocal();
    }

    private void OnboardingPickAvatar_Click(object sender, RoutedEventArgs e) => PickPhoto(PhotoKind.Avatar);

    private void OnboardingPickBanner_Click(object sender, RoutedEventArgs e) => PickPhoto(PhotoKind.Banner);

    private void OnboardingClearAvatar_Click(object sender, RoutedEventArgs e) => _vm.ClearAvatarPhoto();

    private void OnboardingClearBanner_Click(object sender, RoutedEventArgs e) => _vm.ClearBannerPhoto();

    private async void OnboardingFinish_Click(object sender, RoutedEventArgs e)
    {
        await _vm.FinishOnboardingAsync();
        if (!_vm.AuthOpen) InputBox.Focus();
    }

    private async void OnboardingSkip_Click(object sender, RoutedEventArgs e)
    {
        await _vm.SkipOnboardingAsync();
        if (!_vm.AuthOpen) InputBox.Focus();
    }

    private enum PhotoKind
    {
        Avatar,
        Banner,
        ChatBackground,
    }

    private void PickPhoto(PhotoKind kind)
    {
        var dialog = new OpenFileDialog
        {
            Title = kind switch
            {
                PhotoKind.Avatar => "Фото аватара",
                PhotoKind.Banner => "Фото баннера",
                _ => "Фон чата",
            },
            Filter = "Фото (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length > 30L * 1024 * 1024)
            {
                MessageBox.Show("Фото больше 30 МБ. Выберите файл поменьше.",
                    "OnyxChat", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            switch (kind)
            {
                case PhotoKind.Avatar:
                    _vm.PickAvatarPhoto(dialog.FileName);
                    break;
                case PhotoKind.Banner:
                    _vm.PickBannerPhoto(dialog.FileName);
                    break;
                default:
                    _vm.PickChatBackgroundPhoto(dialog.FileName);
                    break;
            }
        }
        catch (Exception)
        {
            MessageBox.Show("Не удалось открыть это фото. Попробуйте другое.",
                "OnyxChat", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void SettingsSave_Click(object sender, RoutedEventArgs e)
    {
        await _vm.SaveProfileAsync();
        if (!_vm.SettingsOpen) InputBox.Focus();
    }

    private void SettingsClose_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.IsDirty)
        {
            ShakeSettings();
            _vm.Toast("Есть несохранённые изменения. Сохраните или нажмите «Отмена».");
            return;
        }
        _vm.CloseSettings();
    }

    private void SettingsCancel_Click(object sender, RoutedEventArgs e) => _vm.CloseSettings();

    private void SettingsTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tab }) SelectTab(tab, fromUser: true);
    }

    private void SelectTab(string tab, bool fromUser = false)
    {
        if (fromUser && _vm.IsDirty && tab != _vm.SettingsTab)
        {
            // Discord-поведение: пока правки не сохранены, из настроек не уйти.
            TabProfile.IsChecked = _vm.SettingsTab == "profile";
            TabAppearance.IsChecked = _vm.SettingsTab == "appearance";
            TabSecurity.IsChecked = _vm.SettingsTab == "security";
            ShakeSettings();
            _vm.Toast("Сначала сохраните профиль или нажмите «Отмена».");
            return;
        }

        _vm.SettingsTab = tab;
        TabProfile.IsChecked = tab == "profile";
        TabAppearance.IsChecked = tab == "appearance";
        TabSecurity.IsChecked = tab == "security";

        ProfileTabPanel.Visibility = tab == "profile" ? Visibility.Visible : Visibility.Collapsed;
        AppearanceTabPanel.Visibility = tab == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        SecurityTabPanel.Visibility = tab == "security" ? Visibility.Visible : Visibility.Collapsed;

        if (tab == "profile")
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SetName.Focus();
                SetName.CaretIndex = SetName.Text.Length;
            }));
        }
        else if (tab == "security")
        {
            Dispatcher.BeginInvoke(new Action(() => CurrentPasswordBox.Focus()));
        }
    }

    private void UpdateUnsavedHint()
    {
        if (UnsavedHint != null)
            UnsavedHint.Visibility = _vm.IsDirty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShakeSettings()
    {
        var shake = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(420),
        };
        var frames = new (double Value, int Ms)[]
        {
            (0, 0), (-11, 55), (9, 120), (-7, 185), (5, 250), (-3, 315), (0, 420),
        };
        foreach (var (value, ms) in frames)
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));

        SettingsShake.BeginAnimation(TranslateTransform.XProperty, shake);
        UpdateUnsavedHint();
    }

    private async void DeleteAccount_Click(object sender, RoutedEventArgs e)
        => await _vm.RequestDeleteCodeAsync();

    private async void DeleteVerify_Click(object sender, RoutedEventArgs e)
        => await _vm.VerifyDeleteCodeAsync();

    private async void DeleteNext_Click(object sender, RoutedEventArgs e)
        => await _vm.PressDeleteAsync();

    private void DeleteCancel_Click(object sender, RoutedEventArgs e) => _vm.CancelDelete();

    private async void StayWithUs_Click(object sender, RoutedEventArgs e) => await _vm.StayWithUsAsync();

    private void CurrentPassword_Changed(object sender, RoutedEventArgs e)
        => _vm.CurrentPassword = CurrentPasswordBox.Password;

    private void NewPassword_Changed(object sender, RoutedEventArgs e)
        => _vm.NewPassword = NewPasswordBox.Password;

    private void ChangePassword_Click(object sender, RoutedEventArgs e) => _ = _vm.ChangePasswordAsync();

    // ---------- двухфакторная защита ----------

    private async void TwoFactorSetup_Click(object sender, RoutedEventArgs e)
    {
        await _vm.StartTwoFactorSetupAsync();
        RenderTwoFactorQr();
    }

    private void RenderTwoFactorQr()
    {
        if (string.IsNullOrWhiteSpace(_vm.TwoFactorUri)) return;
        try
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(_vm.TwoFactorUri, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data).GetGraphic(8);
            using var stream = new MemoryStream(png);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            TwoFactorQrImage.Source = image;
        }
        catch
        {
            TwoFactorQrImage.Source = null;
        }
    }

    private async void TwoFactorEnable_Click(object sender, RoutedEventArgs e)
        => await _vm.EnableTwoFactorAsync();

    private void TwoFactorCancel_Click(object sender, RoutedEventArgs e)
    {
        _vm.CancelTwoFactorSetup();
        TwoFactorQrImage.Source = null;
    }

    private async void TwoFactorDisable_Click(object sender, RoutedEventArgs e)
        => await _vm.DisableTwoFactorAsync();

    private void TwoFactorPassword_Changed(object sender, RoutedEventArgs e)
        => _vm.TwoFactorPassword = TwoFactorPasswordBox.Password;

    private void TwoFactorCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!_vm.HasTwoFactorRecovery) return;
        Clipboard.SetText(_vm.TwoFactorRecovery);
        _vm.Toast("Коды восстановления скопированы");
    }

    private async void Logout_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(
            "Выйти из аккаунта на этом компьютере?",
            "OnyxChat", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        await _vm.LogoutAsync();
        LoginPassword.Clear();
        LoginPasswordHint.Visibility = Visibility.Visible;
    }

    // ---------- уведомления и пасхалки ----------

    private void PlayNotificationSound()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets", "warm-wood.mp3");
            AudioPlayback.PlayNotification(path);
        }
        catch
        {
            // звук не критичен
        }
    }

    private void Notification_Click(object sender, MouseButtonEventArgs e) => _vm.OpenNotification();

    private void ShowDesktopNotification()
    {
        try
        {
            _popup?.Close();
            var popup = new OnyxNotificationWindow(
                _vm.NotificationName, _vm.NotificationText,
                _vm.NotificationAvatarKey, _vm.NotificationAvatarUrl);
            popup.Clicked += () =>
            {
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Show();
                Activate();
                _vm.OpenNotification();
            };
            popup.Closed += (_, _) =>
            {
                if (ReferenceEquals(_popup, popup)) _popup = null;
            };
            _popup = popup;
            popup.Show();
        }
        catch
        {
            // уведомление не должно ронять клиент
        }
    }

    private void NotificationsToggle_Click(object sender, RoutedEventArgs e)
        => _vm.NotificationsEnabled = !_vm.NotificationsEnabled;

    private void SoundToggle_Click(object sender, RoutedEventArgs e)
    {
        _vm.SoundEnabled = !_vm.SoundEnabled;
        if (_vm.SoundEnabled) PlayNotificationSound();
    }

    private void AboutLogo_Click(object sender, MouseButtonEventArgs e)
    {
        _aboutClicks++;
        if (_aboutClicks < 7) return;
        _aboutClicks = 0;
        _vm.Toast("UltraChat жив.");
    }

    // ---------- клавиши ----------

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.U
            && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
            && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            _vm.Toast("UltraChat жив. Я всё ещё здесь.");
            e.Handled = true;
            return;
        }

        if (e.Key == Key.K && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (_vm.IsChatsPage)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
            }
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Escape) return;

        if (_vm.DeleteFlowOpen)
        {
            _vm.CancelDelete();
            e.Handled = true;
            return;
        }

        if (_vm.SettingsOpen)
        {
            if (_vm.IsDirty)
            {
                ShakeSettings();
                _vm.Toast("Есть несохранённые изменения. Сохраните или нажмите «Отмена».");
            }
            else
            {
                _vm.CloseSettings();
            }
            e.Handled = true;
        }
        else if (_vm.InfoOpen)
        {
            InfoToggle_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        => _ = _vm.ShutdownAsync();
}
