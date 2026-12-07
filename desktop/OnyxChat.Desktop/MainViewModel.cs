using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;

namespace OnyxChat;

public enum AuthMode
{
    Login,
    TwoFactor,
    Register,
    Confirm,
    Onboarding,
    Forgot,
    Reset,
    Offline,
}

public sealed class MainViewModel : ObservableObject
{
    private static readonly Regex EmailRx = new(
        @"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    private readonly StoredSession _session;
    private readonly ApiClient _api;
    private readonly DispatcherTimer _resendTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _deleteTimer;
    private readonly Dictionary<string, CancellationTokenSource> _typingTimers = new();
    private readonly List<Contact> _directory = new();

    private OnyxSocket? _socket;
    private Chat? _lobby;
    private Chat? _selectedChat;
    private AuthMode _mode = AuthMode.Login;
    private bool _booting = true;
    private bool _authenticated;
    private bool _authBusy;
    private bool _settingsOpen;
    private bool _settingsBusy;
    private bool _infoOpen;
    private bool _online;
    private string _connectionText = "Подключение…";
    private string _email = "";
    private string _password = "";
    private string _password2 = "";
    private string _nickname = "";
    private string _code = "";
    private string _twoFactorTicket = "";
    private bool _twoFactorEnabled;
    private bool _twoFactorSetupOpen;
    private bool _twoFactorBusy;
    private string _twoFactorSecret = "";
    private string _twoFactorUri = "";
    private string _twoFactorCode = "";
    private string _twoFactorPassword = "";
    private string _twoFactorRecovery = "";
    private string _twoFactorError = "";
    private string _twoFactorInfo = "";
    private string _authError = "";
    private string _authInfo = "";
    private string _searchQuery = "";
    private string _filter = "Все";
    private string _page = "chats";
    private string _newText = "";
    private string _toastText = "";
    private string _noticeText = "";
    private string _settingsError = "";
    private string _settingsInfo = "";
    private string _settingsTab = "profile";
    private string _deleteCode = "";
    private string _deleteError = "";
    private string _deleteInfo = "";
    private string _deleteFeedback = "";
    private int _deleteStage;
    private int _deleteCountdown;
    private int _deletePresses;
    private bool _deleteBusy;
    private string _deleteToken = "";
    private string _draftName = "";
    private string _draftBio = "";
    private string _draftAvatar = "steel";
    private string _draftTheme = "onyx";
    private string _draftBanner = "amber";
    private string _draftAvatarUrl = "";
    private string _draftBannerUrl = "";
    private string _draftChatBackground = "";
    private string _draftChatBackgroundUrl = "";
    private string _pickedAvatarPath = "";
    private string _pickedBannerPath = "";
    private string _pickedChatBackgroundPath = "";
    private bool _avatarCleared;
    private bool _bannerCleared;
    private bool _chatBackgroundCleared;
    private bool _pendingOnboarding;
    private bool _contactSearchOpen;
    private string _contactQuery = "";
    private string _currentPassword = "";
    private string _newPassword = "";
    private string _serverUrl = "";
    private int _resendSeconds;
    private long _lastTypingSent;
    private readonly DispatcherTimer _notificationTimer;
    private Chat? _notificationChat;
    private bool _notificationVisible;
    private string _notificationName = "";
    private string _notificationText = "";
    private string _notificationAvatar = "steel";
    private string _notificationAvatarUrl = "";
    private string _emptyChatHint = "Напишите первым — начните разговор.";
    private bool _windowActive = true;

    /// <summary>Запрос на короткий звук уведомления (проигрывает окно).</summary>
    public event Action? NotificationSoundRequested;

    /// <summary>Новое сообщение: окно решает, показать ли карточку поверх всех окон.</summary>
    public event Action? MessageNotificationRaised;

    public MainViewModel()
    {
        _session = SessionStore.Load();
        _api = new ApiClient(_session.Server) { Token = _session.Token };

        Profile = new Profile
        {
            Id = _session.UserId,
            Name = _session.Nickname,
            Email = _session.Email,
            Theme = _session.Theme,
            Banner = _session.Banner,
            ChatBackground = _session.ChatBackground,
            AvatarId = _session.AvatarId,
            Bio = _session.Bio,
        };

        Chats = new ObservableCollection<Chat>();
        VisibleChats = new ObservableCollection<Chat>();
        Contacts = new ObservableCollection<Contact>();
        ContactResults = new ObservableCollection<Contact>();

        EnsureLobby();
        RefreshList();

        _resendTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _resendTimer.Tick += (_, _) =>
        {
            if (_resendSeconds <= 0)
            {
                _resendTimer.Stop();
                return;
            }
            _resendSeconds--;
            OnPropertyChanged(nameof(ResendText));
            OnPropertyChanged(nameof(CanResend));
            if (_resendSeconds <= 0) _resendTimer.Stop();
        };

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastText = "";
        };

        _deleteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _deleteTimer.Tick += (_, _) =>
        {
            if (DeleteCountdown <= 0)
            {
                _deleteTimer.Stop();
                return;
            }
            DeleteCountdown--;
            if (DeleteCountdown <= 0) _deleteTimer.Stop();
        };

        _notificationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _notificationTimer.Tick += (_, _) =>
        {
            _notificationTimer.Stop();
            NotificationVisible = false;
        };

        ThemeManager.Apply(_session.Theme);
        _serverUrl = _session.Server;
        _draftTheme = _session.Theme;
        _draftBanner = _session.Banner;
        _draftAvatar = _session.AvatarId;
        _draftName = Profile.Name;
        _draftBio = Profile.Bio;
    }

    // ---------- общие события ----------

    public event Action? MessageAdded;
    public event Action<AuthMode>? AuthModeChanged;

    public Profile Profile { get; }
    public ObservableCollection<Chat> Chats { get; }
    public ObservableCollection<Chat> VisibleChats { get; }
    public ObservableCollection<Contact> Contacts { get; }
    public ObservableCollection<Contact> ContactResults { get; }

    // ---------- запуск ----------

    public async Task InitializeAsync()
    {
        IsBooting = true;
        try
        {
            if (!_session.HasToken)
            {
                SetMode(AuthMode.Login);
                return;
            }

            var me = await _api.MeAsync();
            if (me.Ok && me.User != null)
            {
                ApplyProfile(me.User);
                await EnterAppAsync();
            }
            else if (me.Unauthorized)
            {
                ClearToken();
                SetMode(AuthMode.Login);
                AuthInfo = "Сессия истекла. Войдите заново.";
            }
            else
            {
                ServerUrl = _api.Server;
                SetMode(AuthMode.Offline);
                AuthError = ErrorText(me);
            }
        }
        finally
        {
            IsBooting = false;
        }
    }

    private async Task EnterAppAsync()
    {
        IsAuthenticated = true;
        EnsureLobby();
        ConnectSocket();
        await SyncRosterAsync();
        SelectedChat = _lobby;
        RefreshList();
        if (_lobby != null) MarkRead(_lobby);
    }

    private void ConnectSocket()
    {
        if (string.IsNullOrWhiteSpace(_api.Token) || string.IsNullOrWhiteSpace(_session.DeviceId))
            return;

        _socket = new OnyxSocket(_api.Server, _api.Token, _session.DeviceId, Profile.Name, Profile.AvatarId);
        _socket.FrameReceived += frame => Dispatch(() => HandleFrame(frame));
        _socket.ConnectionChanged += (online, state) => Dispatch(() =>
        {
            IsOnline = online;
            ConnectionText = online
                ? "В сети"
                : state == "connecting" ? "Подключение…" : "Нет сети";
        });
        _socket.Fatal += reason => Dispatch(() => _ = HandleFatalAsync(reason));
        _socket.Start();
    }

    private async Task HandleFatalAsync(string reason)
    {
        await StopSocketAsync();
        IsAuthenticated = false;
        ClearToken();
        SetMode(AuthMode.Login);
        AuthError = reason == "banned"
            ? "Доступ заблокирован администратором."
            : "Сессия истекла. Войдите заново.";
    }

    private async Task SyncRosterAsync()
    {
        var roster = await _api.RosterAsync();
        if (roster.Ok) ApplyRoster(roster.Data);
    }

    // ---------- авторизация ----------

    public AuthMode Mode
    {
        get => _mode;
        private set
        {
            if (!Set(ref _mode, value)) return;
            OnPropertyChanged(nameof(IsLogin));
            OnPropertyChanged(nameof(IsTwoFactor));
            OnPropertyChanged(nameof(IsRegister));
            OnPropertyChanged(nameof(IsConfirm));
            OnPropertyChanged(nameof(IsOnboarding));
            OnPropertyChanged(nameof(IsForgot));
            OnPropertyChanged(nameof(IsReset));
            OnPropertyChanged(nameof(IsOffline));
            OnPropertyChanged(nameof(AuthSubmitText));
            OnPropertyChanged(nameof(CanResend));
            OnPropertyChanged(nameof(ResendText));
            AuthModeChanged?.Invoke(value);
        }
    }

    public bool IsLogin => Mode == AuthMode.Login;
    public bool IsTwoFactor => Mode == AuthMode.TwoFactor;
    public bool IsRegister => Mode == AuthMode.Register;
    public bool IsConfirm => Mode == AuthMode.Confirm;
    public bool IsOnboarding => Mode == AuthMode.Onboarding;
    public bool IsForgot => Mode == AuthMode.Forgot;
    public bool IsReset => Mode == AuthMode.Reset;
    public bool IsOffline => Mode == AuthMode.Offline;

    public string AuthSubmitText => Mode switch
    {
        AuthMode.TwoFactor => "Подтвердить вход",
        AuthMode.Register => "Создать аккаунт",
        AuthMode.Confirm => "Подтвердить",
        AuthMode.Onboarding => "Готово — в OnyxChat",
        AuthMode.Forgot => "Отправить код",
        AuthMode.Reset => "Сменить пароль",
        AuthMode.Offline => "Подключиться",
        _ => "Войти",
    };

    public bool IsBooting
    {
        get => _booting;
        set
        {
            if (Set(ref _booting, value)) OnPropertyChanged(nameof(AuthOpen));
        }
    }

    public bool IsAuthenticated
    {
        get => _authenticated;
        private set
        {
            if (Set(ref _authenticated, value)) OnPropertyChanged(nameof(AuthOpen));
        }
    }

    public bool AuthOpen => !IsAuthenticated && !IsBooting;

    public string Email
    {
        get => _email;
        set => Set(ref _email, value);
    }

    public string Password
    {
        get => _password;
        set => Set(ref _password, value);
    }

    public string Password2
    {
        get => _password2;
        set => Set(ref _password2, value);
    }

    public string Nickname
    {
        get => _nickname;
        set => Set(ref _nickname, value);
    }

    public string Code
    {
        get => _code;
        set => Set(ref _code, value);
    }

    // ---------- двухфакторная защита ----------

    public bool TwoFactorEnabled
    {
        get => _twoFactorEnabled;
        private set
        {
            if (!Set(ref _twoFactorEnabled, value)) return;
            OnPropertyChanged(nameof(IsTwoFactorOn));
            OnPropertyChanged(nameof(IsTwoFactorOff));
            OnPropertyChanged(nameof(TwoFactorStatusText));
        }
    }

