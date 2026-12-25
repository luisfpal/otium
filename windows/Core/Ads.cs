using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Otium;

/// <summary>An ad the maker of a video put inside it, in seconds. Of is the length of the video it was measured on, or 0.</summary>
public sealed record Ad(double Start, double End, double Of);

/// <summary>Finds them in SponsorBlock, a public list kept by viewers (sponsor.ajay.app, CC BY-NC-SA 4.0).</summary>
public sealed class Ads(string[] categories)
{
    private sealed record Group(string VideoID, Segment[] Segments);
    private sealed record Segment(double[] segment, double VideoDuration);

    /// <summary>Null when there is no answer, an empty list when nobody marked an ad.</summary>
    public async Task<List<Ad>?> Find(string link)
    {
        if (Links.VideoId(link) is not { } video) return null;
        var wanted = Uri.EscapeDataString(JsonSerializer.Serialize(categories));
        try
        {
            using var answer = await Net.Client.GetAsync($"https://sponsor.ajay.app/api/skipSegments/{Hash(video)}?categories={wanted}&actionTypes=%5B%22skip%22%5D");
            if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) return [];
            return answer.IsSuccessStatusCode ? Read(await answer.Content.ReadAsStringAsync(), video) : null;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    /// <summary>The list is asked for a group of videos, so it never learns which one is watched.</summary>
    public static string Hash(string video) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(video)))[..5];

    public static List<Ad> Read(string answer, string video) =>
        JsonSerializer.Deserialize<Group[]>(answer, Shared.Json)!.Where(g => g.VideoID == video).SelectMany(g => g.Segments)
            .Where(s => s.segment is [var from, var to] && to > from).Select(s => new Ad(s.segment[0], s.segment[1], s.VideoDuration)).ToList();
}

public static class AdList
{
    /// <summary>Where to land when playing went from one moment to the next and met an ad. Jumping into one on purpose plays it.</summary>
    public static double? Landing(this IEnumerable<Ad> ads, double from, double to, double length)
    {
        if (to < from || to - from >= 3) return null;
        return ads.FirstOrDefault(ad => from <= ad.Start && to >= ad.Start && to < ad.End && (ad.Of == 0 || length == 0 || Math.Abs(ad.Of - length) < 2))?.End;
    }
}

public static class Net
{
    public static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };
}
