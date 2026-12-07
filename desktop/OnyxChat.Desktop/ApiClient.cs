using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OnyxChat;

public sealed class UserPayload
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string Nickname { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string AvatarId { get; set; } = "steel";
    public string AvatarUrl { get; set; } = "";
    public string BannerUrl { get; set; } = "";
    public bool Creator { get; set; }
    public string Theme { get; set; } = "onyx";
    public string Banner { get; set; } = "amber";
    public string ChatBackground { get; set; } = "";
    public string ChatBackgroundUrl { get; set; } = "";
    public string Bio { get; set; } = "";
    public bool EmailVerified { get; set; }
    public bool TwoFactorEnabled { get; set; }
    public string Token { get; set; } = "";
    public string DeviceId { get; set; } = "";
}

public sealed class ApiResult
{
    public bool Ok { get; init; }
    public int Status { get; init; }
    public string Error { get; init; } = "";
    public string Message { get; init; } = "";
    public UserPayload? User { get; init; }
    public string DevCode { get; init; } = "";
    public int TtlMinutes { get; init; }
    public int RetryAfter { get; init; }
    public int AttemptsLeft { get; init; } = -1;
    public JsonElement Data { get; init; }

    public bool Unauthorized => Status == 401;
    public bool Network => Status == 0;

    public string Token => Data.ValueKind == JsonValueKind.Object
                           && Data.TryGetProperty("token", out var token)
                           && token.ValueKind == JsonValueKind.String
        ? token.GetString() ?? ""
        : "";

    public string DeleteToken => Data.ValueKind == JsonValueKind.Object
                                 && Data.TryGetProperty("deleteToken", out var token)
                                 && token.ValueKind == JsonValueKind.String
        ? token.GetString() ?? ""
        : "";

    public bool TwoFactorRequired => Data.ValueKind == JsonValueKind.Object
                                     && Data.TryGetProperty("twoFactorRequired", out var flag)
                                     && flag.ValueKind == JsonValueKind.True;

    public string Ticket => DataString("ticket");
    public string Secret => DataString("secret");
    public string OtpauthUrl => DataString("otpauthUrl");

    public IReadOnlyList<string> RecoveryCodes
    {
        get
        {
            if (Data.ValueKind != JsonValueKind.Object
                || !Data.TryGetProperty("recoveryCodes", out var list)
                || list.ValueKind != JsonValueKind.Array)
                return Array.Empty<string>();

            var result = new List<string>();
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                    result.Add(item.GetString() ?? "");
            }
            return result;
        }
    }

    private string DataString(string name)
        => Data.ValueKind == JsonValueKind.Object
           && Data.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
}