    public bool IsTwoFactorOn => TwoFactorEnabled;
    public bool IsTwoFactorOff => !TwoFactorEnabled;
    public string TwoFactorStatusText => TwoFactorEnabled ? "Включена" : "Отключена";

    public bool TwoFactorSetupOpen
    {
        get => _twoFactorSetupOpen;
        private set => Set(ref _twoFactorSetupOpen, value);
    }

    public bool TwoFactorBusy
    {
        get => _twoFactorBusy;
        set
        {
            if (Set(ref _twoFactorBusy, value)) OnPropertyChanged(nameof(IsTwoFactorIdle));
        }
    }

    public bool IsTwoFactorIdle => !TwoFactorBusy;

    public string TwoFactorSecret
    {
        get => _twoFactorSecret;
        private set => Set(ref _twoFactorSecret, value);
    }

    public string TwoFactorUri
    {
        get => _twoFactorUri;
        private set => Set(ref _twoFactorUri, value);
    }

    public string TwoFactorCode
    {
        get => _twoFactorCode;
        set => Set(ref _twoFactorCode, value);
    }

    public string TwoFactorPassword
    {
        get => _twoFactorPassword;
        set => Set(ref _twoFactorPassword, value);
    }

    public string TwoFactorRecovery
    {
        get => _twoFactorRecovery;
        private set
        {
            if (Set(ref _twoFactorRecovery, value)) OnPropertyChanged(nameof(HasTwoFactorRecovery));
        }
    }

    public bool HasTwoFactorRecovery => !string.IsNullOrWhiteSpace(TwoFactorRecovery);

    public string TwoFactorError
    {
        get => _twoFactorError;
        private set
        {
            if (Set(ref _twoFactorError, value)) OnPropertyChanged(nameof(HasTwoFactorError));
        }
    }

    public bool HasTwoFactorError => !string.IsNullOrWhiteSpace(TwoFactorError);

    public string TwoFactorInfo
    {
        get => _twoFactorInfo;
        private set
        {
            if (Set(ref _twoFactorInfo, value)) OnPropertyChanged(nameof(HasTwoFactorInfo));
        }
    }

    public bool HasTwoFactorInfo => !string.IsNullOrWhiteSpace(TwoFactorInfo);

    public bool AuthBusy
    {
        get => _authBusy;
        set
        {
            if (Set(ref _authBusy, value))
            {
                OnPropertyChanged(nameof(CanResend));
                OnPropertyChanged(nameof(IsAuthIdle));
            }
        }
    }

    public bool IsAuthIdle => !AuthBusy;

    public string AuthError
    {
        get => _authError;
        set
        {
            if (Set(ref _authError, value)) OnPropertyChanged(nameof(HasAuthError));
        }
    }

    public bool HasAuthError => !string.IsNullOrWhiteSpace(AuthError);

    public string AuthInfo
    {
        get => _authInfo;
        set
        {
            if (Set(ref _authInfo, value)) OnPropertyChanged(nameof(HasAuthInfo));
        }
    }

    public bool HasAuthInfo => !string.IsNullOrWhiteSpace(AuthInfo);

    public string ServerUrl
    {
        get => _serverUrl;
        set
        {
            if (Set(ref _serverUrl, value)) OnPropertyChanged(nameof(ServerHost));
        }
    }

    public string ServerHost
    {
        get
        {
            try { return new Uri(_api.Server).Host; }
            catch { return _api.Server; }
        }
    }

    public bool CanResend => Mode == AuthMode.Confirm && _resendSeconds <= 0 && !AuthBusy;

    public string ResendText => _resendSeconds > 0
        ? $"Отправить снова через {_resendSeconds} с"
        : "Отправить код ещё раз";

    public void SwitchMode(string mode)
    {
        if (!Enum.TryParse<AuthMode>(mode, true, out var parsed)) return;
        if (parsed == AuthMode.Login) _twoFactorTicket = "";
        Code = "";
        AuthError = "";
        AuthInfo = "";
        SetMode(parsed);
        if (parsed == AuthMode.Register && string.IsNullOrWhiteSpace(Nickname))
        {
            var local = Email.Split('@').FirstOrDefault() ?? "";
            Nickname = local.Length > 0 ? local : "";
        }
    }

    private void SetMode(AuthMode mode)
    {
        Mode = mode;
    }

    public async Task SubmitAuthAsync()
    {
        if (AuthBusy) return;
        AuthError = "";
        AuthInfo = "";

        switch (Mode)
        {
            case AuthMode.Login: await DoLoginAsync(); break;
            case AuthMode.TwoFactor: await DoTwoFactorAsync(); break;
            case AuthMode.Register: await DoRegisterAsync(); break;
            case AuthMode.Confirm: await DoConfirmAsync(); break;
            case AuthMode.Forgot: await DoForgotAsync(); break;
            case AuthMode.Reset: await DoResetAsync(); break;
            case AuthMode.Offline: await DoOfflineAsync(); break;
        }
    }

    private async Task DoLoginAsync()
    {
        _pendingOnboarding = false;
        var email = Email.Trim();
        if (!EmailRx.IsMatch(email)) { AuthError = "Проверьте адрес почты."; return; }
        if (Password.Length == 0) { AuthError = "Введите пароль."; return; }

        await RunAuthAsync(async () =>
        {
            var result = await _api.LoginAsync(email, Password);
            if (result.Ok && result.TwoFactorRequired)
            {
                _twoFactorTicket = result.Ticket;
                Code = "";
                SetMode(AuthMode.TwoFactor);
                AuthInfo = "Введите код из приложения-аутентификатора или код восстановления.";
                return;
            }
            if (result.Ok && result.User != null)
            {
                await CompleteAuthAsync(result);
                return;
            }
            if (result.Error == "email_not_verified")
            {
                SetMode(AuthMode.Confirm);
                AuthInfo = "Почта ещё не подтверждена. Введите код из письма.";
                return;
            }
            AuthError = ErrorText(result);
        });
    }

    private async Task DoTwoFactorAsync()
    {
        var code = Code.Trim().Replace(" ", "");
        if (code.Length < 6) { AuthError = "Введите код из приложения."; return; }
        if (string.IsNullOrWhiteSpace(_twoFactorTicket))
        {
            SetMode(AuthMode.Login);
            AuthError = "Подтверждение входа истекло. Войдите заново.";
            return;
        }

        await RunAuthAsync(async () =>
        {
            var result = await _api.LoginTwoFactorAsync(_twoFactorTicket, code);
            if (result.Ok && result.User != null)
            {
                _twoFactorTicket = "";
                await CompleteAuthAsync(result);
                return;
            }
            if (result.Error == "two_factor_expired" || result.Error == "too_many_attempts")
            {
                _twoFactorTicket = "";
                SetMode(AuthMode.Login);
                Code = "";
                AuthError = ErrorText(result);
                return;
            }
            AuthError = ErrorText(result);
        });
    }

    private async Task DoRegisterAsync()
    {
        var email = Email.Trim();
        var nickname = Nickname.Trim();
        if (nickname.Length == 0) { AuthError = "Введите имя — его увидят другие."; return; }
        if (nickname.Length > 24) { AuthError = "Имя длиннее 24 символов."; return; }
        if (!EmailRx.IsMatch(email)) { AuthError = "Проверьте адрес почты."; return; }
        if (Password.Length < 8) { AuthError = "Пароль короче 8 символов."; return; }
        if (!Regex.IsMatch(Password, @"\p{L}") || !Regex.IsMatch(Password, @"\d"))
        {
            AuthError = "В пароле нужны буквы и цифры.";
            return;
        }
        if (Password != Password2) { AuthError = "Пароли не совпадают."; return; }

        await RunAuthAsync(async () =>
        {
            var result = await _api.RegisterAsync(email, Password, nickname);
            if (!result.Ok)
            {
                AuthError = ErrorText(result);
                return;
            }
            SetMode(AuthMode.Confirm);
            _pendingOnboarding = true;
            StartResendCooldown(result.RetryAfter > 0 ? result.RetryAfter : 60);
            AuthInfo = $"Код отправлен на {email}. Проверьте почту.";
            if (!string.IsNullOrWhiteSpace(result.DevCode))
                AuthInfo += $"\nКод для теста: {result.DevCode}";
        });
    }

    private async Task DoConfirmAsync()
    {
        var email = Email.Trim();
        var code = Digits(Code);
        if (code.Length != 6) { AuthError = "Введите шесть цифр из письма."; return; }

        await RunAuthAsync(async () =>
        {
            var result = await _api.ConfirmAsync(email, code);
            if (result.Ok && result.User != null)
            {
                if (_pendingOnboarding)
                {
                    AdoptAuth(result);
                    _pendingOnboarding = false;
                    SettingsError = "";
                    SettingsInfo = "";
                    SetMode(AuthMode.Onboarding);
                    return;
                }
                await CompleteAuthAsync(result);
                return;
            }
            AuthError = ErrorText(result);
        });
    }

    private async Task DoForgotAsync()
    {
        _pendingOnboarding = false;
        var email = Email.Trim();
        if (!EmailRx.IsMatch(email)) { AuthError = "Проверьте адрес почты."; return; }

        await RunAuthAsync(async () =>
        {
            var result = await _api.RequestCodeAsync(email);
            if (!result.Ok) { AuthError = ErrorText(result); return; }
            SetMode(AuthMode.Reset);
            StartResendCooldown(result.RetryAfter > 0 ? result.RetryAfter : 60);
            AuthInfo = $"Если почта зарегистрирована, код уже в пути: {email}.";
            if (!string.IsNullOrWhiteSpace(result.DevCode))
                AuthInfo += $"\nКод для теста: {result.DevCode}";
        });
    }

    private async Task DoResetAsync()
    {
        var email = Email.Trim();
        var code = Digits(Code);
        if (code.Length != 6) { AuthError = "Введите шесть цифр из письма."; return; }
        if (Password.Length < 8) { AuthError = "Пароль короче 8 символов."; return; }
        if (!Regex.IsMatch(Password, @"\p{L}") || !Regex.IsMatch(Password, @"\d"))
        {
            AuthError = "В пароле нужны буквы и цифры.";
            return;
        }

        await RunAuthAsync(async () =>
        {
            var result = await _api.ResetPasswordAsync(email, code, Password);
            if (result.Ok && result.User != null)
            {
                await CompleteAuthAsync(result);
                return;
            }
            AuthError = ErrorText(result);
        });
    }

    private async Task DoOfflineAsync()
    {
        var url = SessionStore.NormalizeServer(ServerUrl);
        _api.SetServer(url);
        _session.Server = url;
        ServerUrl = url;
        OnPropertyChanged(nameof(ServerHost));
        SessionStore.Save(_session);

        await RunAuthAsync(async () =>
        {
            if (!_session.HasToken)
            {
                SetMode(AuthMode.Login);
                AuthInfo = $"Сервер: {url}";
                return;
            }
            var me = await _api.MeAsync();
            if (me.Ok && me.User != null)
            {
                ApplyProfile(me.User);
                await EnterAppAsync();
                return;
            }
            if (me.Unauthorized)
            {
                ClearToken();
                SetMode(AuthMode.Login);
                AuthInfo = "Нужно войти заново.";
                return;
            }
            AuthError = ErrorText(me);
        });
    }

