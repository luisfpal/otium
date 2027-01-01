using System.Text.Json;
using Xunit;

namespace Otium;

public static class Here
{
    /// <summary>The repository, found from wherever the tests were built.</summary>
    public static readonly string Root = Find(AppContext.BaseDirectory);
    public static readonly string SharedFolder = Path.Combine(Root, "shared");
    public static T Read<T>(string name) => JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(SharedFolder, name)), Shared.Json)!;
    private static string Find(string folder) => Directory.Exists(Path.Combine(folder, "shared")) && Directory.Exists(Path.Combine(folder, "windows")) ? folder : Find(Path.GetDirectoryName(folder)!);
}

public class CoreTests
{
    private readonly Shared shared = new(Here.SharedFolder);

    private sealed record LinkCase(string Text, List<string> Links);
    [Fact] public void FindsTheLinksInAnyPastedText()
    {
        var cases = Here.Read<LinkCase[]>("links.json");
        Assert.True(cases.Length > 10);
        Assert.All(cases, one => Assert.Equal(one.Links, Links.Find(one.Text)));
    }

    private sealed record UpdateCase(byte[] Key, string List);
    [Fact] public void BelievesOnlyAListThatTheRightKeySigned()
    {
        var file = File.ReadAllText(Path.Combine(Here.SharedFolder, "update-case.json"));
        var one = Here.Read<UpdateCase>("update-case.json");
        var release = Release.Read(file, one.Key);
        Assert.Equal("Otium.zip", release.Files["windows"].Name);
        Assert.True(release.IsNewerThan("2.9.0") && release.IsNewerThan("2.0") && !release.IsNewerThan("2.10.0") && !release.IsNewerThan("3.0.0"));
        Assert.Throws<InvalidDataException>(() => Release.Read(file, Here.Read<UpdateCase>("updates.json").Key));
        Assert.Throws<InvalidDataException>(() => Release.Read(file.Replace(one.List, string.Concat("ez", one.List.AsSpan(2))), one.Key));
    }

    private sealed record NameCase(string Title, string File);
    [Fact] public void EveryTitleBecomesAFileName() => Assert.All(Here.Read<NameCase[]>("names.json"), one => Assert.Equal(one.File, Names.File(one.Title)));

    [Fact] public void ReadsEveryLineTheEnginePrints()
    {
        Assert.Equal(new OutputLine.Info("A | B: the film", "Blender", 635), OutputLine.Parse("OGI|635|Blender|A | B: the film"));
        Assert.Equal(new OutputLine.Info("Untimed", null, null), OutputLine.Parse("OGI|NA|NA|Untimed"));
        Assert.Equal(new OutputLine.Step("298", 1024, 4096), OutputLine.Parse("OG|298|1024|4096"));
        Assert.Equal(new OutputLine.Step("298", 1024, null), OutputLine.Parse("OG|298|1024|NA"));
        Assert.Equal(new OutputLine.Finished(@"C:\a | b.mp4"), OutputLine.Parse(@"OGF|C:\a | b.mp4"));
        Assert.Null(OutputLine.Parse("WARNING: something"));
    }

    [Fact] public void VideoProgressNeverGoesBackWhenTheSoundStarts()
    {
        var line = new ProgressLine(Kind.Video);
        var steps = new[] { ("v", 50), ("v", 100), ("a", 0), ("a", 50), ("a", 100) }.Select(one => line.Update(new(one.Item1, one.Item2, 100))).ToList();
        Assert.Equal(steps.Order(), steps);
        Assert.Equal(1, steps[^1]);
    }

    [Fact] public void FailuresAreExplainedInOneSentence()
    {
        Assert.Equal("This video is private.", shared.Explain("ERROR: Private video. Sign in").Message);
        Assert.True(shared.Explain("ERROR: nsig extraction failed").EngineMayBeOld);
        // Its own page still plays what YouTube refuses the app. A private video plays nowhere.
        Assert.True(shared.Explain("ERROR: [youtube] x: Sign in to confirm you’re not a bot.").IsForPage);
        Assert.False(shared.Explain("ERROR: Private video. Sign in").IsForPage);
    }

