using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace OnyxChat;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class Profile : ObservableObject
{
    private string _name = "";
    private string _email = "";
    private string _theme = "onyx";
    private string _banner = "amber";
    private string _avatar = "steel";
    private string _bio = "";
    private string _avatarUrl = "";
    private string _bannerUrl = "";
    private string _chatBackground = "";
    private string _chatBackgroundUrl = "";
    private string _id = "";

    public string Id
    {
        get => _id;
        set => Set(ref _id, value);
    }

    public string Name
    {
        get => _name;
        set
        {
            if (Set(ref _name, value)) OnPropertyChanged(nameof(Initials));
        }
    }

    public string Email
    {
        get => _email;
        set => Set(ref _email, value);
    }

    public string Theme
    {
        get => _theme;
        set => Set(ref _theme, value);
    }

    public string Banner
    {
        get => _banner;
        set => Set(ref _banner, value);
    }

    public string AvatarId
    {
        get => _avatar;
        set => Set(ref _avatar, value);
    }

    public string AvatarUrl
    {
        get => _avatarUrl;
        set => Set(ref _avatarUrl, value);
    }

    public string BannerUrl
    {
        get => _bannerUrl;
        set => Set(ref _bannerUrl, value);
    }

    public string ChatBackground
    {
        get => _chatBackground;
        set => Set(ref _chatBackground, value);
    }

    public string ChatBackgroundUrl
    {
        get => _chatBackgroundUrl;
        set => Set(ref _chatBackgroundUrl, value);
    }

    public string Bio
    {
        get => _bio;
        set => Set(ref _bio, value);
    }

    public string Initials => InitialsOf(Name);

    public static string InitialsOf(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";
        var parts = name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "?";
        if (parts.Length == 1)
        {
            var single = parts[0];
            return single.Length >= 2
                ? (single[..1] + single[1..2]).ToUpperInvariant()
                : single.ToUpperInvariant();
        }
        return (parts[0][..1] + parts[1][..1]).ToUpperInvariant();
    }
}