    public async Task ResendAsync()
    {
        if (!CanResend) return;
        AuthError = "";
        AuthInfo = "";
        await RunAuthAsync(async () =>
        {
            var result = Mode == AuthMode.Confirm
                ? await _api.ResendAsync(Email.Trim())
                : await _api.RequestCodeAsync(Email.Trim());

            if (!result.Ok)
            {
                if (result.Error == "already_verified")
                {
                    SetMode(AuthMode.Login);
                    AuthInfo = "Почта уже подтверждена. Войдите.";
                    return;
                }
                AuthError = ErrorText(result);
                return;
            }

            StartResendCooldown(result.RetryAfter > 0 ? result.RetryAfter : 60);
            AuthInfo = "Код отправлен ещё раз. Проверьте почту.";
            if (!string.IsNullOrWhiteSpace(result.DevCode))
                AuthInfo += $"\nКод для теста: {result.DevCode}";
        });
    }

    private void StartResendCooldown(int seconds)
    {
        _resendSeconds = Math.Max(1, seconds);
        _resendTimer.Start();
        OnPropertyChanged(nameof(ResendText));
        OnPropertyChanged(nameof(CanResend));
    }

    private async Task RunAuthAsync(Func<Task> action)
    {
        AuthBusy = true;
        try
        {
            await action();
        }
        catch (Exception)
        {
            AuthError = "Что-то пошло не так. Попробуйте ещё раз.";
        }
        finally
        {
            AuthBusy = false;
        }
    }

    /// <summary>Запоминает токен и профиль, но не входит в приложение.</summary>
    private void AdoptAuth(ApiResult result)
    {
        var user = result.User!;
        if (string.IsNullOrWhiteSpace(user.Token)) user.Token = _api.Token;
        _api.Token = user.Token;
        _session.Token = user.Token;
        _session.DeviceId = string.IsNullOrWhiteSpace(user.DeviceId) ? _session.DeviceId : user.DeviceId;
        ApplyProfile(user);
        SaveSession();

        Password = "";
        Password2 = "";
        Code = "";
        AuthError = "";
        AuthInfo = "";
    }

    private async Task CompleteAuthAsync(ApiResult result)
    {
        AdoptAuth(result);
        _pendingOnboarding = false;
        await EnterAppAsync();
    }

    private void ApplyProfile(UserPayload user)
    {
        Profile.Id = user.Id;
        Profile.Name = string.IsNullOrWhiteSpace(user.Nickname) ? user.DisplayName : user.Nickname;
        Profile.Email = user.Email;
        Profile.Theme = string.IsNullOrWhiteSpace(user.Theme) ? "onyx" : user.Theme;
        Profile.Banner = string.IsNullOrWhiteSpace(user.Banner) ? "amber" : user.Banner;
        Profile.AvatarId = string.IsNullOrWhiteSpace(user.AvatarId) ? "steel" : user.AvatarId;
        Profile.AvatarUrl = _api.Absolute(user.AvatarUrl);
        Profile.BannerUrl = _api.Absolute(user.BannerUrl);
        Profile.ChatBackground = user.ChatBackground ?? "";
        Profile.ChatBackgroundUrl = _api.Absolute(user.ChatBackgroundUrl);
        Profile.Bio = user.Bio;
        TwoFactorEnabled = user.TwoFactorEnabled;

        if (!string.IsNullOrWhiteSpace(user.Token)) _session.Token = user.Token;
        _session.UserId = user.Id;
        _session.Email = user.Email;
        _session.Nickname = Profile.Name;
        _session.Theme = Profile.Theme;
        _session.Banner = Profile.Banner;
        _session.ChatBackground = Profile.ChatBackground;
        _session.AvatarId = Profile.AvatarId;
        _session.Bio = Profile.Bio;

        _draftName = Profile.Name;
        _draftBio = Profile.Bio;
        _draftAvatar = Profile.AvatarId;
        _draftTheme = Profile.Theme;
        _draftBanner = Profile.Banner;
        _draftAvatarUrl = Profile.AvatarUrl;
        _draftBannerUrl = Profile.BannerUrl;
        _draftChatBackground = Profile.ChatBackground;
        _draftChatBackgroundUrl = Profile.ChatBackgroundUrl;
        OnPropertyChanged(nameof(DraftName));        OnPropertyChanged(nameof(DraftBio));
        OnPropertyChanged(nameof(DraftAvatar));
        OnPropertyChanged(nameof(DraftTheme));
        OnPropertyChanged(nameof(DraftBanner));
        OnPropertyChanged(nameof(DraftAvatarUrl));
        OnPropertyChanged(nameof(DraftBannerUrl));
        OnPropertyChanged(nameof(DraftChatBackground));
        OnPropertyChanged(nameof(DraftChatBackgroundUrl));
        OnPropertyChanged(nameof(HasDraftAvatarPhoto));
        OnPropertyChanged(nameof(HasDraftBannerPhoto));
        OnPropertyChanged(nameof(HasDraftChatBackgroundPhoto));
        NotifyChatBackgroundView();
        OnPropertyChanged(nameof(DraftInitials));

        ThemeManager.Apply(Profile.Theme);
        SaveSession();
    }

    private void ClearToken()
    {
        _session.Token = "";
        _api.Token = "";
        SessionStore.ClearToken();
        SessionStore.Save(_session);
    }

    private void SaveSession()
    {
        _session.Server = _api.Server;
        _session.Nickname = Profile.Name;
        _session.Theme = Profile.Theme;
        _session.Banner = Profile.Banner;
        _session.ChatBackground = Profile.ChatBackground;
        _session.AvatarId = Profile.AvatarId;
        _session.Bio = Profile.Bio;
        _session.Email = Profile.Email;
        SessionStore.Save(_session);
    }

    private static string Digits(string? value)
        => new((value ?? "").Where(char.IsDigit).Take(6).ToArray());

    // ---------- приложение ----------

    public Chat? SelectedChat
    {
        get => _selectedChat;
        set
        {
            if (!Set(ref _selectedChat, value)) return;
            OnPropertyChanged(nameof(HasChat));
            OnPropertyChanged(nameof(ShowEmptyState));
            if (value == null) return;

            RefreshEmptyChatHint();
            MarkRead(value);
            if (!value.IsLobby && value.Messages.Count == 0 && _socket is { IsOnline: true })
                _ = SafeSend(s => s.RequestHistoryAsync(value.PeerId));
        }
    }

    public bool HasChat => SelectedChat != null;
    public bool ShowEmptyState => SelectedChat == null;

