using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Otium;

/// <summary>A channel he follows.</summary>
public sealed record Channel(string Link, string Title, string? Picture)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Id => Link.TrimEnd('/').Split('/')[^1];
}

/// <summary>YouTube's own pages, for finding things. Watching happens in the app's player.</summary>
public partial class YouTubeView : UserControl
{
    private const string First = "https://www.youtube.com/";

    /// <summary>One of his playlists on YouTube, and whether the video is in it.</summary>
    private sealed record HisList(string Id, string Title, bool On);
    private sealed record Marks(string Id, HisList[]? Lists, string? Problem);
    private sealed record Tap(string? Link, string? Keep, string? List, string? Mark, Marks? Marks, About? About, string? Title, Tap[]? Items, Channel[]? Channels, bool Stale, Film[]? After, string? Say);

    private readonly string folder, script;
    private NativeWebView? page;
    /// <summary>It can be spoken to.</summary>
    private bool isReady;
    private IntPtr view;
    private DateTime refused;
    private TaskCompletionSource<VideoList?>? reading;
    private readonly Account account;
    private bool hasLooked, isSent;
    private string? problem;
    private DateTime channelsAsked;
    /// <summary>The one video that may play in the page, because the app could not get it.</summary>
    private string? allowed;
    private List<string> kept = [], beingRead = [], saved = [];

    /// <summary>With the videos that stand below it on the page.</summary>
    public event Action<string, string?, IReadOnlyList<Film>>? VideoChosen;
    public event Action<string, string?>? Kept;
    public event Action<string, string?>? ListChosen;
    public event Action? SaveAsked, AccountChanged;
    /// <summary>One sentence for the top of the window.</summary>
    public event Action<string>? Said;

    private Window Home => (Window)TopLevel.GetTopLevel(this)!;

    public YouTubeView(string folder, string script)
    {
        (this.folder, this.script) = (folder, script);
        account = new(Path.Combine(folder, "account"), data => data, data => data);
        InitializeComponent();
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += ConnectionChanged;
        try { Channels = JsonSerializer.Deserialize<Channel[]>(File.ReadAllText(Followed), Shared.Json) ?? []; }
        catch (Exception error) when (error is IOException or JsonException) { }
        ShowWaiting(0);
        ShowPlace();
        Explain(null);
    }

    public bool IsSignedIn => account.IsIn;
    private string Skipped => Path.Combine(folder, "no-sign-in");
    /// <summary>Until he signs in or says that he does not want to. A video that he sent here comes first.</summary>
    private bool IsWelcoming => hasLooked && !IsSignedIn && !isSent && !File.Exists(Skipped);
    /// <summary>The channels he follows, kept so that they are there before YouTube is.</summary>
    public IReadOnlyList<Channel> Channels { get; private set; } = [];
    private string Followed => Path.Combine(folder, "channels.json");