public sealed class Message : ObservableObject
{
    private bool _read;
    private bool _delivered;
    private bool _failed;
    private string _kind = "text";
    private string? _imageUrl;
    private string? _audioUrl;
    private double _audioDuration;
    private bool _audioPlaying;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public bool IsOwn { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;
    public long Ts { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public string? Author { get; set; }
    public string? AuthorAvatar { get; set; }

    public string Kind
    {
        get => _kind;
        set
        {
            if (!Set(ref _kind, value)) return;
            OnPropertyChanged(nameof(HasImage));
            OnPropertyChanged(nameof(HasAudio));
            OnPropertyChanged(nameof(HasMedia));
            OnPropertyChanged(nameof(IsTextVisible));
        }
    }

    public string? ImageUrl
    {
        get => _imageUrl;
        set
        {
            if (!Set(ref _imageUrl, value)) return;
            OnPropertyChanged(nameof(HasImage));
            OnPropertyChanged(nameof(HasMedia));
            OnPropertyChanged(nameof(IsTextVisible));
        }
    }

    public string? AudioUrl
    {
        get => _audioUrl;
        set
        {
            if (!Set(ref _audioUrl, value)) return;
            OnPropertyChanged(nameof(HasAudio));
            OnPropertyChanged(nameof(HasMedia));
            OnPropertyChanged(nameof(IsTextVisible));
        }
    }

    public double AudioDuration
    {
        get => _audioDuration;
        set
        {
            if (!Set(ref _audioDuration, value)) return;
            OnPropertyChanged(nameof(AudioDurationText));
        }
    }

    public string AudioDurationText
    {
        get
        {
            var total = (int)Math.Round(Math.Max(0, AudioDuration));
            return $"{total / 60}:{total % 60:00}";
        }
    }

    public bool AudioPlaying
    {
        get => _audioPlaying;
        set
        {
            if (Set(ref _audioPlaying, value)) OnPropertyChanged(nameof(AudioPlayGlyph));
        }
    }

    public string AudioPlayGlyph => AudioPlaying ? "\uE769" : "\uE768";

    public IReadOnlyList<double> Waveform => BuildWaveform(Id);

    private static double[] BuildWaveform(string seedText)
    {
        var seed = 0u;
        foreach (var ch in seedText) seed = seed * 31u + ch;
        if (seed == 0) seed = 0x9E3779B9;

        var bars = new double[28];
        for (var i = 0; i < bars.Length; i++)
        {
            seed = seed * 1664525u + 1013904223u;
            var wave = 0.25 + (seed >> 9) % 1000 / 1000.0 * 0.75;
            // Середина дорожки чуть выше — так она читается как голос.
            var bell = 0.55 + 0.45 * Math.Sin(Math.PI * (i + 1) / (bars.Length + 1));
            bars[i] = Math.Round(3 + wave * bell * 15, 1);
        }
        return bars;
    }

    public bool Read
    {
        get => _read;
        set
        {
            if (Set(ref _read, value)) OnPropertyChanged(nameof(ReadOpacity));
        }
    }

    public bool Delivered
    {
        get => _delivered;
        set
        {
            if (Set(ref _delivered, value)) OnPropertyChanged(nameof(TickGlyph));
        }
    }

    public bool Failed
    {
        get => _failed;
        set => Set(ref _failed, value);
    }

    public string TimeText => Time.ToString("HH:mm");
    public string AuthorInitials => Profile.InitialsOf(Author);
    public bool HasAuthor => !IsOwn && !string.IsNullOrWhiteSpace(Author);
    public bool IsTextVisible => !string.IsNullOrWhiteSpace(Text) && !HasMedia;
    public bool HasImage => Kind == "image" && !string.IsNullOrWhiteSpace(ImageUrl);
    public bool HasAudio => Kind == "audio" && !string.IsNullOrWhiteSpace(AudioUrl);
    public bool HasMedia => HasImage || HasAudio;
    public string TickGlyph => Delivered ? "\uE73E" : "\uE739";
    public double ReadOpacity => Read ? 1 : 0.55;
}

public sealed class Member : ObservableObject
{
    private bool _online;

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string AvatarKey { get; set; } = "steel";
    public bool IsOnline
    {
        get => _online;
        set
        {
            if (Set(ref _online, value)) OnPropertyChanged(nameof(OnlineText));
        }
    }
    public bool IsAdmin { get; set; }
    public string LastSeen { get; set; } = "";
    public string Bio { get; set; } = "";

    public string Initials => Profile.InitialsOf(Name);
    public string OnlineText => IsOnline ? "онлайн" : (string.IsNullOrWhiteSpace(LastSeen) ? "не в сети" : LastSeen);
}

public sealed class Chat : ObservableObject
{
    private string _preview = "";
    private string _timeText = "";
    private int _unread;
    private string _typingText = "";
    private string _title = "";
    private string _subtitle = "";
    private string _avatarKey = "steel";
    private string _banner = "amber";
    private string _avatarUrl = "";
    private string _bannerUrl = "";
    private string _bio = "";
    private bool _online;
    private long _lastTs;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? PeerId { get; set; }
    public bool IsLobby { get; set; }
    public bool IsGroup { get; set; }
    public bool IsSelf { get; set; }
    public bool Pinned { get; set; }
    public bool Muted { get; set; }
    public string PinnedText { get; set; } = "";
    public ObservableCollection<Member> Members { get; set; } = new();
    public ObservableCollection<Message> Messages { get; set; } = new();

    public string Title
    {
        get => _title;
        set
        {
            if (Set(ref _title, value)) OnPropertyChanged(nameof(Initials));
        }
    }

    public string Subtitle
    {
        get => _subtitle;
        set => Set(ref _subtitle, value);
    }

    public string AvatarKey
    {
        get => _avatarKey;
        set => Set(ref _avatarKey, value);
    }

    public string Banner
    {
        get => _banner;
        set => Set(ref _banner, value);
    }

    public string AvatarUrl
    {
        get => _avatarUrl;
        set => Set(ref _avatarUrl, value);
    }

    public string BannerUrl
    {
        get => _bannerUrl;
        set => Set(ref _bannerUrl, value);
    }

    public string Bio
    {
        get => _bio;
        set => Set(ref _bio, value);
    }

    public bool IsOnline
    {
        get => _online;
        set
        {
            if (Set(ref _online, value)) OnPropertyChanged(nameof(OnlineDot));
        }
    }

    public string Preview
    {
        get => _preview;
        set => Set(ref _preview, value);
    }

    public string TimeText
    {
        get => _timeText;
        set => Set(ref _timeText, value);
    }

    public int Unread
    {
        get => _unread;
        set
        {
            if (Set(ref _unread, value)) OnPropertyChanged(nameof(HasUnread));
        }
    }

    public string TypingText
    {
        get => _typingText;
        set
        {
            if (Set(ref _typingText, value)) OnPropertyChanged(nameof(IsTyping));
        }
    }

    public long LastTs
    {
        get => _lastTs;
        set => Set(ref _lastTs, value);
    }

    public string Initials => IsLobby ? "" : Profile.InitialsOf(Title);
    public bool HasUnread => Unread > 0;
    public bool IsTyping => !string.IsNullOrWhiteSpace(TypingText);
    public bool HasPin => !string.IsNullOrWhiteSpace(PinnedText);
    public string OnlineDot => IsOnline ? "\u25CF" : "";
}

public sealed class Contact : ObservableObject
{
    private bool _online;

    public string PeerId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Username { get; set; } = "";
    public string AvatarKey { get; set; } = "steel";
    public string AvatarUrl { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string Bio { get; set; } = "";

    public bool IsOnline
    {
        get => _online;
        set
        {
            if (Set(ref _online, value)) OnPropertyChanged(nameof(Subtitle));
        }
    }

    public string Initials => Profile.InitialsOf(Name);
    public string Handle => string.IsNullOrWhiteSpace(Username) ? "" : "@" + Username;
}