    public string NewText
    {
        get => _newText;
        set
        {
            if (!Set(ref _newText, value)) return;
            SendTypingSignal();
        }
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (Set(ref _searchQuery, value)) RefreshList();
        }
    }

    public string Filter
    {
        get => _filter;
        set
        {
            if (Set(ref _filter, value)) RefreshList();
        }
    }

    public string Page
    {
        get => _page;
        set
        {
            if (!Set(ref _page, value)) return;
            OnPropertyChanged(nameof(IsChatsPage));
            OnPropertyChanged(nameof(IsContactsPage));
            OnPropertyChanged(nameof(IsCallsPage));
        }
    }

    public bool IsChatsPage => Page == "chats";
    public bool IsContactsPage => Page == "contacts";
    public bool IsCallsPage => Page == "calls";

    public bool InfoOpen
    {
        get => _infoOpen;
        set => Set(ref _infoOpen, value);
    }

    public bool SettingsOpen
    {
        get => _settingsOpen;
        set
        {
            if (Set(ref _settingsOpen, value)) NotifyChatBackgroundView();
        }
    }

    /// <summary>Фон чата, который видно сейчас: в настройках — черновик, иначе профиль.</summary>
    public string ChatBackgroundView => SettingsOpen ? DraftChatBackground : Profile.ChatBackground;

    public string ChatBackgroundUrlView => SettingsOpen ? DraftChatBackgroundUrl : Profile.ChatBackgroundUrl;

    private void NotifyChatBackgroundView()
    {
        OnPropertyChanged(nameof(ChatBackgroundView));
        OnPropertyChanged(nameof(ChatBackgroundUrlView));
    }

    /// <summary>Перерисовать фон после смены темы (цвета кистей зависят от палитры).</summary>
    public void RefreshChatBackgroundVisual()
    {
        NotifyChatBackgroundView();
        OnPropertyChanged(nameof(DraftThemeName));
    }

    public bool IsOnline
    {
        get => _online;
        set => Set(ref _online, value);
    }

    public string ConnectionText
    {
        get => _connectionText;
        set => Set(ref _connectionText, value);
    }

    public string ToastText
    {
        get => _toastText;
        set
        {
            if (Set(ref _toastText, value)) OnPropertyChanged(nameof(HasToast));
        }
    }

    public bool HasToast => !string.IsNullOrWhiteSpace(ToastText);

    public string NoticeText
    {
        get => _noticeText;
        set
        {
            if (Set(ref _noticeText, value)) OnPropertyChanged(nameof(HasNotice));
        }
    }

    public bool HasNotice => !string.IsNullOrWhiteSpace(NoticeText);

    public void DismissNotice() => NoticeText = "";

    public void Toast(string text)
    {
        ToastText = text;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    // ---------- уведомления ----------

    public bool NotificationsEnabled
    {
        get => _session.NotificationsEnabled;
        set
        {
            if (_session.NotificationsEnabled == value) return;
            _session.NotificationsEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NotificationsButtonText));
            SessionStore.Save(_session);
        }
    }

    public bool SoundEnabled
    {
        get => _session.SoundEnabled;
        set
        {
            if (_session.SoundEnabled == value) return;
            _session.SoundEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SoundButtonText));
            SessionStore.Save(_session);
        }
    }

    public string NotificationsButtonText => NotificationsEnabled ? "Включены" : "Выключены";
    public string SoundButtonText => SoundEnabled ? "Включён" : "Выключен";

    public bool NotificationVisible
    {
        get => _notificationVisible;
        set => Set(ref _notificationVisible, value);
    }

    public string NotificationName
    {
        get => _notificationName;
        set
        {
            if (Set(ref _notificationName, value)) OnPropertyChanged(nameof(NotificationInitials));
        }
    }

    public string NotificationText
    {
        get => _notificationText;
        set => Set(ref _notificationText, value);
    }

    public string NotificationAvatarKey
    {
        get => _notificationAvatar;
        set => Set(ref _notificationAvatar, value);
    }

    public string NotificationAvatarUrl
    {
        get => _notificationAvatarUrl;
        set => Set(ref _notificationAvatarUrl, value);
    }

    public string NotificationInitials => Profile.InitialsOf(NotificationName);

    /// <summary>Активно ли окно приложения (нужно, чтобы не дублировать уведомление).</summary>
    public bool WindowActive
    {
        get => _windowActive;
        set => _windowActive = value;
    }

    public string EmptyChatHint
    {
        get => _emptyChatHint;
        set => Set(ref _emptyChatHint, value);
    }

    public bool IsDeleteFeedbackEmpty => string.IsNullOrWhiteSpace(DeleteFeedback);

    public void DismissNotification()
    {
        _notificationTimer.Stop();
        NotificationVisible = false;
    }

    public void OpenNotification()
    {
        if (_notificationChat != null) SelectedChat = _notificationChat;
        DismissNotification();
    }

    /// <summary>Показ уведомления для проверки интерфейса (автоматизация).</summary>
    public void PreviewNotification(string name, string text)
    {
        NotificationName = string.IsNullOrWhiteSpace(name) ? "OnyxChat" : name;
        NotificationText = string.IsNullOrWhiteSpace(text) ? "Проверка уведомления." : text;
        NotificationAvatarKey = "amber";
        NotificationAvatarUrl = "";
        _notificationChat = SelectedChat;
        NotificationVisible = true;
        _notificationTimer.Stop();
        _notificationTimer.Start();
        if (SoundEnabled) NotificationSoundRequested?.Invoke();
        MessageNotificationRaised?.Invoke();
    }

    private void RaiseMessageNotification(Chat chat, Message message)
    {        if (!NotificationsEnabled) return;
        if (WindowActive && SelectedChat == chat) return;

        var name = chat.IsLobby
            ? (string.IsNullOrWhiteSpace(message.Author) ? chat.Title : message.Author)
            : chat.Title;

        NotificationName = name;
        NotificationText = PreviewOf(message);
        NotificationAvatarKey = chat.IsLobby ? "steel" : chat.AvatarKey;
        NotificationAvatarUrl = chat.IsLobby ? "" : chat.AvatarUrl;
        _notificationChat = chat;
        NotificationVisible = true;

        _notificationTimer.Stop();
        _notificationTimer.Start();

        if (SoundEnabled) NotificationSoundRequested?.Invoke();
        if (!WindowActive) MessageNotificationRaised?.Invoke();
    }

    private static string PreviewOf(Message message)
    {
        if (message.HasImage) return "Фотография";
        if (message.HasAudio) return "Голосовое сообщение";
        var text = (message.Text ?? "").Trim();
        return text.Length > 120 ? text[..120] + "…" : text;
    }

    private static readonly string[] EmptyChatHints =
    {
        "Напишите первым — начните разговор.",
        "Напишите первым — начните разговор.",
        "Напишите первым — начните разговор.",
        "Тут тихо, как в UltraChat до переезда.",
    };

    private void RefreshEmptyChatHint()
    {
        var index = Random.Shared.Next(EmptyChatHints.Length);
        EmptyChatHint = EmptyChatHints[index];
    }

    // ---------- чаты и сообщения ----------

    private void EnsureLobby()
    {
        if (_lobby != null) return;
        _lobby = new Chat
        {
            Id = "lobby",
            IsLobby = true,
            Title = "Общий чат",
            Subtitle = "Общий чат",
            AvatarKey = "onyx",
            Banner = "amber",
            Pinned = true,
        };
        Chats.Insert(0, _lobby);
    }

    private Chat GetPeerChat(string peerId, string? title = null, string? avatar = null)
    {
        var chat = Chats.FirstOrDefault(c => c.PeerId == peerId);
        if (chat != null)
        {
            if (!string.IsNullOrWhiteSpace(title)) chat.Title = title;
            if (!string.IsNullOrWhiteSpace(avatar)) chat.AvatarKey = avatar;
            return chat;
        }

        chat = new Chat
        {
            Id = peerId,
            PeerId = peerId,
            Title = string.IsNullOrWhiteSpace(title) ? "Без имени" : title,
            AvatarKey = string.IsNullOrWhiteSpace(avatar) ? "steel" : avatar,
            Subtitle = "не в сети",
        };
        Chats.Add(chat);
        return chat;
    }

    private void ApplyRoster(JsonElement root)
    {
        if (!root.TryGetProperty("users", out var users) || users.ValueKind != JsonValueKind.Array)
            return;

        _directory.Clear();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var onlineCount = 0;

        foreach (var user in users.EnumerateArray())
        {
            var id = Str(user, "id");
            if (id.Length == 0 || id == Profile.Id) continue;

            var display = Str(user, "displayName");
            if (display.Length == 0) display = Str(user, "nickname");
            if (display.Length == 0) display = "Без имени";

            var username = Str(user, "username");
            if (username.Length == 0) username = Str(user, "nickname");

            var avatar = Str(user, "avatar");
            if (avatar.Length == 0) avatar = "steel";
            var banner = Str(user, "banner");
            if (banner.Length == 0) banner = "amber";

            var isOnline = Bool(user, "online");
            if (isOnline) onlineCount++;

            var avatarUrl = _api.Absolute(Str(user, "avatarUrl"));
            var bannerUrl = _api.Absolute(Str(user, "bannerUrl"));
            var bio = Str(user, "bio");

            _directory.Add(new Contact
            {
                PeerId = id,
                Name = display,
                Username = username,
                AvatarKey = avatar,
                AvatarUrl = avatarUrl,
                Bio = bio,
                IsOnline = isOnline,
                Subtitle = isOnline ? "онлайн" : "не в сети",
            });
            seen.Add(id);

            // Чат заводим только для контактов и уже начатых переписок,
            // иначе в списке снова окажутся все пользователи сервера.
            var existing = Chats.FirstOrDefault(c => c.PeerId == id);
            var isContact = _session.Contacts.Contains(id);
            if (isContact || (existing != null && existing.Messages.Count > 0))
            {
                var chat = GetPeerChat(id, display, avatar);
                chat.Banner = banner;
                chat.BannerUrl = bannerUrl;
                chat.Bio = bio;
                chat.IsOnline = isOnline;
                chat.Subtitle = isOnline ? "онлайн" : "не в сети";
                chat.AvatarUrl = avatarUrl;
            }
        }

        foreach (var chat in Chats.Where(c => !c.IsLobby && c.PeerId != null).ToList())
        {
            var pid = chat.PeerId ?? "";
            var alive = seen.Contains(pid) && (_session.Contacts.Contains(pid) || chat.Messages.Count > 0);
            if (!alive && chat.Messages.Count == 0) Chats.Remove(chat);
        }

        _lobby?.Members.Clear();
        foreach (var entry in _directory.OrderByDescending(c => c.IsOnline)
                     .ThenBy(c => c.Name, StringComparer.CurrentCulture))
        {
            _lobby?.Members.Add(new Member
            {
                Id = entry.PeerId,
                Name = entry.Name,
                AvatarKey = entry.AvatarKey,
                IsOnline = entry.IsOnline,
                Bio = entry.Bio,
            });
        }

        if (_lobby != null) _lobby.Subtitle = onlineCount == 0 ? "Общий чат" : $"{onlineCount} онлайн";
        RebuildContacts();
        RefreshList();
    }

    private void ApplyHistory(JsonElement frame)
    {
        var peer = Str(frame, "peer");
        var chat = peer == "lobby" ? _lobby : Chats.FirstOrDefault(c => c.PeerId == peer);
        if (chat == null) return;
        if (!frame.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array)
            return;

        chat.Messages.Clear();
        foreach (var item in messages.EnumerateArray())
            chat.Messages.Add(ToMessage(item, chat));

        UpdatePreview(chat);
        var last = chat.Messages.LastOrDefault();
        if (last != null) chat.LastTs = last.Ts;

        var key = chat.IsLobby ? "lobby" : peer;
        var lastRead = _session.LastRead.TryGetValue(key, out var value) ? value : 0;
        chat.Unread = chat.Messages.Count(m => !m.IsOwn && m.Ts > lastRead);

        if (chat == SelectedChat) MarkRead(chat);
        MessageAdded?.Invoke();
    }

    private Message ToMessage(JsonElement frame, Chat chat)
    {
        var from = Str(frame, "from");
        var own = from == Profile.Id;
        var ts = Long(frame, "ts");
        var time = ts > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(ts).LocalDateTime
            : DateTime.Now;

        var authorAvatar = own
            ? Profile.AvatarId
            : Chats.FirstOrDefault(c => c.PeerId == from)?.AvatarKey ?? chat.AvatarKey;

        return new Message
        {
            Id = Str(frame, "id"),
            Text = Str(frame, "text"),
            IsOwn = own,
            Ts = ts > 0 ? ts : DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            Time = time,
            Author = Str(frame, "sender"),
            AuthorAvatar = authorAvatar,
            Kind = Str(frame, "kind") switch
            {
                "image" => "image",
                "audio" => "audio",
                _ => "text",
            },
            ImageUrl = _api.Absolute(Str(frame, "image")),
            AudioUrl = _api.Absolute(Str(frame, "audio")),
            AudioDuration = Dbl(frame, "duration"),
            Delivered = true,
            Read = Long(frame, "readAt") > 0,
        };
    }

    private void HandleChat(JsonElement frame)
    {
        var from = Str(frame, "from");
        var own = from == Profile.Id;
        var to = frame.TryGetProperty("to", out var toElement) && toElement.ValueKind == JsonValueKind.String
            ? toElement.GetString()
            : null;

        Chat chat;
        if (string.IsNullOrEmpty(to)) chat = _lobby!;
        else if (own) chat = GetPeerChat(to);
        else chat = GetPeerChat(from, Str(frame, "sender"));

        var id = Str(frame, "id");
        if (chat.Messages.Any(m => m.Id == id)) return;

        var message = ToMessage(frame, chat);
        chat.Messages.Add(message);
        chat.LastTs = message.Ts;
        UpdatePreview(chat);
        MoveChatUp(chat);

        if (!own)
        {
            if (SelectedChat == chat) MarkRead(chat);
            else chat.Unread++;
            RaiseMessageNotification(chat, message);
        }

        MessageAdded?.Invoke();
    }

    private void HandleAck(JsonElement frame)
    {
        var id = Str(frame, "id");
        if (id.Length == 0) return;
        foreach (var chat in Chats)
        {
            var message = chat.Messages.FirstOrDefault(m => m.Id == id);
            if (message == null) continue;
            message.Delivered = true;
            return;
        }
    }

    private void HandleRead(JsonElement frame)
    {
        var peer = Str(frame, "peer");
        var upTo = Long(frame, "upTo");
        var chat = Chats.FirstOrDefault(c => c.PeerId == peer);
        if (chat == null) return;
        foreach (var message in chat.Messages)
            if (message.IsOwn && message.Ts <= upTo) message.Read = true;
    }

    private void HandleTyping(JsonElement frame)
    {
        var from = Str(frame, "from");
        var to = Str(frame, "to");
        if (to != Profile.Id || from.Length == 0) return;

        var chat = GetPeerChat(from);
        chat.TypingText = "печатает";
        if (_typingTimers.TryGetValue(chat.Id, out var old)) old.Cancel();
        var cts = new CancellationTokenSource();
        _typingTimers[chat.Id] = cts;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(4000, cts.Token);
                Dispatch(() => chat.TypingText = "");
            }
            catch
            {
                // отменено — ничего не делаем
            }
        });
    }

    private void HandleSocketError(JsonElement frame)
    {
        var code = Str(frame, "code");
        var message = Str(frame, "message");
        if (code is "unauthorized" or "device_mismatch")
        {
            _ = HandleFatalAsync("auth");
            return;
        }
        if (code == "banned")
        {
            _ = HandleFatalAsync("banned");
            return;
        }
        Toast(string.IsNullOrWhiteSpace(message) ? "Сервер вернул ошибку" : message);
    }

    private void HandleFrame(JsonElement frame)
    {
        var type = Str(frame, "type");
        switch (type)
        {
            case "welcome":
                IsOnline = true;
                break;
            case "roster":
                ApplyRoster(frame);
                break;
            case "history":
                ApplyHistory(frame);
                break;
            case "chat":
                HandleChat(frame);
                break;
            case "ack":
                HandleAck(frame);
                break;
            case "read":
                HandleRead(frame);
                break;
            case "typing":
                HandleTyping(frame);
                break;
            case "notice":
                NoticeText = Str(frame, "text");
                break;
            case "error":
                HandleSocketError(frame);
                break;
        }
    }

    public void Send()
    {
        var chat = SelectedChat;
        if (chat == null) return;
        var text = NewText.Trim();
        if (text.Length == 0) return;

        NewText = "";
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var message = new Message
        {
            Id = Guid.NewGuid().ToString("N"),
            Text = text,
            IsOwn = true,
            Ts = ts,
            Time = DateTime.Now,
            Author = Profile.Name,
            AuthorAvatar = Profile.AvatarId,
            Delivered = false,
            Read = false,
        };

        chat.Messages.Add(message);
        chat.LastTs = ts;
        UpdatePreview(chat);
        MoveChatUp(chat);
        MessageAdded?.Invoke();

        _ = SendMessageAsync(chat, message, text);
    }

    private async Task SendMessageAsync(Chat chat, Message message, string text, string kind = "text", string? media = null, double duration = 0)
    {
        try
        {
            if (_socket == null || !_socket.IsOnline) throw new InvalidOperationException();
            await _socket.SendChatAsync(chat.IsLobby ? null : chat.PeerId, text, message.Id, message.Ts, kind, media, duration);
        }
        catch
        {
            Dispatch(() =>
            {
                message.Failed = true;
                Toast("Сообщение не отправлено: нет связи.");
            });
        }
    }

    /// <summary>Отправка фото из файла: подготовка, загрузка и кадр в сокет.</summary>
    public async Task SendPhotoAsync(string filePath)
    {
        var chat = SelectedChat;
        if (chat == null) return;

        byte[] bytes;
        try
        {
            bytes = ImageTools.PrepareChatPhoto(filePath);
        }
        catch
        {
            Toast("Не удалось прочитать фото.");
            return;
        }
        if (bytes.Length == 0)
        {
            Toast("Фото пустое или повреждено.");
            return;
        }
        await SendMediaAsync(chat, bytes, "image/jpeg", "image");
    }

    /// <summary>Отправка аудиофайла: mp3, wav, ogg или m4a до 12 МБ.</summary>
    public async Task SendAudioAsync(string filePath, Chat? target = null, double durationSeconds = 0)
    {
        var chat = target ?? SelectedChat;
        if (chat == null) return;

        byte[] bytes;
        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length == 0)
            {
                Toast("Аудиофайл пустой.");
                return;
            }
            if (info.Length > 12_000_000)
            {
                Toast("Аудио больше 12 МБ — выберите файл поменьше.");
                return;
            }
            bytes = await File.ReadAllBytesAsync(filePath);
        }
        catch
        {
            Toast("Не удалось прочитать аудиофайл.");
            return;
        }

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var contentType = ext switch
        {
            ".wav" => "audio/wav",
            ".ogg" => "audio/ogg",
            ".m4a" => "audio/mp4",
            _ => "audio/mpeg",
        };
        await SendMediaAsync(chat, bytes, contentType, "audio", durationSeconds);
    }

    private async Task SendMediaAsync(Chat chat, byte[] data, string contentType, string kind, double duration = 0)
    {
        if (_socket == null || !_socket.IsOnline)
        {
            Toast("Нет связи с сервером — вложение не отправлено.");
            return;
        }

        var upload = await _api.UploadMediaAsync(data, contentType);
        if (!upload.Ok)
        {
            Toast(upload.Error switch
            {
                "bad_media" => "Сервер не принял файл: неподдерживаемый формат.",
                "media_failed" => "Сервер не смог сохранить файл.",
                "unauthorized" => "Сессия истекла. Войдите заново.",
                _ => "Не удалось загрузить вложение.",
            });
            return;
        }

        var path = _api.UploadedPath(upload);
        if (string.IsNullOrWhiteSpace(path))
        {
            Toast("Сервер не вернул ссылку на файл.");
            return;
        }

        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var message = new Message
        {
            Id = Guid.NewGuid().ToString("N"),
            Text = "",
            IsOwn = true,
            Ts = ts,
            Time = DateTime.Now,
            Author = Profile.Name,
            AuthorAvatar = Profile.AvatarId,
            Kind = kind,
            ImageUrl = kind == "image" ? _api.Absolute(path) : null,
            AudioUrl = kind == "audio" ? _api.Absolute(path) : null,
            AudioDuration = duration,
            Delivered = false,
            Read = false,
        };

        chat.Messages.Add(message);
        chat.LastTs = ts;
        UpdatePreview(chat);
        MoveChatUp(chat);
        MessageAdded?.Invoke();

        await SendMessageAsync(chat, message, "", kind, path, duration);
    }

    private void SendTypingSignal()
    {
        var chat = SelectedChat;
        if (chat == null || chat.IsLobby || string.IsNullOrWhiteSpace(chat.PeerId)) return;
        if (NewText.Length == 0 || _socket is not { IsOnline: true }) return;

        var now = Environment.TickCount64;
        if (now - _lastTypingSent < 2500) return;
        _lastTypingSent = now;
        _ = SafeSend(s => s.SendTypingAsync(chat.PeerId));
    }

    private async Task SafeSend(Func<OnyxSocket, Task> action)
    {
        try
        {
            if (_socket != null && _socket.IsOnline) await action(_socket);
        }
        catch
        {
            // не критично
        }
    }

    private void MarkRead(Chat chat)
    {
        if (chat.Messages.Count == 0)
        {
            chat.Unread = 0;
            return;
        }

        var maxTs = chat.Messages.Max(m => m.Ts);
        var key = chat.IsLobby ? "lobby" : chat.PeerId;
        if (key == null) return;

        var previous = _session.LastRead.TryGetValue(key, out var value) ? value : 0;
        if (maxTs > previous)
        {
            _session.LastRead[key] = maxTs;
            SaveSession();
        }

        chat.Unread = 0;
        if (!chat.IsLobby && _socket is { IsOnline: true })
            _ = SafeSend(s => s.SendReadAsync(key, maxTs));
    }

    private void UpdatePreview(Chat chat)
    {
        var last = chat.Messages.LastOrDefault();
        if (last == null)
        {
            if (string.IsNullOrWhiteSpace(chat.Preview)) chat.Preview = chat.IsLobby ? "Общий чат" : "Нет сообщений";
            return;
        }

        var text = last.HasImage ? "Фото" : last.HasAudio ? "Аудио" : last.Text;
        text = Shorten(text.Replace('\n', ' '));
        if (last.IsOwn) text = "Вы: " + text;
        else if (chat.IsLobby && !string.IsNullOrWhiteSpace(last.Author))
            text = Shorten(FirstName(last.Author)) + ": " + text;

        chat.Preview = text;
        chat.TimeText = FormatTime(last.Ts);
    }

    private void MoveChatUp(Chat chat)
    {
        if (chat.IsLobby) return;
        var index = Chats.IndexOf(chat);
        if (index > 1) Chats.Move(index, 1);
    }

    public void RefreshList()
    {
        var selectedId = SelectedChat?.Id;
        VisibleChats.Clear();

        foreach (var chat in Chats)
        {
            if (!string.IsNullOrWhiteSpace(SearchQuery) &&
                chat.Title.IndexOf(SearchQuery.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            var matches = Filter switch
            {
                "Непрочитанные" => chat.Unread > 0,
                "Онлайн" => chat.IsLobby || chat.IsOnline,
                _ => true,
            };
            if (!matches) continue;
            VisibleChats.Add(chat);
        }

        SelectedChat = Chats.FirstOrDefault(c => c.Id == selectedId)
                       ?? VisibleChats.FirstOrDefault()
                       ?? _lobby;
    }

    public void RebuildContacts()
    {
        Contacts.Clear();
        foreach (var entry in _directory
                     .Where(c => _session.Contacts.Contains(c.PeerId))
                     .OrderByDescending(c => c.IsOnline)
                     .ThenBy(c => c.Name, StringComparer.CurrentCulture))
        {
            Contacts.Add(entry);
        }
        OnPropertyChanged(nameof(HasContacts));
        OnPropertyChanged(nameof(ShowContactsEmpty));
    }

    public bool ContactSearchOpen
    {
        get => _contactSearchOpen;
        set
        {
            if (!Set(ref _contactSearchOpen, value)) return;
            OnPropertyChanged(nameof(ShowContactsEmpty));
        }
    }

    public string ContactQuery
    {
        get => _contactQuery;
        set
        {
            if (Set(ref _contactQuery, value)) RefreshContactResults();
        }
    }

    public bool HasContacts => Contacts.Count > 0;
    public bool ShowContactsEmpty => !HasContacts && !ContactSearchOpen;
    public bool HasContactResults => ContactResults.Count > 0;
    public bool ShowContactNoResults => ContactSearchOpen && ContactQuery.Trim().Length > 0 && ContactResults.Count == 0;

    public void OpenContactSearch()
    {
        ContactQuery = "";
        ContactSearchOpen = true;
        RefreshContactResults();
    }

    public void CloseContactSearch()
    {
        ContactSearchOpen = false;
        ContactQuery = "";
        ContactResults.Clear();
        OnPropertyChanged(nameof(HasContactResults));
        OnPropertyChanged(nameof(ShowContactNoResults));
    }

    private void RefreshContactResults()
    {
        ContactResults.Clear();
        var query = ContactQuery.Trim().TrimStart('@').ToLowerInvariant();
        if (query.Length > 0)
        {
            foreach (var entry in _directory
                         .Where(c => !_session.Contacts.Contains(c.PeerId))
                         .Where(c => c.Name.ToLowerInvariant().Contains(query) ||
                                     c.Username.ToLowerInvariant().Contains(query))
                         .OrderByDescending(c => c.IsOnline)
                         .ThenBy(c => c.Name, StringComparer.CurrentCulture)
                         .Take(30))
            {
                ContactResults.Add(entry);
            }
        }
        OnPropertyChanged(nameof(HasContactResults));
        OnPropertyChanged(nameof(ShowContactNoResults));
    }

    public void AddContact(Contact contact)
    {
        if (!_session.Contacts.Contains(contact.PeerId))
        {
            _session.Contacts.Add(contact.PeerId);
            SaveSession();
        }

        var chat = GetPeerChat(contact.PeerId, contact.Name, contact.AvatarKey);
        chat.AvatarUrl = contact.AvatarUrl;
        chat.Bio = contact.Bio;
        chat.IsOnline = contact.IsOnline;
        chat.Subtitle = contact.IsOnline ? "онлайн" : "не в сети";

        RebuildContacts();
        RefreshList();
        CloseContactSearch();
        Page = "chats";
        SelectedChat = chat;
        Toast($"{contact.Name} добавлен в контакты");
    }

    public void OpenContact(Contact contact)
    {
        var chat = Chats.FirstOrDefault(c => c.PeerId == contact.PeerId);
        if (chat == null) return;
        Page = "chats";
        SelectedChat = chat;
        InfoOpen = false;
    }

    public void ToggleMute()
    {
        if (SelectedChat == null) return;
        SelectedChat.Muted = !SelectedChat.Muted;
        Toast(SelectedChat.Muted ? "Уведомления выключены" : "Уведомления включены");
    }

    // ---------- профиль и настройки ----------

    public string DraftName
    {
        get => _draftName;
        set
        {
            if (Set(ref _draftName, value)) OnPropertyChanged(nameof(DraftInitials));
        }
    }

    public string DraftBio
    {
        get => _draftBio;
        set => Set(ref _draftBio, value);
    }

    public string DraftAvatar
    {
        get => _draftAvatar;
        set
        {
            if (Set(ref _draftAvatar, value)) OnPropertyChanged(nameof(DraftInitials));
        }
    }

    public string DraftTheme
    {
        get => _draftTheme;
        set
        {
            if (Set(ref _draftTheme, value))
            {
                OnPropertyChanged(nameof(DraftThemeName));
                OnPropertyChanged(nameof(DraftThemeHint));
                ThemeManager.Apply(value);
            }
        }
    }

    public string DraftBanner
    {
        get => _draftBanner;
        set => Set(ref _draftBanner, value);
    }

    public string DraftAvatarUrl
    {
        get => _draftAvatarUrl;
        set
        {
            if (!Set(ref _draftAvatarUrl, value)) return;
            OnPropertyChanged(nameof(HasDraftAvatarPhoto));
        }
    }

    public string DraftBannerUrl
    {
        get => _draftBannerUrl;
        set
        {
            if (!Set(ref _draftBannerUrl, value)) return;
            OnPropertyChanged(nameof(HasDraftBannerPhoto));
        }
    }

    public bool HasDraftAvatarPhoto => !string.IsNullOrWhiteSpace(DraftAvatarUrl);
    public bool HasDraftBannerPhoto => !string.IsNullOrWhiteSpace(DraftBannerUrl);

    public void PickAvatarPhoto(string path)
    {
        _pickedAvatarPath = path;
        _avatarCleared = false;
        DraftAvatarUrl = path;
    }

    public void ClearAvatarPhoto()
    {
        _pickedAvatarPath = "";
        _avatarCleared = true;
        DraftAvatarUrl = "";
    }

    public void UseAvatarPreset(string preset)
    {
        _pickedAvatarPath = "";
        _avatarCleared = true;
        DraftAvatarUrl = "";
        DraftAvatar = preset;
    }

    public void PickBannerPhoto(string path)
    {
        _pickedBannerPath = path;
        _bannerCleared = false;
        DraftBannerUrl = path;
    }

    public void ClearBannerPhoto()
    {
        _pickedBannerPath = "";
        _bannerCleared = true;
        DraftBannerUrl = "";
    }

    public void UseBannerPreset(string preset)
    {
        _pickedBannerPath = "";
        _bannerCleared = true;
        DraftBannerUrl = "";
        DraftBanner = preset;
    }

    public string DraftChatBackground
    {
        get => _draftChatBackground;
        set
        {
            if (Set(ref _draftChatBackground, value)) NotifyChatBackgroundView();
        }
    }

    public string DraftChatBackgroundUrl
    {
        get => _draftChatBackgroundUrl;
        set
        {
            if (!Set(ref _draftChatBackgroundUrl, value)) return;
            OnPropertyChanged(nameof(HasDraftChatBackgroundPhoto));
            NotifyChatBackgroundView();
        }
    }

    public bool HasDraftChatBackgroundPhoto => !string.IsNullOrWhiteSpace(DraftChatBackgroundUrl);

    public void PickChatBackgroundPhoto(string path)
    {
        _pickedChatBackgroundPath = path;
        _chatBackgroundCleared = false;
        DraftChatBackgroundUrl = path;
    }

    public void ClearChatBackgroundPhoto()
    {
        _pickedChatBackgroundPath = "";
        _chatBackgroundCleared = true;
        DraftChatBackgroundUrl = "";
    }

    public void UseChatBackgroundPreset(string preset)
    {
        _pickedChatBackgroundPath = "";
        _chatBackgroundCleared = true;
        DraftChatBackgroundUrl = "";
        DraftChatBackground = preset;
    }

    public string DraftInitials => Profile.InitialsOf(DraftName);
    public string DraftThemeName => ThemeManager.NameOf(DraftTheme);
    public string DraftThemeHint => ThemeManager.HintOf(DraftTheme);

    public bool SettingsBusy
    {
        get => _settingsBusy;
        set
        {
            if (Set(ref _settingsBusy, value)) OnPropertyChanged(nameof(IsSettingsIdle));
        }
    }

    public bool IsSettingsIdle => !SettingsBusy;

    public string SettingsError
    {
        get => _settingsError;
        set
        {
            if (Set(ref _settingsError, value)) OnPropertyChanged(nameof(HasSettingsError));
        }
    }

    public bool HasSettingsError => !string.IsNullOrWhiteSpace(SettingsError);

    public string SettingsInfo
    {
        get => _settingsInfo;
        set
        {
            if (Set(ref _settingsInfo, value)) OnPropertyChanged(nameof(HasSettingsInfo));
        }
    }

    public bool HasSettingsInfo => !string.IsNullOrWhiteSpace(SettingsInfo);

    public string SettingsTab
    {
        get => _settingsTab;
        set => Set(ref _settingsTab, value);
    }

    /// <summary>Есть ли в профиле правки, которых ещё нет на сервере.</summary>
    public bool IsDirty =>
        !string.Equals((DraftName ?? "").Trim(), (Profile.Name ?? "").Trim(), StringComparison.Ordinal) ||
        !string.Equals((DraftBio ?? "").Trim(), (Profile.Bio ?? "").Trim(), StringComparison.Ordinal) ||
        !string.Equals(DraftAvatar, Profile.AvatarId, StringComparison.Ordinal) ||
        !string.Equals(DraftTheme, Profile.Theme, StringComparison.Ordinal) ||
        !string.Equals(DraftBanner, Profile.Banner, StringComparison.Ordinal) ||
        !string.Equals(DraftAvatarUrl, Profile.AvatarUrl, StringComparison.Ordinal) ||
        !string.Equals(DraftBannerUrl, Profile.BannerUrl, StringComparison.Ordinal) ||
        !string.Equals(DraftChatBackground, Profile.ChatBackground, StringComparison.Ordinal) ||
        !string.Equals(DraftChatBackgroundUrl, Profile.ChatBackgroundUrl, StringComparison.Ordinal);

    // ---------- удаление аккаунта ----------

    private bool _deleteFlowOpen;

    /// <summary>Полноэкранная форма удаления: открывается кнопкой «Удалить аккаунт».</summary>
    public bool DeleteFlowOpen
    {
        get => _deleteFlowOpen;
        set => Set(ref _deleteFlowOpen, value);
    }

    public int DeleteStage
    {
        get => _deleteStage;
        set
        {
            if (!Set(ref _deleteStage, value)) return;
            OnPropertyChanged(nameof(DeleteIdleVisible));
            OnPropertyChanged(nameof(DeleteCodeVisible));
            OnPropertyChanged(nameof(DeleteWarningVisible));
            OnPropertyChanged(nameof(CanPressDelete));
            OnPropertyChanged(nameof(DeleteNextText));
            OnPropertyChanged(nameof(DeleteRetentionVisible));
        }
    }

    public bool DeleteIdleVisible => DeleteStage == 0;
    public bool DeleteCodeVisible => DeleteStage == 1;
    public bool DeleteWarningVisible => DeleteStage == 2;

    public string DeleteCode
    {
        get => _deleteCode;
        set => Set(ref _deleteCode, value);
    }

    /// <summary>Необязательный отзыв «Что вам не понравилось?» на экране удержания.</summary>
    public string DeleteFeedback
    {
        get => _deleteFeedback;
        set
        {
            if (Set(ref _deleteFeedback, value)) OnPropertyChanged(nameof(IsDeleteFeedbackEmpty));
        }
    }

    /// <summary>Блок «Останьтесь с нами» — последние 5 секунд отсчёта.</summary>
    public bool DeleteRetentionVisible =>
        DeleteStage == 2 && DeleteCountdown > 0 && DeleteCountdown <= 5;

    public string DeleteError
    {
        get => _deleteError;
        set
        {
            if (Set(ref _deleteError, value)) OnPropertyChanged(nameof(HasDeleteError));
        }
    }

    public bool HasDeleteError => !string.IsNullOrWhiteSpace(DeleteError);

    public string DeleteInfo
    {
        get => _deleteInfo;
        set
        {
            if (Set(ref _deleteInfo, value)) OnPropertyChanged(nameof(HasDeleteInfo));
        }
    }

    public bool HasDeleteInfo => !string.IsNullOrWhiteSpace(DeleteInfo);

    public int DeleteCountdown
    {
        get => _deleteCountdown;
        set
        {
            if (!Set(ref _deleteCountdown, value)) return;
            OnPropertyChanged(nameof(DeleteCountdownText));
            OnPropertyChanged(nameof(CanPressDelete));
            OnPropertyChanged(nameof(DeleteNextText));
            OnPropertyChanged(nameof(DeleteRetentionVisible));
        }
    }

    public string DeleteCountdownText => DeleteCountdown > 0
        ? $"Подождите {DeleteCountdown} с — кнопка станет активной"
        : "Ожидание закончилось";

    public int DeletePresses
    {
        get => _deletePresses;
        set
        {
            if (!Set(ref _deletePresses, value)) return;
            OnPropertyChanged(nameof(DeletePressHint));
            OnPropertyChanged(nameof(CanPressDelete));
            OnPropertyChanged(nameof(DeleteNextText));
        }
    }

    public string DeletePressHint => DeletePresses switch
    {
        0 => "Нажмите «Далее» 3 раза",
        1 => "Осталось 2 нажатия",
        2 => "Осталось 1 нажатие",
        _ => "Подтверждение принято",
    };

    public bool CanPressDelete => DeleteStage == 2 && DeleteCountdown <= 0 && DeletePresses < 3 && !DeleteBusy;

    public string DeleteNextText => DeleteStage == 2 && DeleteCountdown > 0
        ? $"Далее · {DeleteCountdown} с"
        : DeletePresses >= 3 ? "Удаляю…" : "Далее";

    public bool DeleteBusy
    {
        get => _deleteBusy;
        set
        {
            if (!Set(ref _deleteBusy, value)) return;
            OnPropertyChanged(nameof(CanPressDelete));
            OnPropertyChanged(nameof(IsDeleteIdle));
        }
    }

    public bool IsDeleteIdle => !DeleteBusy;

    public async Task RequestDeleteCodeAsync()
    {
        if (DeleteBusy) return;
        DeleteFlowOpen = true;
        DeleteError = "";
        DeleteInfo = "";
        DeleteBusy = true;
        try
        {
            var result = await _api.RequestDeleteCodeAsync();
            if (!result.Ok)
            {
                DeleteError = ErrorText(result);
                return;
            }
            DeleteStage = 1;
            DeleteInfo = $"Код отправлен на {Profile.Email}. Он действует 10 минут.";
            if (!string.IsNullOrWhiteSpace(result.DevCode))
                DeleteInfo += $"\nКод для теста: {result.DevCode}";
        }
        catch
        {
            DeleteError = "Не удалось отправить код. Попробуйте ещё раз.";
        }
        finally
        {
            DeleteBusy = false;
        }
    }

    public async Task VerifyDeleteCodeAsync()
    {
        if (DeleteBusy) return;
        var code = Digits(DeleteCode);
        if (code.Length != 6)
        {
            DeleteError = "Введите шесть цифр из письма.";
            return;
        }

        DeleteError = "";
        DeleteInfo = "";
        DeleteBusy = true;
        try
        {
            var result = await _api.VerifyDeleteCodeAsync(code);
            if (!result.Ok)
            {
                DeleteError = ErrorText(result);
                return;
            }
            _deleteToken = result.DeleteToken;
            DeleteStage = 2;
            DeleteCountdown = 10;
            DeletePresses = 0;
            _deleteTimer.Stop();
            _deleteTimer.Start();
            DeleteInfo = "Код подтверждён. Прочитайте предупреждение ниже.";
        }
        catch
        {
            DeleteError = "Не удалось проверить код. Попробуйте ещё раз.";
        }
        finally
        {
            DeleteBusy = false;
        }
    }

    /// <summary>Одно нажатие «Далее» на шаге предупреждения; на третьем — удаление.</summary>
    public async Task PressDeleteAsync()
    {
        if (!CanPressDelete) return;

        if (DeletePresses < 3)
        {
            DeletePresses++;
            if (DeletePresses < 3) return;
        }

        DeleteBusy = true;
        DeleteError = "";
        try
        {
            var result = await _api.DeleteAccountAsync(_deleteToken);
            if (!result.Ok)
            {
                DeleteError = ErrorText(result);
                DeletePresses = 0;
                if (result.Error == "delete_not_confirmed")
                {
                    // Токен живёт 10 минут: возвращаем к шагу отправки нового кода.
                    _deleteTimer.Stop();
                    _deleteToken = "";
                    DeleteCode = "";
                    DeleteCountdown = 0;
                    DeleteStage = 0;
                }
                return;
            }

            _deleteTimer.Stop();
            _deleteToken = "";
            await LogoutAsync();
            DeleteFlowOpen = false;
            AuthInfo = "Аккаунт удалён. Все данные стёрты безвозвратно.";
            DeleteStage = 0;
            DeleteCode = "";
            DeleteInfo = "";
            DeleteError = "";
            DeleteCountdown = 0;
            DeletePresses = 0;
            DeleteFeedback = "";
            SettingsTab = "profile";
        }
        catch
        {
            DeleteError = "Не удалось удалить аккаунт. Попробуйте ещё раз.";
            DeletePresses = 0;
        }
        finally
        {
            DeleteBusy = false;
        }
    }

    /// <summary>«Остаться»: сохранить необязательный отзыв и отменить удаление.</summary>
    public async Task StayWithUsAsync()
    {
        var reason = (DeleteFeedback ?? "").Trim();
        if (reason.Length > 0)
        {
            try
            {
                await _api.SendAccountFeedbackAsync(reason);
            }
            catch
            {
                // отзыв не должен мешать остаться в аккаунте
            }
        }

        _deleteTimer.Stop();
        _deleteToken = "";
        DeleteFlowOpen = false;
        DeleteStage = 0;
        DeleteCode = "";
        DeleteError = "";
        DeleteInfo = "";
        DeleteCountdown = 0;
        DeletePresses = 0;
        DeleteFeedback = "";
        Toast("Спасибо, что остались!");
    }

    public void CancelDelete()
    {
        _deleteTimer.Stop();
        _deleteToken = "";
        DeleteFlowOpen = false;
        DeleteStage = 0;
        DeleteCode = "";
        DeleteError = "";
        DeleteInfo = "";
        DeleteCountdown = 0;
        DeletePresses = 0;
        DeleteFeedback = "";
    }

    public string CurrentPassword
    {
        get => _currentPassword;
        set => Set(ref _currentPassword, value);
    }

    public string NewPassword
    {
        get => _newPassword;
        set => Set(ref _newPassword, value);
    }

    public void OpenSettings()
    {
        _pickedAvatarPath = "";
        _pickedBannerPath = "";
        _pickedChatBackgroundPath = "";
        _avatarCleared = false;
        _bannerCleared = false;
        _chatBackgroundCleared = false;
        DraftName = Profile.Name;
        DraftBio = Profile.Bio;
        DraftAvatar = Profile.AvatarId;
        DraftTheme = Profile.Theme;
        DraftBanner = Profile.Banner;
        DraftAvatarUrl = Profile.AvatarUrl;
        DraftBannerUrl = Profile.BannerUrl;
        DraftChatBackground = Profile.ChatBackground;
        DraftChatBackgroundUrl = Profile.ChatBackgroundUrl;
        CurrentPassword = "";
        NewPassword = "";
        SettingsError = "";
        SettingsInfo = "";
        SettingsTab = "profile";
        CancelDelete();
        SettingsOpen = true;
    }

    public void CloseSettings()
    {
        _pickedAvatarPath = "";
        _pickedBannerPath = "";
        _pickedChatBackgroundPath = "";
        _avatarCleared = false;
        _bannerCleared = false;
        _chatBackgroundCleared = false;
        DraftName = Profile.Name;
        DraftBio = Profile.Bio;
        DraftAvatar = Profile.AvatarId;
        DraftBanner = Profile.Banner;
        DraftChatBackground = Profile.ChatBackground;
        DraftAvatarUrl = Profile.AvatarUrl;
        DraftBannerUrl = Profile.BannerUrl;
        DraftChatBackgroundUrl = Profile.ChatBackgroundUrl;
        DraftTheme = Profile.Theme;
        ThemeManager.Apply(Profile.Theme);
        CancelDelete();
        SettingsError = "";
        SettingsInfo = "";
        SettingsTab = "profile";
        SettingsOpen = false;
    }

    public async Task SaveProfileAsync()
    {
        if (SettingsBusy) return;
        var name = DraftName.Trim();
        if (name.Length == 0)
        {
            SettingsError = "Имя не может быть пустым.";
            return;
        }

        SettingsBusy = true;
        SettingsError = "";
        SettingsInfo = "";
        try
        {
            if (!await PersistProfileAsync()) return;
            SettingsInfo = "Сохранено";
            Toast("Профиль обновлён");
            SettingsOpen = false;
        }
        finally
        {
            SettingsBusy = false;
        }
    }

    /// <summary>Отправляет черновик профиля на сервер. false — ошибка уже в SettingsError.</summary>
    private async Task<bool> PersistProfileAsync()
    {
        try
        {
            var patch = new Dictionary<string, object?>
            {
                ["nickname"] = DraftName.Trim(),
                ["bio"] = DraftBio.Trim(),
                ["avatarId"] = DraftAvatar,
                ["theme"] = DraftTheme,
            };

            // Фото аватара: загружаем только если выбрали новый файл.
            if (!string.IsNullOrWhiteSpace(_pickedAvatarPath))
            {
                var upload = await UploadPhotoAsync(_pickedAvatarPath, avatar: true);
                if (upload == null) return false;
                patch["avatarUrl"] = upload;
            }
            else if (_avatarCleared)
            {
                patch["avatarUrl"] = "";
            }

            // Баннер: либо фото, либо градиент. Одновременно не отправляем,
            // иначе одно поле перетрёт другое.
            if (!string.IsNullOrWhiteSpace(_pickedBannerPath))
            {
                var upload = await UploadPhotoAsync(_pickedBannerPath, avatar: false);
                if (upload == null) return false;
                patch["bannerUrl"] = upload;
            }
            else if (_bannerCleared)
            {
                patch["bannerUrl"] = "";
                patch["banner"] = DraftBanner;
            }
            else if (string.IsNullOrWhiteSpace(Profile.BannerUrl))
            {
                patch["banner"] = DraftBanner;
            }

            // Фон чата: своё фото, пресет или сброс к обычному фону темы.
            if (!string.IsNullOrWhiteSpace(_pickedChatBackgroundPath))
            {
                var upload = await UploadPhotoAsync(_pickedChatBackgroundPath, avatar: false, chatBackground: true);
                if (upload == null) return false;
                patch["chatBackgroundUrl"] = upload;
            }
            else if (_chatBackgroundCleared)
            {
                patch["chatBackgroundUrl"] = "";
                patch["chatBackground"] = DraftChatBackground;
            }
            else if (!string.IsNullOrWhiteSpace(Profile.ChatBackgroundUrl))
            {
                // Фото уже на сервере, повторно его не отправляем.
            }
            else
            {
                patch["chatBackground"] = DraftChatBackground;
            }

            var result = await _api.PatchProfileAsync(patch);

            if (result.Ok && result.User != null)
            {
                ApplyProfile(result.User);
                _pickedAvatarPath = "";
                _pickedBannerPath = "";
                _pickedChatBackgroundPath = "";
                _avatarCleared = false;
                _bannerCleared = false;
                _chatBackgroundCleared = false;
                return true;
            }

            SettingsError = ErrorText(result);
            ThemeManager.Apply(Profile.Theme);
            return false;
        }
        catch
        {
            SettingsError = "Не удалось сохранить профиль.";
            ThemeManager.Apply(Profile.Theme);
            return false;
        }
    }

    /// <summary>Шаг профиля после регистрации: сохранить и войти.</summary>
    public async Task FinishOnboardingAsync()
    {
        if (SettingsBusy) return;
        if (string.IsNullOrWhiteSpace(DraftName))
        {
            SettingsError = "Введите имя — его увидят другие.";
            return;
        }

        SettingsBusy = true;
        SettingsError = "";
        try
        {
            if (!await PersistProfileAsync()) return;
            _pendingOnboarding = false;
            SettingsInfo = "";
            Toast("Профиль готов");
            await EnterAppAsync();
        }
        finally
        {
            SettingsBusy = false;
        }
    }

    /// <summary>Пропустить настройку: войти с текущим профилем.</summary>
    public async Task SkipOnboardingAsync()
    {
        if (SettingsBusy) return;
        _pendingOnboarding = false;
        _pickedAvatarPath = "";
        _pickedBannerPath = "";
        _pickedChatBackgroundPath = "";
        _avatarCleared = false;
        _bannerCleared = false;
        _chatBackgroundCleared = false;
        DraftName = Profile.Name;
        DraftBio = Profile.Bio;
        DraftAvatar = Profile.AvatarId;
        DraftTheme = Profile.Theme;
        DraftBanner = Profile.Banner;
        DraftAvatarUrl = Profile.AvatarUrl;
        DraftBannerUrl = Profile.BannerUrl;
        DraftChatBackground = Profile.ChatBackground;
        DraftChatBackgroundUrl = Profile.ChatBackgroundUrl;
        SettingsError = "";
        SettingsInfo = "";
        await EnterAppAsync();
    }

    private async Task<string?> UploadPhotoAsync(string path, bool avatar, bool chatBackground = false)
    {
        try
        {
            var bytes = chatBackground
                ? ImageTools.PrepareChatBackground(path)
                : avatar ? ImageTools.PrepareAvatar(path) : ImageTools.PrepareBanner(path);
            if (bytes.Length == 0)
            {
                SettingsError = "Не удалось прочитать фото.";
                return null;
            }
            var upload = await _api.UploadMediaAsync(bytes);
            if (!upload.Ok)
            {
                SettingsError = upload.Error switch
                {
                    "bad_image" => "Это не похоже на фото. Выберите JPG или PNG.",
                    "media_failed" => "Сервер не смог сохранить фото. Попробуйте ещё раз.",
                    "network" => "Нет связи с сервером — фото не загрузилось.",
                    "unauthorized" => "Сессия истекла. Войдите заново.",
                    _ => "Не удалось загрузить фото.",
                };
                return null;
            }
            var uploaded = _api.UploadedPath(upload);
            if (string.IsNullOrWhiteSpace(uploaded))
            {
                SettingsError = "Сервер не вернул путь к фото.";
                return null;
            }
            return uploaded;
        }
        catch (Exception)
        {
            SettingsError = "Фото слишком большое или повреждено.";
            return null;
        }
    }

    public async Task StartTwoFactorSetupAsync()
    {
        if (TwoFactorBusy) return;
        TwoFactorBusy = true;
        TwoFactorError = "";
        TwoFactorInfo = "";
        TwoFactorRecovery = "";
        try
        {
            var result = await _api.SetupTwoFactorAsync();
            if (!result.Ok)
            {
                TwoFactorError = ErrorText(result);
                return;
            }
            TwoFactorSecret = result.Secret;
            TwoFactorUri = result.OtpauthUrl;
            TwoFactorCode = "";
            TwoFactorSetupOpen = true;
            TwoFactorInfo = "Отсканируйте QR-код в Google Authenticator, Aegis или другом TOTP-приложении.";
        }
        catch
        {
            TwoFactorError = "Не удалось начать настройку. Попробуйте ещё раз.";
        }
        finally
        {
            TwoFactorBusy = false;
        }
    }

    public void CancelTwoFactorSetup()
    {
        TwoFactorSetupOpen = false;
        TwoFactorSecret = "";
        TwoFactorUri = "";
        TwoFactorCode = "";
        TwoFactorError = "";
        TwoFactorInfo = "";
    }

    public async Task EnableTwoFactorAsync()
    {
        if (TwoFactorBusy) return;
        TwoFactorError = "";
        TwoFactorInfo = "";
        var code = Digits(TwoFactorCode);
        if (code.Length != 6)
        {
            TwoFactorError = "Введите шесть цифр из приложения.";
            return;
        }

        TwoFactorBusy = true;
        try
        {
            var result = await _api.EnableTwoFactorAsync(code);
            if (!result.Ok)
            {
                TwoFactorError = ErrorText(result);
                return;
            }
            TwoFactorEnabled = true;
            TwoFactorSetupOpen = false;
            TwoFactorCode = "";
            TwoFactorSecret = "";
            TwoFactorUri = "";
            TwoFactorRecovery = string.Join("\n", result.RecoveryCodes);
            TwoFactorInfo = "Двухфакторная защита включена. Сохраните коды восстановления — каждый работает один раз.";
            Toast("Двухфакторная защита включена");
        }
        catch
        {
            TwoFactorError = "Не удалось включить защиту. Попробуйте ещё раз.";
        }
        finally
        {
            TwoFactorBusy = false;
        }
    }

    public async Task DisableTwoFactorAsync()
    {
        if (TwoFactorBusy) return;
        TwoFactorError = "";
        TwoFactorInfo = "";
        if (string.IsNullOrWhiteSpace(TwoFactorPassword))
        {
            TwoFactorError = "Введите текущий пароль.";
            return;
        }
        if (string.IsNullOrWhiteSpace(TwoFactorCode))
        {
            TwoFactorError = "Введите код из приложения или код восстановления.";
            return;
        }

        TwoFactorBusy = true;
        try
        {
            var result = await _api.DisableTwoFactorAsync(TwoFactorPassword, TwoFactorCode.Trim());
            if (!result.Ok)
            {
                TwoFactorError = ErrorText(result);
                return;
            }
            TwoFactorEnabled = false;
            TwoFactorPassword = "";
            TwoFactorCode = "";
            TwoFactorRecovery = "";
            TwoFactorInfo = "Двухфакторная защита отключена.";
            Toast("Двухфакторная защита отключена");
        }
        catch
        {
            TwoFactorError = "Не удалось отключить защиту. Попробуйте ещё раз.";
        }
        finally
        {
            TwoFactorBusy = false;
        }
    }

    public async Task ChangePasswordAsync()
    {
        if (SettingsBusy) return;
        SettingsError = "";
        SettingsInfo = "";

        if (NewPassword.Length < 8)
        {
            SettingsError = "Новый пароль короче 8 символов.";
            return;
        }
        if (!Regex.IsMatch(NewPassword, @"\p{L}") || !Regex.IsMatch(NewPassword, @"\d"))
        {
            SettingsError = "В новом пароле нужны буквы и цифры.";
            return;
        }

        SettingsBusy = true;
        try
        {
            var result = await _api.ChangePasswordAsync(CurrentPassword, NewPassword);
            if (result.Ok)
            {
                if (!string.IsNullOrWhiteSpace(result.Token))
                {
                    _api.Token = result.Token;
                    _session.Token = result.Token;
                    SaveSession();
                }
                CurrentPassword = "";
                NewPassword = "";
                SettingsInfo = "Пароль изменён";
                Toast("Пароль изменён");
            }
            else
            {
                SettingsError = ErrorText(result);
            }
        }
        catch
        {
            SettingsError = "Не удалось сменить пароль.";
        }
        finally
        {
            SettingsBusy = false;
        }
    }

    public async Task LogoutAsync()
    {
        await StopSocketAsync();
        ClearToken();
        IsAuthenticated = false;
        foreach (var chat in Chats.Where(c => !c.IsLobby).ToList()) Chats.Remove(chat);
        _lobby?.Messages.Clear();
        if (_lobby != null)
        {
            _lobby.TypingText = "";
            _lobby.Unread = 0;
        }
        VisibleChats.Clear();
        Contacts.Clear();
        SettingsOpen = false;
        InfoOpen = false;
        Page = "chats";
        Password = "";
        Password2 = "";
        Code = "";
        Nickname = "";
        AuthError = "";
        AuthInfo = "";
        SetMode(AuthMode.Login);
        ThemeManager.Apply("onyx");
    }

    public async Task ShutdownAsync()
    {
        SaveSession();
        await StopSocketAsync();
        _api.Dispose();
    }

    private async Task StopSocketAsync()
    {
        var socket = _socket;
        _socket = null;
        if (socket != null)
        {
            try { await socket.DisposeAsync(); } catch { /* ignore */ }
        }
        foreach (var cts in _typingTimers.Values) cts.Cancel();
        _typingTimers.Clear();
        IsOnline = false;
    }

    // ---------- утилиты ----------

    public string ErrorText(ApiResult result)
    {
        return result.Error switch
        {
            "network" => "Нет связи с сервером. Проверьте интернет.",
            "timeout" => "Сервер не отвечает. Попробуйте ещё раз.",
            "invalid_email" => "Похоже, в адресе почты ошибка.",
            "email_taken" => "Эта почта уже зарегистрирована. Войдите.",
            "password_too_short" => "Пароль короче 8 символов.",
            "password_too_long" => "Слишком длинный пароль.",
            "password_weak" => "В пароле нужны буквы и цифры.",
            "bad_credentials" => "Неверная почта или пароль.",
            "email_not_verified" => "Почта ещё не подтверждена.",
            "invalid_code" => result.AttemptsLeft >= 0
                ? $"Неверный код. Осталось попыток: {result.AttemptsLeft}."
                : "Неверный или просроченный код.",
            "rate_limited" => result.RetryAfter > 0
                ? $"Слишком часто. Повторите через {result.RetryAfter} с."
                : "Слишком часто. Подождите минуту.",
            "mail_not_configured" => "Сервер не может отправлять письма. Сообщите администратору.",
            "account_not_found" => "Аккаунт с такой почтой не найден.",
            "email_required" => "У аккаунта нет почты — удаление недоступно.",
            "delete_not_confirmed" => "Подтверждение устарело. Запросите код заново.",
            "already_verified" => "Почта уже подтверждена.",
            "unauthorized" => "Сессия истекла. Войдите заново.",
            "banned" => string.IsNullOrWhiteSpace(result.Message)
                ? "Доступ заблокирован администратором."
                : result.Message,
            "bad_avatar" => "Сервер не принял фото аватара. Попробуйте другое.",
            "bad_banner" => "Сервер не принял фото баннера. Попробуйте другое.",
            "bad_image" => "Это не похоже на фото. Выберите JPG или PNG.",
            "media_failed" => "Сервер не смог сохранить фото.",
            "server_error" => "Ошибка на сервере. Попробуйте позже.",
            _ => string.IsNullOrWhiteSpace(result.Message)
                ? "Не получилось. Попробуйте ещё раз."
                : result.Message,
        };
    }

    private static string Str(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static bool Bool(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) &&
           (value.ValueKind == JsonValueKind.True ||
            (value.ValueKind == JsonValueKind.String && value.GetString() == "true"));

    private static long Long(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out var parsed)) return parsed;
        return 0;
    }

    private static double Dbl(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), out var parsed)) return parsed;
        return 0;
    }

    private static string FirstName(string name)
    {
        var trimmed = name.Trim();
        var space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }

    private static string Shorten(string text)
        => text.Length <= 52 ? text : text[..49] + "…";

    private static string FormatTime(long ts)
    {
        if (ts <= 0) return "";
        var time = DateTimeOffset.FromUnixTimeMilliseconds(ts).LocalDateTime;
        if (time.Date == DateTime.Today) return time.ToString("HH:mm");
        if (time.Date == DateTime.Today.AddDays(-1)) return "вчера";
        return time.ToString("dd.MM");
    }

    private static void Dispatch(Action action)
    {
        var app = Application.Current;
        if (app == null)
        {
            action();
            return;
        }
        if (app.Dispatcher.CheckAccess()) action();
        else app.Dispatcher.BeginInvoke(action);
    }
}