    /// <summary>As the engine writes them. Windows says it in its own language, and only the number is always the same.</summary>
    [Theory]
    [InlineData("ERROR: [youtube] x: Unable to download API page: <urlopen error [Errno 11001] getaddrinfo failed>")]
    [InlineData("ERROR: unable to download video data: HTTPSConnection(host='a', port=443): Failed to establish a new connection: [WinError 10061] Es konnte keine Verbindung hergestellt werden")]
    [InlineData("ERROR: unable to download video data: <urlopen error [WinError 10051] A socket operation was attempted to an unreachable network>")]
    [InlineData("ERROR: unable to download video data: ('Connection aborted.', ConnectionResetError(10054, 'An existing connection was forcibly closed by the remote host', None, 10054, None))")]
    [InlineData("ERROR: unable to download video data: [WinError 10060] A connection attempt failed because the connected party did not properly respond")]
    [InlineData("ERROR: 1048576 bytes read, 52428800 more expected")]
    public void ALostConnectionIsKnownInAnyWords(string said) => Assert.Equal("No connection.", shared.Explain(said).Message);

    [Fact] public void PlaylistsInsideChannelsAreFlattened()
    {
        var list = Engine.ParseEntries("""{"title":"C","entries":[{"title":"Videos","entries":[{"url":"https://www.youtube.com/watch?v=aqz-KE-bpKQ","title":"A","duration":61.0}]},{"url":"https://www.youtube.com/shorts/NxYEzbbpk-4","title":"B"}]}""")!;
        Assert.Equal("C", list.Title);
        Assert.Equal(["A", "B"], list.Entries.Select(entry => entry.Title));
        Assert.Equal(61, list.Entries[0].Seconds);
    }

    /// <summary>The Wi-Fi of a hotel answers every question with its own page.</summary>
    [Fact] public void APageInsteadOfAnAnswerIsNoTrouble()
    {
        Assert.Null(Engine.ParseStream("<html>Welcome!</html>"));
        Assert.Null(Engine.ParseEntries("<html>Welcome!</html>"));
        Assert.Null(Engine.ParseEntries(""));
    }

    [Fact] public void AutomaticCaptionsBecomeOneLineAtATime()
    {
        var cues = Cue.Read("""{"events":[{"tStartMs":0,"dDurationMs":9000,"id":1},{"tStartMs":100,"dDurationMs":4000,"segs":[{"utf8":"This"},{"utf8":" is","tOffsetMs":200}]},{"tStartMs":2000,"dDurationMs":10,"aAppend":1,"segs":[{"utf8":"\n"}]},{"tStartMs":2100,"dDurationMs":3000,"segs":[{"utf8":"a three"}]}]}""");
        Assert.Equal([new Cue(100, 2100, "This is"), new Cue(2100, 5100, "a three")], cues);
        Assert.Equal(["This is", "a three", null], new long[] { 1000, 3000, 6000 }.Select(at => Cue.Said(cues, at)));
    }

    [Fact] public void TwoVoicesAtOnceStayTogether()
    {
        var cues = Cue.Read("""{"events":[{"tStartMs":0,"dDurationMs":900,"segs":[{"utf8":"A"}]},{"tStartMs":0,"dDurationMs":900,"segs":[{"utf8":"B"}]},{"tStartMs":500,"dDurationMs":900,"segs":[{"utf8":"C"}]}]}""");
        Assert.Equal("A\nB", Cue.Said(cues, 100));
        Assert.Equal("C", Cue.Said(cues, 600));
    }

    [Fact] public async Task AnAnswerIsUsedAgainAndTheNextOneIsThereBeforeHeWantsIt()
    {
        List<string> questions = [];
        var now = DateTime.UtcNow;
        var asked = new Asked(async (link, _) =>
        {
            questions.Add(link);
            var count = questions.Count;
            await Task.Yield();
            return link == "gone" ? throw new DownloadFailure("Gone.", false) : new Stream($"{link} {count}", link, null, null, link == "live", [], []);
        }, () => now);
        async Task<string> Of(string link) => (await asked.Of(link, default)).Address;
        Assert.Equal("a 1", await Of("a"));
        Assert.Equal("a 1", await Of("a"));
        asked.Ahead("b");
        Assert.Equal("b 2", await Of("b"));
        asked.Ahead("b");
        Assert.Equal(["a", "b"], questions);
        // What went wrong ahead of time is asked again, and said.
        asked.Ahead("gone");
        await Assert.ThrowsAsync<DownloadFailure>(() => Of("gone"));
        Assert.Equal(4, questions.Count);
        // A refused answer is asked again once in silence, not forever.
        Assert.True(asked.Forget("b"));
        now += TimeSpan.FromMinutes(2);
        Assert.True(asked.Forget("a"));
        Assert.False(asked.Forget("a"));
        Assert.Equal("a 5", await Of("a"));
        Assert.False(asked.Forget("a"));
        now += TimeSpan.FromHours(4);
        Assert.Equal("a 6", await Of("a"));
    }

