using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Otium;

/// <summary>
/// His YouTube, through a browser where he is already signed in: he picks the account there and allows it, as on a television. No password comes near the app.
/// </summary>
public sealed class Account
{
    private sealed record Pass(string Client, string Secret, string Refresh, string Access, DateTime Until);
    private sealed record Answer(
        [property: JsonPropertyName("device_code")] string? Device, [property: JsonPropertyName("user_code")] string? Code,
        [property: JsonPropertyName("access_token")] string? Access, [property: JsonPropertyName("refresh_token")] string? Refresh,
        [property: JsonPropertyName("error")] string? Error, [property: JsonPropertyName("interval")] double? Interval, [property: JsonPropertyName("expires_in")] double? Lasts);

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly string place;
    private readonly Func<byte[], byte[]> close;
    private Pass? pass;
    private bool isAsking;
    private string? waiting;
    private static (string Id, string Secret)? name;
    private Task<string?>? renewing;

    /// <summary>`close` locks the file for this Windows account, `open` unlocks it.</summary>
    public Account(string place, Func<byte[], byte[]> close, Func<byte[], byte[]> open)
    {
        (this.place, this.close) = (place, close);
        try { pass = JsonSerializer.Deserialize<Pass>(open(File.ReadAllBytes(place))); }
        catch (Exception error) when (error is IOException or JsonException or System.Security.Cryptography.CryptographicException) { }
    }

    public bool IsIn => pass is not null;
    public bool IsAsking => isAsking;

    private void Keep(Pass? next)
    {
        pass = next;
        if (next is null) { File.Delete(place); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(place)!);
        File.WriteAllBytes(place, close(JsonSerializer.SerializeToUtf8Bytes(next)));
    }

    /// <summary>Null when there is no connection.</summary>
    private static async Task<Answer?> Post(string path, Dictionary<string, string> form)
    {
        try
        {
            using var got = await Client.PostAsync("https://oauth2.googleapis.com/" + path, new FormUrlEncodedContent(form));
            return JsonSerializer.Deserialize<Answer>(await got.Content.ReadAsStringAsync());
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    /// <summary>The name that YouTube's page for televisions gives itself to Google, read from that page so that it is never an old one.</summary>
    private static async Task<(string Id, string Secret)?> Name()
    {
        if (name is not null) return name;
        try
        {
            var tv = new Uri("https://www.youtube.com/tv");
            using var ask = new HttpRequestMessage(HttpMethod.Get, tv);
            ask.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (ChromiumStylePlatform) Cobalt/Version");
            using var got = await Client.SendAsync(ask);
            var path = Regex.Match(await got.Content.ReadAsStringAsync(), "<script\\s+id=\"base-js\"\\s+src=\"([^\"]+)\"");
            if (!path.Success) return null;
            var found = Regex.Match(await Client.GetStringAsync(new Uri(tv, path.Groups[1].Value)), "clientId:\"([^\"]+)\",[^\"]*?:\"([^\"]+)\"");
            return name = found.Success ? (found.Groups[1].Value, found.Groups[2].Value) : null;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { return null; }
    }

    /// <summary>Asks for the name before he clicks, so that the browser opens at once.</summary>
    public async Task Prepare() { if (!IsIn) await Name(); }

    /// <summary>
    /// Null when it went well or he said no, else what to tell him.
    /// A second click while Google still waits opens the same page again.
    /// </summary>
    public async Task<string?> SignIn(Action<string> show)
    {
        if (isAsking) { if (waiting is not null) show(waiting); return null; }
        isAsking = true;
        try
        {
            if (await Name() is not var (id, secret)
                || await Post("device/code", new() { ["client_id"] = id, ["scope"] = "http://gdata.youtube.com https://www.googleapis.com/auth/youtube-paid-content" }) is not { Device: { } device, Code: { } code } asked) return "The sign-in could not start.";
            waiting = "https://www.google.com/device?user_code=" + code;
            show(waiting);
            var end = DateTime.UtcNow.AddSeconds(asked.Lasts ?? 1800);
            while (DateTime.UtcNow < end)
            {
                await Task.Delay(TimeSpan.FromSeconds(asked.Interval ?? 5));
                if (await Post("token", new() { ["client_id"] = id, ["client_secret"] = secret, ["device_code"] = device, ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code" }) is not { } got) continue;
                if (got is { Access: { } access, Refresh: { } refresh }) { Keep(new(id, secret, refresh, access, DateTime.UtcNow.AddSeconds(got.Lasts ?? 3600))); return null; }
                if (got.Error == "access_denied") return null;
                if (got.Error is not ("authorization_pending" or "slow_down")) break;
            }
            return "Google did not finish the sign-in.";
        }
        finally { isAsking = false; waiting = null; }
    }

    /// <summary>What the page shows his things with. It lasts some hours, and is renewed here without him.</summary>
    public async Task<string?> Access(bool isStale = false)
    {
        if (pass is not { } had) return null;
        if (!isStale && had.Until > DateTime.UtcNow.AddMinutes(5)) return had.Access;
        renewing ??= Renew(had);
        try { return await renewing; } finally { renewing = null; }
    }

    private async Task<string?> Renew(Pass had)
    {
        // No connection: he stays signed in.
        if (await Post("token", new() { ["client_id"] = had.Client, ["client_secret"] = had.Secret, ["refresh_token"] = had.Refresh, ["grant_type"] = "refresh_token" }) is not { } got) return null;
        if (got.Access is { } access) Keep(had with { Access = access, Until = DateTime.UtcNow.AddSeconds(got.Lasts ?? 3600) });
        else if (got.Error == "invalid_grant") Keep(null); // He took the permission back.
        return got.Access;
    }

    /// <summary>Only this device forgets him. Telling Google to take the permission back could sign out his other devices too.</summary>
    public void SignOut() => Keep(null);
}