public sealed class ApiClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http;

    public ApiClient(string server)
    {
        Server = SessionStore.NormalizeServer(server);
        _http = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        })
        {
            Timeout = TimeSpan.FromSeconds(25),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("OnyxChat-Desktop/0.2");
    }

    public string Server { get; private set; }
    public string Token { get; set; } = "";

    public void SetServer(string server)
    {
        Server = SessionStore.NormalizeServer(server);
    }

    public string Absolute(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return path;
        return Server.TrimEnd('/') + "/" + path.TrimStart('/');
    }

    public Task<ApiResult> RegisterAsync(string email, string password, string nickname)
        => SendAsync(HttpMethod.Post, "/api/auth/register",
            new { email, password, nickname });

    public Task<ApiResult> ResendAsync(string email)
        => SendAsync(HttpMethod.Post, "/api/auth/register/resend", new { email });

    public Task<ApiResult> ConfirmAsync(string email, string code)
        => SendAsync(HttpMethod.Post, "/api/auth/register/confirm", new { email, code });

    public Task<ApiResult> LoginAsync(string email, string password)
        => SendAsync(HttpMethod.Post, "/api/auth/login", new { email, password });

    public Task<ApiResult> LoginTwoFactorAsync(string ticket, string code)
        => SendAsync(HttpMethod.Post, "/api/auth/login/2fa", new { ticket, code });

    public Task<ApiResult> SetupTwoFactorAsync()
        => SendAsync(HttpMethod.Post, "/api/auth/2fa/setup", new { }, auth: true);

    public Task<ApiResult> EnableTwoFactorAsync(string code)
        => SendAsync(HttpMethod.Post, "/api/auth/2fa/enable", new { code }, auth: true);

    public Task<ApiResult> DisableTwoFactorAsync(string password, string code)
        => SendAsync(HttpMethod.Post, "/api/auth/2fa/disable", new { password, code }, auth: true);

    public Task<ApiResult> RequestCodeAsync(string email)
        => SendAsync(HttpMethod.Post, "/api/auth/request-code", new { email });

    public Task<ApiResult> ResetPasswordAsync(string email, string code, string password)
        => SendAsync(HttpMethod.Post, "/api/auth/reset-password", new { email, code, password });

    public Task<ApiResult> ChangePasswordAsync(string currentPassword, string password)
        => SendAsync(HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword, password }, auth: true);

    public Task<ApiResult> MeAsync()
        => SendAsync(HttpMethod.Get, "/api/me", null, auth: true);

    public Task<ApiResult> PatchProfileAsync(object patch)
        => SendAsync(HttpMethod.Patch, "/api/me", patch, auth: true);

    public Task<ApiResult> RequestDeleteCodeAsync()
        => SendAsync(HttpMethod.Post, "/api/account/delete/request-code", new { }, auth: true);

    public Task<ApiResult> VerifyDeleteCodeAsync(string code)
        => SendAsync(HttpMethod.Post, "/api/account/delete/verify", new { code }, auth: true);

    public Task<ApiResult> DeleteAccountAsync(string deleteToken)
        => SendAsync(HttpMethod.Post, "/api/account/delete", new { deleteToken }, auth: true);

    public Task<ApiResult> SendAccountFeedbackAsync(string reason)
        => SendAsync(HttpMethod.Post, "/api/account/feedback", new { reason }, auth: true);

    public Task<ApiResult> RosterAsync()
        => SendAsync(HttpMethod.Get, "/api/roster", null, auth: true);

    public async Task<ApiResult> UploadMediaAsync(byte[] data, string contentType = "image/jpeg")
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Server + "/api/media");
            if (!string.IsNullOrWhiteSpace(Token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
            request.Content = new ByteArrayContent(data);
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);

            using var response = await _http.SendAsync(request).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            JsonElement root = default;
            var parsed = false;
            try
            {
                using var doc = JsonDocument.Parse(text);
                root = doc.RootElement.Clone();
                parsed = true;
            }
            catch
            {
                // не JSON
            }

            var ok = response.IsSuccessStatusCode && parsed &&
                     (!root.TryGetProperty("ok", out var okProp) || okProp.ValueKind != JsonValueKind.False);

            return new ApiResult
            {
                Ok = ok,
                Status = (int)response.StatusCode,
                Error = parsed ? Str(root, "error") : "server_error",
                Message = parsed ? Str(root, "message") : "",
                Data = root,
            };
        }
        catch (TaskCanceledException)
        {
            return new ApiResult { Ok = false, Status = 0, Error = "timeout" };
        }
        catch
        {
            return new ApiResult { Ok = false, Status = 0, Error = "network" };
        }
    }

    public string UploadedPath(ApiResult result)
        => result.Data.ValueKind == JsonValueKind.Object
           && result.Data.TryGetProperty("path", out var path)
           && path.ValueKind == JsonValueKind.String
            ? path.GetString() ?? ""
            : "";

    public Task<ApiResult> HistoryAsync(string? peer)
    {
        var path = string.IsNullOrWhiteSpace(peer)
            ? "/api/history"
            : "/api/history?peer=" + Uri.EscapeDataString(peer);
        return SendAsync(HttpMethod.Get, path, null, auth: true);
    }

    private async Task<ApiResult> SendAsync(
        HttpMethod method, string path, object? body, bool auth = false)
    {
        try
        {
            using var request = new HttpRequestMessage(method, Server + path);
            if (auth && !string.IsNullOrWhiteSpace(Token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
            if (body != null)
            {
                var json = JsonSerializer.Serialize(body, JsonOptions);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            using var response = await _http.SendAsync(request).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            JsonElement root = default;
            var parsed = false;
            try
            {
                using var doc = JsonDocument.Parse(text);
                root = doc.RootElement.Clone();
                parsed = true;
            }
            catch
            {
                // не JSON — обработаем как ошибку ниже
            }

            var ok = response.IsSuccessStatusCode && (!parsed ||
                !root.TryGetProperty("ok", out var okProp) || okProp.ValueKind != JsonValueKind.False);

            var error = parsed ? Str(root, "error") : "";
            if (!parsed && !response.IsSuccessStatusCode) error = "server_error";
            if (!ok && error.Length == 0) error = "server_error";

            UserPayload? user = null;
            if (parsed && ok)
            {
                try
                {
                    user = JsonSerializer.Deserialize<UserPayload>(root.GetRawText(), JsonOptions);
                }
                catch
                {
                    user = null;
                }
            }

            return new ApiResult
            {
                Ok = ok,
                Status = (int)response.StatusCode,
                Error = error,
                Message = parsed ? Str(root, "message") : "",
                User = user,
                DevCode = parsed ? Str(root, "devCode") : "",
                TtlMinutes = parsed ? Int(root, "ttlMinutes") : 0,
                RetryAfter = parsed ? Int(root, "retryAfter") : 0,
                AttemptsLeft = parsed ? Int(root, "attemptsLeft", -1) : -1,
                Data = root,
            };
        }
        catch (TaskCanceledException)
        {
            return new ApiResult { Ok = false, Status = 0, Error = "timeout" };
        }
        catch (HttpRequestException)
        {
            return new ApiResult { Ok = false, Status = 0, Error = "network" };
        }
        catch (Exception)
        {
            return new ApiResult { Ok = false, Status = 0, Error = "network" };
        }
    }

    private static string Str(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static int Int(JsonElement root, string name, int fallback = 0)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var number)
                ? number
                : fallback;

    public void Dispose() => _http.Dispose();
}
