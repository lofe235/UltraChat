using System.IO;
using NAudio.Wave;

namespace OnyxChat;

/// <summary>
/// Запись голоса с микрофона в WAV 16 кГц/моно. Формат небольшой и его
/// принимает сервер, а MediaElement умеет проигрывать его по HTTP.
/// </summary>
public sealed class VoiceRecorder : IDisposable
{
    private readonly object _sync = new();
    private readonly ManualResetEventSlim _stopped = new(false);
    private WaveInEvent? _input;
    private WaveFileWriter? _writer;
    private string _path = "";
    private DateTime _startedAt;

    public bool IsRecording { get; private set; }
    public TimeSpan Elapsed => IsRecording ? DateTime.UtcNow - _startedAt : TimeSpan.Zero;
    public string FilePath => _path;
    public Exception? LastError { get; private set; }

    public void Start()
    {
        if (IsRecording) return;

        LastError = null;
        _stopped.Reset();
        _path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnyxChat",
            "voice",
            $"voice-{Guid.NewGuid():N}.wav");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

        var input = new WaveInEvent
        {
            WaveFormat = new WaveFormat(16_000, 16, 1),
            BufferMilliseconds = 100,
            NumberOfBuffers = 4,
        };
        var writer = new WaveFileWriter(_path, input.WaveFormat);

        input.DataAvailable += (_, args) =>
        {
            lock (_sync)
            {
                if (_writer == null) return;
                try
                {
                    _writer.Write(args.Buffer, 0, args.BytesRecorded);
                }
                catch (Exception ex)
                {
                    LastError = ex;
                }
            }
        };
        input.RecordingStopped += (_, args) =>
        {
            if (args.Exception != null) LastError = args.Exception;
            _stopped.Set();
        };

        try
        {
            input.StartRecording();
        }
        catch
        {
            writer.Dispose();
            input.Dispose();
            TryDelete(_path);
            throw;
        }

        _input = input;
        _writer = writer;
        _startedAt = DateTime.UtcNow;
        IsRecording = true;
    }

    public string? Stop()
    {
        if (!IsRecording) return null;

        IsRecording = false;
        var input = _input;
        _input = null;

        try
        {
            input?.StopRecording();
            _stopped.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // устройство могло отвалиться — ниже всё равно закрываем файл
        }

        lock (_sync)
        {
            try
            {
                _writer?.Flush();
            }
            catch
            {
                // ignore
            }
            _writer?.Dispose();
            _writer = null;
        }

        input?.Dispose();
        return _path;
    }

    public void Cancel()
    {
        var path = Stop();
        TryDelete(path);
    }

    public void Dispose() => Cancel();

    private static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // временный файл удалится позже
        }
    }
}
