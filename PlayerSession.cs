using System.Security.Cryptography;
using System.Text;

sealed class RobloxAccessException(int status) : Exception(status switch
{
    401 => "Roblox session expired. Sign in to Player and reconnect.",
    403 => "Roblox denied access to this data.",
    429 => "Roblox rate limit. Retrying later.",
    _ => "Roblox HTTP " + status
})
{
    public int Status { get; } = status;
}

// Only Roblox Player's own store, unlocked by Windows for the current user.
// Never persist, display, log, or send the credential outside Roblox.
sealed class PlayerSession : IDisposable
{
    public static string CookiePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "LocalStorage", "RobloxCookies.dat");
    string cookie = "";
    public bool Load(string? path = null)
    {
        string value;
        try
        {
            using var file = new FileStream(path ?? CookiePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > 1024 * 1024) throw new Exception("Unexpected Roblox session file.");
            using var doc = JsonDocument.Parse(file);
            if (doc.RootElement.S("CookiesVersion") != "1") throw new Exception("Unsupported Roblox session format.");
            var encrypted = Convert.FromBase64String(doc.RootElement.S("CookiesData"));
            byte[] plain;
            try { plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser); }
            finally { CryptographicOperations.ZeroMemory(encrypted); }
            try { value = ExtractCookie(Encoding.UTF8.GetString(plain)); }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (FileNotFoundException) { Clear(); throw new Exception("Player session not found. Sign in to Roblox Player first."); }
        catch (DirectoryNotFoundException) { Clear(); throw new Exception("Player session not found. Sign in to Roblox Player first."); }
        catch (CryptographicException) { Clear(); throw new Exception("Windows could not unlock the Player session. Run ConBlox as the same Windows user as Roblox."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException)
        { Clear(); throw new Exception("Could not read the Player session. Reconnect after Roblox finishes signing in."); }
        catch { Clear(); throw; }
        bool changed = cookie != value;
        cookie = value; return changed;
    }
    internal static string ExtractCookie(string data)
    {
        var matches = Regex.Matches(data, @"(?:^|\t)\.ROBLOSECURITY\t([^;\r\n\t]+)(?:;|$)");
        var values = matches.Select(m => m.Groups[1].Value).Distinct().ToArray();
        if (values.Length != 1 || string.IsNullOrWhiteSpace(values[0]) || values[0].Any(c => c < 33 || c > 126))
            throw new Exception("No unambiguous signed-in Player session. Sign in to Roblox Player and reconnect.");
        return values[0];
    }
    internal static bool Allowed(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo == "" &&
        (uri.Host == "roblox.com" || uri.Host.EndsWith(".roblox.com", StringComparison.OrdinalIgnoreCase));
    public Task<JsonElement> Fetch(string url, object? post = null, System.Threading.CancellationToken cancellation = default)
    {
        if (cookie == "") throw new Exception("Connect the Player session first.");
        return ApiTransport.Send(url, post, cookie, cancellation);
    }
    public void ApplyToBrowser(Microsoft.Web.WebView2.Core.CoreWebView2CookieManager manager)
    {
        if (cookie == "") throw new Exception("Connect the Player session first.");
        var item = manager.CreateCookie(".ROBLOSECURITY", cookie, ".roblox.com", "/");
        item.IsSecure = true; item.IsHttpOnly = true;
        item.SameSite = Microsoft.Web.WebView2.Core.CoreWebView2CookieSameSiteKind.Lax;
        item.Expires = DateTime.MinValue; // Borrowed session, never a persistent login cookie.
        manager.AddOrUpdateCookie(item);
    }
    public void Clear() => cookie = "";
    public void Dispose() => Clear();
}