    private void Keep(Channel[] found)
    {
        Channels = found;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Followed, JsonSerializer.Serialize(found, Shared.Json));
        AccountChanged?.Invoke();
    }

    private string? List => Address is { } address && Links.Find(address.ToString()).FirstOrDefault() is { } link && link.Contains("/playlist?") ? link : null;

    /// <summary>Opens the first page the first time it is needed.</summary>
    public Task Start()
    {
        if (page is not null) return Task.CompletedTask;
        page = new NativeWebView();
        page.EnvironmentRequested += (_, e) =>
        {
            e.EnableDevTools = false;
            if (e is GtkWebViewEnvironmentRequestedEventArgs here) (here.BaseDataDirectory, here.BaseCacheDirectory) = (Path.Combine(folder, "page"), Path.Combine(folder, "page", "cache"));
        };
        page.AdapterCreated += (_, e) =>
        {
            // The page's script speaks to "otium", as on Android.
            view = ((IGtkWebViewPlatformHandle)e.TryGetPlatformHandle()!).WebKitWebView;
            WebKit.Prepare(view, $"if(location.hostname.endsWith('youtube.com')&&window===top){{window.otium={{postMessage:text=>window.invokeCSharpAction(text)}};{script}\n}}", Look.IsDark);
            WebKit.Watch(view, () => Dispatcher.UIThread.Post(Moved));
            isReady = true;
        };
        page.AdapterDestroyed += (_, _) => isReady = false;
        page.WebMessageReceived += (_, e) => { if (IsYouTube(Address) && e.Body is { } said) Hear(JsonSerializer.Deserialize<Tap>(said, Shared.Json)!); };
        page.NavigationStarted += (_, e) =>
        {
            if (e.Request is not { } to || to.Scheme == "about") return;
            void Refuse() { e.Cancel = true; refused = DateTime.UtcNow; }
            // YouTube's own buttons for signing in lead to the same place as ours. It also asks quietly whether someone is in, and that is nobody's click.
            if (to.Host == "accounts.google.com") { Refuse(); if (!IsSignedIn && !to.Query.Contains("passive=true")) Dispatcher.UIThread.Post(SignIn); }
            else if (Links.Find(to.AbsoluteUri).FirstOrDefault() is { } link && !Links.IsList(link))
            {
                if (link == allowed && to.Fragment == "#otium") return;
                Refuse(); VideoChosen?.Invoke(link, null, []);
            }
            else if (!IsAllowed(to)) Refuse();
        };
        page.NewWindowRequested += (_, e) => { e.Handled = true; if (e.Request is { } to && IsAllowed(to)) page.Navigate(to); };
        page.NavigationCompleted += async (_, e) =>
        {
            if (e.IsSuccess) await Arrived();
            else if (DateTime.UtcNow - refused > TimeSpan.FromSeconds(1)) Explain(System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Any(one => one.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && one.GetIPProperties().GatewayAddresses.Count > 0) ? "YouTube did not answer." : "No connection.");
        };
        Room.Child = page;
        page.Navigate(new(First));
        _ = account.Prepare();
        return Task.CompletedTask;
    }

    /// <summary>Where the page is. The web view itself does not notice when YouTube changes its page without loading one.</summary>
    private Uri? Address => isReady ? WebKit.Address(view) : null;

    private void Moved()
    {
        ShowPlace();
        // Anything that gets past the page's own script.
        if (Address is { Fragment: not "#otium" } to && Links.Find(to.AbsoluteUri).FirstOrDefault() is { } link && !Links.IsList(link) && link != allowed)
        {
            page!.GoBack();
            VideoChosen?.Invoke(link, null, []);
        }
    }

    private static bool IsYouTube(Uri? address) => address is not null && (address.Host == "youtube.com" || address.Host.EndsWith(".youtube.com"));

    private static bool IsAllowed(Uri address) => address.Scheme == "https" && (IsYouTube(address) || address.Host is "youtu.be" or "google.com" || address.Host.EndsWith(".google.com") || address.Host.Contains(".google."));

    private async Task Arrived()
    {
        Explain(null);
        hasLooked = true;
        ShowPlace();
        if (!IsYouTube(Address)) return;
        Speak();
        Mark();
        await Introduce();
    }

    /// <summary>The page is given his pass and draws his own things with it.</summary>
    private async Task Introduce(bool isStale = false)
    {
        var pass = await account.Access(isStale);
        // One failed request does not make him a stranger.
        for (var wait = 1; wait <= 3 && pass is null && account.IsIn; wait++) { await Task.Delay(wait * 2000); pass = await account.Access(); }
        if (pass is null && account.IsIn) return;
        if (isStale) { if (pass is null) return; channelsAsked = default; }
        if (!isReady) return;
        await page!.InvokeScript($"window.otiumPage?.pass({JsonSerializer.Serialize(pass)})");
        if (reading is not null) await page!.InvokeScript("void window.otiumPage.read()");
        if (pass is not null && marking is { Lists: null }) AskLists();
        if (pass is not null && What is { Like: null }) AskAbout();
        if (!IsSignedIn)
        {
            channelsAsked = default;
            if (Channels.Count > 0) Keep([]);
        }
        else if (DateTime.UtcNow - channelsAsked > TimeSpan.FromHours(1))
        {
            channelsAsked = DateTime.UtcNow;
            await page!.InvokeScript("void window.otiumPage.channels()");
        }
    }

    private void Hear(Tap tap)
    {
        if (tap.Stale) _ = Introduce(isStale: true);
        static string? Clean(string? link) => link is null ? null : Links.Find(link).FirstOrDefault();
        var title = string.IsNullOrEmpty(tap.Title) ? null : tap.Title;
        if (Clean(tap.Link) is { } link) VideoChosen?.Invoke(link, title, [.. (tap.After ?? []).Select(one => Clean(one.Link) is { } next ? new Film(next, one.Title ?? "") : null).OfType<Film>()]);
        if (tap.Say is { } sentence) Said?.Invoke(tr(sentence));
        if (Clean(tap.Keep) is { } keep) Kept?.Invoke(keep, title);
        if (Clean(tap.List) is { } list) ListChosen?.Invoke(list, title);
        if (Clean(tap.Mark) is { } marked) { var menu = MarkMenu(marked, title); Look.Open(menu, this, PlacementMode.Pointer); }
        if (tap.Marks is { } marks) HearMarks(marks);
        if (tap.About is { } said) HearAbout(said);
        // Nothing found means that YouTube changed its page sooner than that he left every channel.
        if (tap.Channels?.Select(one => Clean(one.Link) is { } whole ? one with { Link = whole } : null).OfType<Channel>().ToArray() is { Length: > 0 } found) Keep(found);
        if (tap.Items is null) return;
        var entries = tap.Items.Select(item => Clean(item.Link) is { } one ? new Entry(one, item.Title, null, null) : null).OfType<Entry>().ToList();
        reading?.TrySetResult(entries.Count == 0 ? null : new(title, entries));
    }

    // The video that plays

    public sealed record Maker(string Id, bool On, string? Title);
    public sealed record About(string Id, string? Like, Maker? Channel, string? Problem, string? Next);
    /// <summary>What he thinks of the video that plays, and whether he follows who made it. YouTube says it, so there is no Like until then.</summary>
    public About? What { get; private set; }
    public event Action? WhatChanged;

    public void LookAt(string? link)
    {
        var id = link is null ? null : Links.VideoId(link);
        if (id == What?.Id && (id is null || What?.Like is not null || isAskedFor == (id, IsSignedIn))) return;
        if (id != What?.Id) { wish = null; What = id is null ? null : new(id, null, null, null, null); WhatChanged?.Invoke(); }
        isAskedFor = (id, IsSignedIn);
        if (id is not null && IsSignedIn) AskAbout();
    }
    private (string?, bool) isAskedFor;

    private async void AskAbout()
    {
        if (What is not { } now) return;
        if (!isReady) await Start(); else Tell($"window.otiumPage?.about({JsonSerializer.Serialize(now.Id)})");
    }

    /// <summary>LIKE or DISLIKE. The same again takes it back.</summary>
    public void Rate(string how)
    {
        if (What is not { } now) return;
        var next = Liking == how ? "INDIFFERENT" : how;
        if (now.Like is null) { wish = next; WhatChanged?.Invoke(); AskAbout(); return; }
        TellRate(now, next);
    }

    private void TellRate(About now, string how)
    {
        What = now with { Like = how };
        WhatChanged?.Invoke();
        Tell($"window.otiumPage?.rate({JsonSerializer.Serialize(now.Id)},{JsonSerializer.Serialize(how)})");
    }

    /// <summary>What he tapped before YouTube said how things are. It is told as soon as YouTube has.</summary>
    private string? wish;
    public string? Liking => wish ?? What?.Like;

    private void HearAbout(About said)
    {
        // Asked twice, the second answer may be older than what he clicked since the first.
        if (said.Id != What?.Id || (What.Like is not null && said.Problem is null)) return;
        var wanted = wish;
        wish = null;
        What = said;
        WhatChanged?.Invoke();
        if (said.Problem is not null) Said?.Invoke(tr(said.Problem));
        else if (wanted is not null && said.Like is not null && wanted != said.Like) TellRate(said, wanted);
    }

    /// <summary>"Liked videos" in the menu and the thumb are one thing.</summary>
    private void Agree()
    {
        if (What is not { Like: { } like } now || now.Id != marking?.Id || marking.Lists?.FirstOrDefault(one => one.Id == "LL") is not { } liked || liked.On == (like == "LIKE")) return;
        What = now with { Like = liked.On ? "LIKE" : "INDIFFERENT" };
        WhatChanged?.Invoke();
    }

    public void Follow()
    {
        if (What is not { Channel: { } maker } now) return;
        What = now with { Channel = maker with { On = !maker.On } };
        WhatChanged?.Invoke();
        if (maker.On) Keep([.. Channels.Where(one => one.Id != maker.Id)]);
        TellFollow(now.Id, maker.Id, !maker.On, maker.Title);
    }

    /// <summary>From the list at the left, without watching anything of theirs.</summary>
    public async void Follow(Channel channel, bool on)
    {
        var others = Channels.Where(one => one.Id != channel.Id);
        Keep(on ? [.. others, channel] : [.. others]);
        if (What is { Channel: { } maker } now && maker.Id == channel.Id) { What = now with { Channel = maker with { On = on } }; WhatChanged?.Invoke(); }
        await Start();
        TellFollow("", channel.Id, on, channel.Title);
    }

    private void TellFollow(string video, string channel, bool on, string? title) => Tell($"window.otiumPage?.follow({JsonSerializer.Serialize(video)},{JsonSerializer.Serialize(channel)},{(on ? "true" : "false")},{JsonSerializer.Serialize(title ?? "")})");

    /// <summary>The page speaks his language too.</summary>
    public void Speak() => Tell($"window.otiumPage?.speak({JsonSerializer.Serialize(Tongue.Language)},{JsonSerializer.Serialize(Tongue.Words)})");

    // His playlists on YouTube

    /// <summary>The video he is putting in his playlists, and the menu for that. The lists come from YouTube.</summary>
    private sealed class Marking(string id, ContextMenu menu) { public string Id => id; public ContextMenu Menu => menu; public HisList[]? Lists; public string? Problem, Made; }
    private Marking? marking;

    /// <summary>Likes a video and puts it in his playlists. The menu fills as YouTube answers.</summary>
    public ContextMenu MarkMenu(string link, string? title)
    {
        marking = new(Links.VideoId(link)!, Look.Menu());
        if (IsSignedIn) AskLists();
        ShowMarks();
        return marking.Menu;
    }

    private async void AskLists()
    {
        if (marking is not { } now) return;
        // Without a page yet, the first one asks again as it arrives.
        if (!isReady) await Start(); else Tell($"window.otiumPage?.marks({JsonSerializer.Serialize(now.Id)})");
    }

    private void Tell(string script) { if (isReady) _ = page!.InvokeScript("void " + script); }

    private void ShowMarks()
    {
        if (marking is not { } now) return;
        var rows = now.Menu.Items;
        rows.Clear();
        rows.Add(Look.Heading(tr("Add to a playlist")));
        if (!IsSignedIn) { rows.Add(Look.Do(tr("Sign in to YouTube"), SignIn, icon: "person")); return; }
        if (now.Problem is not null) rows.Add(Look.Heading(tr(now.Problem)));
        if (now.Lists is null) { rows.Add(now.Problem is null ? Look.Heading(tr("One moment…")) : Look.Do(tr("Try again"), () => { now.Problem = null; AskLists(); })); return; }
        foreach (var one in now.Lists)
        {
            var row = Look.Do(one.Title, () => Put(one), one.On);
            row.StaysOpenOnClick = true;
            rows.Add(row);
        }
        rows.Add(Look.Do(tr("New playlist"), Make, icon: "add"));
    }

    /// <summary>Shown at once. YouTube says so if it did not take it, and then the truth is asked for.</summary>
    private void Put(HisList one)
    {
        if (marking is not { Lists: { } lists } now) return;
        now.Problem = null;
        now.Lists = [.. lists.Select(other => other.Id == one.Id ? other with { On = !one.On } : other)];
        Agree();
        Tell($"window.otiumPage?.put({JsonSerializer.Serialize(now.Id)},{JsonSerializer.Serialize(one.Id)},{(one.On ? "false" : "true")})");
        ShowMarks();
    }

    private async void Make()
    {
        if (marking is not { } now || await NameWindow.Ask(Home, tr("New playlist"), "", tr("Create")) is not { } name) return;
        now.Made = name.Trim();
        Tell($"window.otiumPage?.make({JsonSerializer.Serialize(now.Id)},{JsonSerializer.Serialize(now.Made)})");
    }

    private void HearMarks(Marks marks)
    {
        if (marking is not { } now || now.Id != marks.Id) return;
        // The menu is gone by the time a new list is there.
        if (now.Made is { } made) { Said?.Invoke(marks.Problem is { } why ? tr(why) : tr("Added to {}", made)); now.Made = null; }
        else if (marks.Problem is { } problem && !now.Menu.IsOpen) Said?.Invoke(tr(problem));
        (now.Lists, now.Problem) = (marks.Lists, marks.Problem);
        Agree();
        ShowMarks();
    }

    /// <summary>Opens a playlist that only he can see and reads it from the page, down to its end.</summary>
    public async Task<VideoList?> Read(string list)
    {
        if (!IsSignedIn || !list.Contains("/playlist") || reading is not null) return null;
        reading = new();
        try
        {
            Go(list);
            return await reading.Task.WaitAsync(TimeSpan.FromMinutes(10));
        }
        catch (TimeoutException) { return null; }
        finally { reading = null; }
    }

    /// <summary>The videos that wait to be saved, whose buttons show a tick.</summary>
    public void ShowWaiting(int count, IEnumerable<string>? links = null, IEnumerable<string>? lists = null, IEnumerable<string>? had = null)
    {
        SaveSome.Content = tr("Save {}", count);
        SaveSome.IsVisible = count > 0;
        var now = (links ?? []).Select(Links.VideoId).OfType<string>().ToList();
        var reads = (lists ?? []).Select(link => System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["list"]).OfType<string>().ToList();
        var his = (had ?? []).Select(Links.VideoId).OfType<string>().ToList();
        if (now.SequenceEqual(kept) && reads.SequenceEqual(beingRead) && his.SequenceEqual(saved)) return;
        (kept, beingRead, saved) = (now, reads, his);
        Mark();
    }

    private void Mark() { if (isReady) _ = page!.InvokeScript($"window.otiumPage?.keep({JsonSerializer.Serialize(kept)},{JsonSerializer.Serialize(saved)});window.otiumPage?.busy({JsonSerializer.Serialize(beingRead)})"); }

    private void ShowPlace()
    {
        BackButton.IsEnabled = isReady && WebKit.CanGoBack(view);
        SaveAll.IsVisible = !(List is null);
        Person.IsVisible = !(IsSignedIn || IsWelcoming);
        ShowRoom();
    }

    /// <summary>It loads by itself once there is a connection again.</summary>
    private void ConnectionChanged(object? sender, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e) => Dispatcher.UIThread.Post(async () =>
    {
        await Task.Delay(1500);
        if (e.IsAvailable && problem == "No connection.") page?.Refresh();
    });

    private void Explain(string? text, string button = "Try again")
    {
        problem = text;
        (ProblemText.Text, ProblemButton.Content) = (tr(text ?? ""), tr(button));
        ShowRoom();
    }

    /// <summary>One of the page, a problem or the welcome. The page lies on top of everything, so it has to go.</summary>
    private void ShowRoom()
    {
        Problem.IsVisible = !(problem is null);
        Welcome.IsVisible = problem is null && IsWelcoming;
        Look.Aside(Room, problem is not null || IsWelcoming);
    }

    private void Skip(object? sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Skipped, "");
        ShowPlace();
    }

    public async Task Watch(string link, double at)
    {
        isSent = true;
        await Start();
        allowed = link;
        Go($"{link}&t={(int)at}#otium");
    }

    private void Go(string address) => page?.Navigate(new(address));
    private void Back(object? sender, RoutedEventArgs e) => page?.GoBack();
    private void GoHome(object? sender, RoutedEventArgs e) => Go(First);
    private void AskSave(object? sender, RoutedEventArgs e) => SaveAsked?.Invoke();
    private void AskAll(object? sender, RoutedEventArgs e) { if (List is { } list) ListChosen?.Invoke(list, PageName); }

    /// <summary>What the page on the screen calls itself.</summary>
    private string? PageName => (isReady ? WebKit.Title(view) : null) is { } title && System.Text.RegularExpressions.Regex.Replace(title, @"^\(\d+\)\s*|\s-\sYouTube$", "") is { Length: > 0 } name ? name : null;

    private void TryAgain(object? sender, RoutedEventArgs e)
    {
        if (page is null) _ = Start();
        else if (Address?.Host is null or "") Go(First);
        else page.Refresh();
    }

    /// <summary>One of his places or channels, from the list at the left.</summary>
    public async void Show(string link) { await Start(); Go(link); }

    public async void SignIn()
    {
        Continue.Content = tr("Waiting for Google…");
        var trouble = await account.SignIn(Desktop.Browse);
        if (!account.IsAsking) Continue.Content = tr("Continue with Google");
        if (account.IsIn || trouble is not null) Home.Activate(); // Back from the browser.
        if (account.IsIn) { AccountChanged?.Invoke(); ShowPlace(); Show(First); }
        else if (trouble is not null) { await Start(); Explain(trouble); }
    }

    public void SignOut()
    {
        account.SignOut();
        Show(First);
    }

    private void AskSignIn(object? sender, RoutedEventArgs e) => SignIn();
}
