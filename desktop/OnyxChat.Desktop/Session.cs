using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OnyxChat;

/// <summary>
/// Локальная сессия: адрес сервера, токен, профиль и отметки прочтения.
/// Токен шифруется DPAPI (привязка к текущему пользователю Windows),
/// чтобы он не лежал в открытом виде в профиле.
/// </summary>
public sealed class StoredSession
{
    public string Server { get; set; } = "https://ultrachat2026.alwaysdata.net";
    public string DeviceId { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Email { get; set; } = "";
    public string Nickname { get; set; } = "";
    public string AvatarId { get; set; } = "steel";
    public string Theme { get; set; } = "onyx";
    public string Banner { get; set; } = "amber";
    public string ChatBackground { get; set; } = "";
    public string Bio { get; set; } = "";
    public Dictionary<string, long> LastRead { get; set; } = new();
    public List<string> Contacts { get; set; } = new();
    public bool NotificationsEnabled { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;

    [JsonIgnore]
    public string Token { get; set; } = "";

    [JsonIgnore]
    public bool HasToken => !string.IsNullOrWhiteSpace(Token) && !string.IsNullOrWhiteSpace(DeviceId);
}

public static class SessionStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    public static string RootDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OnyxChat");

    private static string SessionPath => Path.Combine(RootDir, "session.json");
    private static string TokenPath => Path.Combine(RootDir, "token.bin");

    public static StoredSession Load()
    {
        var session = new StoredSession();
        try
        {
            if (File.Exists(SessionPath))
            {
                var json = File.ReadAllText(SessionPath);
                var loaded = JsonSerializer.Deserialize<StoredSession>(json, Options);
                if (loaded != null) session = loaded;
            }
        }
        catch
        {
            // битый файл — начинаем с чистого листа
        }

        try
        {
            if (File.Exists(TokenPath))
            {
                var raw = File.ReadAllBytes(TokenPath);
                session.Token = Unprotect(raw);
            }
        }
        catch
        {
            session.Token = "";
        }

        if (string.IsNullOrWhiteSpace(session.Server))
            session.Server = "https://ultrachat2026.alwaysdata.net";
        session.Server = NormalizeServer(session.Server);
        return session;
    }

    public static void Save(StoredSession session)
    {
        try
        {
            Directory.CreateDirectory(RootDir);
            var json = JsonSerializer.Serialize(session, Options);
            var tmp = SessionPath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, SessionPath, true);

            if (string.IsNullOrWhiteSpace(session.Token))
            {
                if (File.Exists(TokenPath)) File.Delete(TokenPath);
            }
            else
            {
                var blob = Protect(session.Token);
                var tmpToken = TokenPath + ".tmp";
                File.WriteAllBytes(tmpToken, blob);
                File.Move(tmpToken, TokenPath, true);
            }
        }
        catch
        {
            // сохранение не должно ронять приложение
        }
    }

    public static void ClearToken()
    {
        try
        {
            if (File.Exists(TokenPath)) File.Delete(TokenPath);
        }
        catch
        {
            // ignore
        }
    }

    public static string NormalizeServer(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (value.Length == 0) return "https://ultrachat2026.alwaysdata.net";
        if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
        value = value.TrimEnd('/');
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return "https://ultrachat2026.alwaysdata.net";
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return "https://ultrachat2026.alwaysdata.net";
        return value;
    }

    // ---------- DPAPI ----------

    private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("OnyxChat.Desktop.v1");

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob input, string? description, ref DataBlob entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob input, IntPtr description, ref DataBlob entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr handle);

    private static byte[] Protect(string value)
    {
        var plain = Encoding.UTF8.GetBytes(value);
        if (!TryProtect(plain, out var protectedBytes))
        {
            // Крайний случай: DPAPI недоступен — пишем с явной пометкой.
            var fallback = new byte[plain.Length + 5];
            Encoding.ASCII.GetBytes("PLAIN").CopyTo(fallback, 0);
            plain.CopyTo(fallback, 5);
            return fallback;
        }
        return protectedBytes;
    }

    private static string Unprotect(byte[] blob)
    {
        if (blob.Length > 5 && Encoding.ASCII.GetString(blob, 0, 5) == "PLAIN")
            return Encoding.UTF8.GetString(blob, 5, blob.Length - 5);
        return TryUnprotect(blob, out var plain) ? Encoding.UTF8.GetString(plain) : "";
    }

    private static bool TryProtect(byte[] plain, out byte[] result)
    {
        result = Array.Empty<byte>();
        var input = new DataBlob();
        var entropy = new DataBlob();
        var output = new DataBlob();
        var inHandle = GCHandle.Alloc(plain, GCHandleType.Pinned);
        var entropyHandle = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            input.Size = plain.Length;
            input.Data = inHandle.AddrOfPinnedObject();
            entropy.Size = Entropy.Length;
            entropy.Data = entropyHandle.AddrOfPinnedObject();
            if (!CryptProtectData(ref input, "OnyxChat token", ref entropy,
                    IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out output))
                return false;
            result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return true;
        }
        finally
        {
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            if (inHandle.IsAllocated) inHandle.Free();
            if (entropyHandle.IsAllocated) entropyHandle.Free();
        }
    }

    private static bool TryUnprotect(byte[] blob, out byte[] result)
    {
        result = Array.Empty<byte>();
        var input = new DataBlob();
        var entropy = new DataBlob();
        var output = new DataBlob();
        var inHandle = GCHandle.Alloc(blob, GCHandleType.Pinned);
        var entropyHandle = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            input.Size = blob.Length;
            input.Data = inHandle.AddrOfPinnedObject();
            entropy.Size = Entropy.Length;
            entropy.Data = entropyHandle.AddrOfPinnedObject();
            if (!CryptUnprotectData(ref input, IntPtr.Zero, ref entropy,
                    IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out output))
                return false;
            result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return true;
        }
        finally
        {
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            if (inHandle.IsAllocated) inHandle.Free();
            if (entropyHandle.IsAllocated) entropyHandle.Free();
        }
    }
}