    [Fact] public void TheSpokenLanguageComesFirst()
    {
        static string Form(string name) => $$"""[{"ext":"vtt","url":"https://a/v","name":"{{name}}"},{"ext":"json3","url":"https://a/{{name}}","name":"{{name}}"}]""";
        var stream = Engine.ParseStream($$"""
            {"title":"T","language":"en-US","subtitles":{"ar":{{Form("Arabic")}},"en":{{Form("English")}},"live_chat":[]},"automatic_captions":{"en-orig":{{Form("Heard")}},"fr":{{Form("Translated")}}},
            "formats":[{"vcodec":"none","height":90},{"manifest_url":"https://a/hls/x"},{"url":"https://a/1","vcodec":"avc1","height":720},{"url":"https://a/2","vcodec":"av01","height":1080},{"url":"https://a/3","vcodec":"vp9","height":720}]}
            """)!;
        Assert.Equal([1080, 720], stream.Qualities);
        Assert.Equal(["youtube en", "youtube en automatic", "youtube ar"], stream.Captions.Select(caption => caption.Id));
    }

    [Fact] public void ADubIsNotTheLanguageThatIsSpoken()
    {
        static string[] Heard(string? spoken, params string[] languages) => [.. Engine.ParseStream(JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["language"] = spoken, ["formats"] = new[] { new { manifest_url = "https://a/hls/x" } },
            ["automatic_captions"] = languages.ToDictionary(one => one + "-orig", one => new[] { new { ext = "json3", url = "https://a/" + one, name = one } }),
        }))!.Captions.Select(caption => caption.Id)];
        Assert.Equal(["youtube en automatic"], Heard("en-US", "ar", "de", "en", "fr"));
        Assert.Equal(["youtube pt automatic"], Heard("en", "pt"));
        Assert.Equal(["youtube pt automatic"], Heard(null, "pt"));
    }

    private sealed record QueueCase(string Items, string Now, Repeat Repeat, bool Auto, string? Put);
    [Fact] public void WhatPlaysNext()
    {
        var cases = Here.Read<JsonElement>("queue.json").GetProperty("cases").EnumerateArray().ToList();
        Assert.True(cases.Count > 5);
        foreach (var one in cases)
        {
            var given = one.Deserialize<QueueCase>(Shared.Json)!;
            var queue = new Queue { Repeat = given.Repeat }.Play(given.Now, given.Items.Select(letter => letter.ToString())).PlayNext((given.Put ?? "").Select(letter => letter.ToString()));
            if (one.TryGetProperty("previous", out var previous)) Assert.True(previous.GetString() == queue.Previous(), one.ToString());
            else Assert.True(one.GetProperty("next").GetString() == queue.Next(given.Auto), one.ToString());
        }
    }

    [Fact] public void ShufflePlaysEverythingOnceAndComesBackToTheSameOrder()
    {
        var items = Enumerable.Range(1, 50).Select(number => $"{number}").ToList();
        var queue = new Queue().Play("7", items).Shuffle(true);
        Assert.Equal("7", queue.Items[0]);
        Assert.Equal(items.Order(), queue.Items.Order());
        Assert.NotEqual(items, queue.Items);
        Assert.Equal(items, queue.Shuffle(false).Items);
    }

    private sealed record Moment(string Why, double From, double To, double? Lands);
    private sealed record AdsCase(string Video, string Hash, double Length, JsonElement Answer, Moment[] Moments);
    [Fact] public void SkipsAnAdOnlyWhenPlayingRunsIntoIt()
    {
        var file = Here.Read<AdsCase>("ads.json");
        var ads = Ads.Read(file.Answer.ToString(), file.Video);
        Assert.Equal(3, ads.Count);
        Assert.All(file.Moments, moment => Assert.Equal(moment.Lands, ads.Landing(moment.From, moment.To, file.Length)));
        Assert.Equal(file.Hash, Ads.Hash(file.Video));
    }

    [Fact] public void FindsTheChecksumOfOneFile() => Assert.Equal("bb", EngineUpdate.Checksum("yt-dlp_win.zip", "aa  yt-dlp\nbb  yt-dlp_win.zip\r\ncc  yt-dlp_win.zip.sig\n"));

    /// <summary>As YouTube sends it: twenty lines of dubbed sound and of subtitles come before the first picture.</summary>
    private static string YouTubesList()
    {
        var far = "https://example.com/" + new string('x', 1200);
        string Sound(string group, string language, string name) => $"#EXT-X-MEDIA:URI=\"{far}\",TYPE=AUDIO,GROUP-ID=\"{group}\",LANGUAGE=\"{language}\",NAME=\"{name}\",DEFAULT=NO,AUTOSELECT=YES";
        string Picture(string codec, int width, int height, string group) => $"#EXT-X-STREAM-INF:BANDWIDTH={height * 900},CODECS=\"{codec},mp4a.40.2\",RESOLUTION={width}x{height},AUDIO=\"{group}\",SUBTITLES=\"vtt\",CLOSED-CAPTIONS=NONE\n{far}/{codec}{height}";
        return string.Join('\n', ["#EXTM3U", "#EXT-X-INDEPENDENT-SEGMENTS",
            .. new[] { "233", "234" }.SelectMany(group => new[] { Sound(group, "ar", "العربية - dubbed"), Sound(group, "es", "Español - dubbed"), Sound(group, "en-US", "American English - original") }),
            $"#EXT-X-MEDIA:URI=\"{far}\",TYPE=SUBTITLES,GROUP-ID=\"vtt\",LANGUAGE=\"ar\",NAME=\"العربية\",DEFAULT=NO,AUTOSELECT=YES",
            Picture("avc1.4D4015", 426, 240, "233"), Picture("avc1.4D401E", 640, 360, "234"), Picture("avc1.64002A", 1920, 1080, "234"), Picture("vp09.00.41.08", 1920, 1080, "234"), Picture("vp09.00.50.08", 3840, 2160, "234")]);
    }

    [Fact] public void VlcSeesWhatTheListIsAndTheFirstSoundIsTheRealOne()
    {
        var all = Master.Fit(YouTubesList(), 0).Split('\n');
        Assert.Equal(["#EXTM3U", "#EXT-X-VERSION:6"], all[..2]);
        var sounds = all.Where(line => line.StartsWith("#EXT-X-MEDIA")).ToList();
        Assert.Equal(3, sounds.Count);
        Assert.Contains("original", sounds[0]);
        Assert.Contains("DEFAULT=YES", sounds[0]);
        Assert.All(sounds.Skip(1), line => Assert.Contains("DEFAULT=NO", line));
        Assert.DoesNotContain(all, line => line.Contains("SUBTITLES"));
        var pictures = all.Where(line => line.StartsWith("#EXT-X-STREAM-INF")).ToList();
        Assert.Equal(["426x240", "640x360", "1920x1080", "3840x2160"], pictures.Select(line => line.Split("RESOLUTION=")[1].Split(',')[0]));
        Assert.All(pictures, line => Assert.Contains("AUDIO=\"234\"", line));
        Assert.Contains("avc1", pictures[2]);
    }

    [Fact] public void TheChosenQualityIsTheTallestOneLeft()
    {
        static int Count(string list) => list.Split("#EXT-X-STREAM-INF").Length - 1;
        Assert.Equal(2, Count(Master.Fit(YouTubesList(), 360)));
        Assert.Equal(1, Count(Master.Fit(YouTubesList(), 144)));
        Assert.Equal("#EXTM3U\n#EXTINF:5,\na.ts", Master.Fit("#EXTM3U\n#EXTINF:5,\na.ts", 360));
    }

    [Fact] public void ThePictureHasItsOwnSizeAndNotThatOfItsRoom()
    {
        var sizes = Master.Sizes(YouTubesList());
        Assert.Equal((640, 360), Master.RealSize((674, 386), sizes));
        Assert.Equal((1920, 1080), Master.RealSize((1920, 1088), sizes));
        Assert.Equal((1080, 1920), Master.RealSize((1090, 1922), sizes));
        Assert.Equal((720, 576), Master.RealSize((720, 576), []));
    }

    /// <summary>He signed in once: the app still knows it after a restart, the file is locked, and leaving takes it off the disk.</summary>
    [Fact] public async Task ASignInOutlivesTheAppAndLeavesWithHim()
    {
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        static byte[] Turn(byte[] data) => [.. data.Select(one => (byte)~one)];
        Assert.False(new Account(file, Turn, Turn).IsIn);
        File.WriteAllBytes(file, Turn(System.Text.Encoding.UTF8.GetBytes($$"""{"Client":"a","Secret":"b","Refresh":"","Access":"still good","Until":"{{DateTime.UtcNow.AddHours(2):O}}"}""")));
        var account = new Account(file, Turn, Turn);
        Assert.True(account.IsIn);
        Assert.Equal("still good", await account.Access());
        account.SignOut();
        Assert.False(account.IsIn || File.Exists(file));
    }
}
