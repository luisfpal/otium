using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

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
    private const string Runtime = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    /// <summary>One of his playlists on YouTube, and whether the video is in it.</summary>
    private sealed record HisList(string Id, string Title, bool On);
    private sealed record Marks(string Id, HisList[]? Lists, string? Problem);
    private sealed record Tap(string? Link, string? Keep, string? List, string? Mark, Marks? Marks, About? About, string? Title, Tap[]? Items, Channel[]? Channels, bool Stale, Film[]? After, string? Say);

    private readonly string folder, script;
    private WebView2? page;
    private TaskCompletionSource<VideoList?>? reading;
    private bool isMissing;
    private readonly Account account;
    /// <summary>A sign-in inside the page, from before the browser did it.</summary>
    private bool isInPage, hasLooked, isSent;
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

    public YouTubeView(string folder, string script)
    {
        (this.folder, this.script) = (folder, script);
        account = new(Path.Combine(folder, "account"), data => ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser), data => ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser));
        InitializeComponent();
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += ConnectionChanged;
        try { Channels = JsonSerializer.Deserialize<Channel[]>(File.ReadAllText(Followed), Shared.Json) ?? []; }
        catch (Exception error) when (error is IOException or JsonException) { }
        ShowWaiting(0);
        ShowPlace();
        Explain(null);
    }

    public bool IsSignedIn => account.IsIn || isInPage;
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

    private string? List => page?.Source is { } address && Links.Find(address.ToString()).FirstOrDefault() is { } link && link.Contains("/playlist?") ? link : null;

    /// <summary>Opens the first page the first time it is needed.</summary>
    public async Task Start()
    {
        if (page is not null) return;
        page = new WebView2 { DefaultBackgroundColor = Look.IsDark ? System.Drawing.Color.FromArgb(18, 17, 16) : System.Drawing.Color.FromArgb(250, 248, 244) };
        Room.Child = page;
        try
        {
            await page.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, Path.Combine(folder, "page"), new("--autoplay-policy=no-user-gesture-required")));
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Room.Child = page = null;
            isMissing = true;
            Explain("Windows needs Microsoft's free WebView2 to show YouTube here.", "Get it from Microsoft");
            return;
        }
        var core = page.CoreWebView2;
        core.Settings.AreDevToolsEnabled = core.Settings.IsStatusBarEnabled = core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = core.Settings.IsGeneralAutofillEnabled = false;
        core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Auto;
        // The page's script speaks to "otium", as on Android.
        await core.AddScriptToExecuteOnDocumentCreatedAsync($"if(location.hostname.endsWith('youtube.com')&&window===top){{window.otium={{postMessage:text=>chrome.webview.postMessage(text)}};{script}\n}}");
        core.WebMessageReceived += (_, e) => { if (IsYouTube(new(e.Source))) Hear(JsonSerializer.Deserialize<Tap>(e.TryGetWebMessageAsString(), Shared.Json)!); };
        core.NavigationStarting += (_, e) =>
        {
            // YouTube's own buttons for signing in lead to the same place as ours.
            if (!isInPage && new Uri(e.Uri).Host == "accounts.google.com") { e.Cancel = true; if (!IsSignedIn) Dispatcher.BeginInvoke(SignIn); }
            else if (Links.Find(e.Uri).FirstOrDefault() is { } link && !Links.IsList(link))
            {
                if (link == allowed && e.Uri.EndsWith("#otium")) return;
                e.Cancel = true; VideoChosen?.Invoke(link, null, []);
            }
            else if (!IsAllowed(new(e.Uri))) e.Cancel = true;
        };
        core.NewWindowRequested += (_, e) => { e.Handled = true; if (IsAllowed(new(e.Uri))) core.Navigate(e.Uri); };
        core.SourceChanged += (_, _) => ShowPlace();
        core.HistoryChanged += (_, _) => ShowPlace();
        core.NavigationCompleted += async (_, e) =>
        {
            if (e.IsSuccess) await Arrived();
            else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) Explain(e.WebErrorStatus is CoreWebView2WebErrorStatus.HostNameNotResolved or CoreWebView2WebErrorStatus.Disconnected or CoreWebView2WebErrorStatus.CannotConnect ? "No connection." : "YouTube did not answer.");
        };
        core.Navigate(First);
        _ = account.Prepare();
    }

    private static bool IsYouTube(Uri address) => address.Host == "youtube.com" || address.Host.EndsWith(".youtube.com");

    private static bool IsAllowed(Uri address) => address.Scheme == "https" && (IsYouTube(address) || address.Host is "youtu.be" or "google.com" || address.Host.EndsWith(".google.com") || address.Host.Contains(".google."));

    private async Task Arrived()
    {
        Explain(null);
        var core = page!.CoreWebView2;
        var was = IsSignedIn;
        isInPage = (await core.CookieManager.GetCookiesAsync(First)).Any(cookie => cookie.Name == "LOGIN_INFO");
        hasLooked = true;
        ShowPlace();
        if (was != IsSignedIn) AccountChanged?.Invoke();
        var address = new Uri(core.Source);
        if (!IsYouTube(address)) return;
        Speak();
        await Mark();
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
        var core = page!.CoreWebView2;
        await core.ExecuteScriptAsync($"window.otiumPage?.pass({JsonSerializer.Serialize(pass)})");
        if (reading is not null) await core.ExecuteScriptAsync("void window.otiumPage.read()");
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
            await core.ExecuteScriptAsync("void window.otiumPage.channels()");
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
        if (Clean(tap.Mark) is { } marked) { var menu = MarkMenu(marked, title); menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; menu.IsOpen = true; }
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
        if (page?.CoreWebView2 is null) await Start(); else Tell($"window.otiumPage?.about({JsonSerializer.Serialize(now.Id)})");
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
        if (page?.CoreWebView2 is null) await Start(); else Tell($"window.otiumPage?.marks({JsonSerializer.Serialize(now.Id)})");
    }

    private void Tell(string script) => _ = page?.CoreWebView2?.ExecuteScriptAsync("void " + script);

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

    private void Make()
    {
        if (marking is not { } now || NameWindow.Ask(Window.GetWindow(this)!, tr("New playlist"), "", tr("Create")) is not { } name) return;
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
            page!.CoreWebView2.Navigate(list);
            return await reading.Task.WaitAsync(TimeSpan.FromMinutes(10));
        }
        catch (TimeoutException) { return null; }
        finally { reading = null; }
    }

    /// <summary>The videos that wait to be saved, whose buttons show a tick.</summary>
    public void ShowWaiting(int count, IEnumerable<string>? links = null, IEnumerable<string>? lists = null, IEnumerable<string>? had = null)
    {
        SaveSome.Content = tr("Save {}", count);
        SaveSome.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var now = (links ?? []).Select(Links.VideoId).OfType<string>().ToList();
        var reads = (lists ?? []).Select(link => System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["list"]).OfType<string>().ToList();
        var his = (had ?? []).Select(Links.VideoId).OfType<string>().ToList();
        if (now.SequenceEqual(kept) && reads.SequenceEqual(beingRead) && his.SequenceEqual(saved)) return;
        (kept, beingRead, saved) = (now, reads, his);
        _ = Mark();
    }

    private Task Mark() => page?.CoreWebView2?.ExecuteScriptAsync($"window.otiumPage?.keep({JsonSerializer.Serialize(kept)},{JsonSerializer.Serialize(saved)});window.otiumPage?.busy({JsonSerializer.Serialize(beingRead)})") ?? Task.CompletedTask;

    private void ShowPlace()
    {
        BackButton.IsEnabled = page?.CoreWebView2?.CanGoBack == true;
        SaveAll.Visibility = List is null ? Visibility.Collapsed : Visibility.Visible;
        Person.Visibility = IsSignedIn || IsWelcoming ? Visibility.Collapsed : Visibility.Visible;
        ShowRoom();
    }

    /// <summary>It loads by itself once there is a connection again.</summary>
    private void ConnectionChanged(object? sender, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e) => Dispatcher.InvokeAsync(async () =>
    {
        await Task.Delay(1500);
        if (e.IsAvailable && problem == "No connection.") page?.CoreWebView2?.Reload();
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
        Problem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
        Welcome.Visibility = problem is null && IsWelcoming ? Visibility.Visible : Visibility.Collapsed;
        Room.Visibility = problem is null && !IsWelcoming ? Visibility.Visible : Visibility.Hidden;
    }

    private void Skip(object sender, RoutedEventArgs e)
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

    private void Go(string address) => page?.CoreWebView2?.Navigate(address);
    private void Back(object sender, RoutedEventArgs e) => page?.CoreWebView2?.GoBack();
    private void Home(object sender, RoutedEventArgs e) => Go(First);
    private void AskSave(object sender, RoutedEventArgs e) => SaveAsked?.Invoke();
    private void AskAll(object sender, RoutedEventArgs e) { if (List is { } list) ListChosen?.Invoke(list, PageName); }

    /// <summary>What the page on the screen calls itself.</summary>
    private string? PageName => page?.CoreWebView2?.DocumentTitle is { } title && System.Text.RegularExpressions.Regex.Replace(title, @"^\(\d+\)\s*|\s-\sYouTube$", "") is { Length: > 0 } name ? name : null;

    private void TryAgain(object sender, RoutedEventArgs e)
    {
        if (isMissing) { isMissing = false; Process.Start(new ProcessStartInfo(Runtime) { UseShellExecute = true }); Explain("Open YouTube again when it is installed."); }
        else if (page is null) _ = Start();
        else page.CoreWebView2.Reload();
    }

    /// <summary>One of his places or channels, from the list at the left.</summary>
    public async void Show(string link) { await Start(); Go(link); }

    public async void SignIn()
    {
        Continue.Content = tr("Waiting for Google…");
        var trouble = await account.SignIn(address => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }));
        if (!account.IsAsking) Continue.Content = tr("Continue with Google");
        if (account.IsIn || trouble is not null) Window.GetWindow(this)?.Activate(); // Back from the browser.
        if (account.IsIn) { AccountChanged?.Invoke(); ShowPlace(); Show(First); }
        else if (trouble is not null) { await Start(); Explain(trouble); }
    }

    public void SignOut()
    {
        account.SignOut();
        Show(isInPage ? First + "logout" : First);
    }

    private void AskSignIn(object sender, RoutedEventArgs e) => SignIn();
}
