using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using NAudio.Wave;

namespace OnyxChat;

/// <summary>
/// Проигрывание голосовых через NAudio. MediaElement в WPF часто не может
/// открыть WAV по HTTPS, поэтому файл сначала скачивается в локальный кэш,
/// а затем играется тем же движком, которым пишется микрофон.
/// </summary>
public sealed class AudioPlayback : IDisposable
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(45),
    };

    private WaveOutEvent? _output;
    private AudioFileReader? _reader;
    private string _url = "";

    public bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;
    public TimeSpan Duration => _reader?.TotalTime ?? TimeSpan.Zero;

    public event Action<bool>? StateChanged;
    public event Action? Ended;
    public event Action<string>? Failed;

    public async Task ToggleAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            Failed?.Invoke("Пустая ссылка на аудио.");
            return;
        }

        if (string.Equals(_url, url, StringComparison.Ordinal) && _reader != null)
        {
            if (_output?.PlaybackState == PlaybackState.Playing)
            {
                _output.Pause();
                StateChanged?.Invoke(false);
            }
            else
            {
                _output?.Play();
                StateChanged?.Invoke(true);
            }
            return;
        }

        StopInternal();

        try
        {
            var path = await CacheAsync(url).ConfigureAwait(true);
            var reader = new AudioFileReader(path);
            var output = new WaveOutEvent { DesiredLatency = 120 };

            output.PlaybackStopped += (_, _) =>
            {
                if (!ReferenceEquals(_reader, reader)) return;
                if (reader.Position >= reader.Length - 1)
                {
                    StateChanged?.Invoke(false);
                    Ended?.Invoke();
                }
            };

            output.Init(reader);
            _reader = reader;
            _output = output;
            _url = url;
            output.Play();
            StateChanged?.Invoke(true);
        }
        catch (Exception ex)
        {
            StopInternal();
            Failed?.Invoke(ex.Message);
        }
    }

    public void Stop()
    {
        StopInternal();
        StateChanged?.Invoke(false);
    }

    private void StopInternal()
    {
        try { _output?.Stop(); } catch { /* ignore */ }
        _output?.Dispose();
        _output = null;
        _reader?.Dispose();
        _reader = null;
        _url = "";
    }

    private static async Task<string> CacheAsync(string url)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnyxChat",
            "audio-cache");
        Directory.CreateDirectory(dir);

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))).ToLowerInvariant();
        var extension = ".mp3";
        try
        {
            var parsed = new Uri(url);
            var ext = Path.GetExtension(parsed.AbsolutePath);
            if (ext is ".wav" or ".mp3" or ".ogg" or ".m4a" or ".aiff") extension = ext;
        }
        catch
        {
            // оставим mp3
        }

        var file = Path.Combine(dir, hash + extension);
        if (File.Exists(file) && new FileInfo(file).Length > 0) return file;

        var bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
        if (bytes.Length == 0) throw new InvalidOperationException("Пустой аудиофайл.");

        var temp = file + ".tmp";
        await File.WriteAllBytesAsync(temp, bytes).ConfigureAwait(false);
        File.Move(temp, file, overwrite: true);
        return file;
    }

    public void Dispose() => StopInternal();

    /// <summary>
    /// Короткий звук уведомления. Файл читается с диска и проигрывается отдельным
    /// потоком, поэтому не мешает прослушиванию голосовых сообщений.
    /// </summary>
    public static void PlayNotification(string path, double volume = 0.6)
    {
        try
        {
            if (!File.Exists(path)) return;
            var reader = new AudioFileReader(path) { Volume = (float)Math.Clamp(volume, 0, 1) };
            var output = new WaveOutEvent { DesiredLatency = 150 };
            output.PlaybackStopped += (_, _) =>
            {
                try { output.Dispose(); } catch { /* ignore */ }
                try { reader.Dispose(); } catch { /* ignore */ }
            };
            output.Init(reader);
            output.Play();
        }
        catch
        {
            // звук не критичен
        }
    }

    /// <summary>Звук лежит внутри сборки: распаковываем во временный файл и играем.</summary>
    public static void PlayNotificationResource(Uri uri, double volume = 0.6)
    {
        try
        {
            var info = System.Windows.Application.GetResourceStream(uri);
            if (info == null) return;

            var path = Path.Combine(Path.GetTempPath(), "onyx-warm-wood.mp3");
            if (!File.Exists(path) || new FileInfo(path).Length != info.Stream.Length)
            {
                using var file = File.Create(path);
                info.Stream.CopyTo(file);
            }
            PlayNotification(path, volume);
        }
        catch
        {
            // звук не критичен
        }
    }
}
