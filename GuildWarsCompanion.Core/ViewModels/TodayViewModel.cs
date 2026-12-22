using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Bridge.Protocol;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

public sealed partial class TodayViewModel(
    TodayService today, HereService here, GoalService goals, LedgerService ledger, ApiKeySession session,
    INavigator navigator, BridgeClient bridge, TestEvidence evidence, WidgetService widgets,
    LocalMapNames names, NextUpService nextUp)
    : BaseViewModel
{
    /// <summary>The last session, or this one; null until the ledger has seen any play.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSession))]
    private SessionText? _session;

    public bool HasSession => Session is not null;

    /// <summary>The recap in full, with the sessions before it.</summary>
    [RelayCommand]
    public Task OpenSessionAsync() => navigator.GoToAsync("session");

    /// <summary>"14h 30m", "42 min": how long until the daily reset, the page's headline.</summary>
    [ObservableProperty] private string? _resetIn;

    /// <summary>"Imothep · Ranger · in Wayfarer Foothills" while the PC says so; otherwise null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlaying))]
    private string? _playing;

    public bool HasPlaying => Playing is not null;

    /// <summary>The map the character being played is on, whose loading screen heads the page.</summary>
    [ObservableProperty] private string? _playingMap;

    /// <summary>The character the playing line names, for the tap that opens them.</summary>
    private string? _playingName;

    /// <summary>
    /// Opens the character being played. The line already names them, so finding them in the
    /// roster by hand was a second look for something on screen.
    /// </summary>
    [RelayCommand]
    public Task OpenPlayingAsync()
    {
        if (_playingName is not { Length: > 0 } name) return Task.CompletedTask;

        return navigator.GoToAsync($"character?name={Uri.EscapeDataString(name)}");
    }

    /// <summary>"Here: map chest waiting · 2 of 13 hero points left"; see <see cref="HereLine"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHere))]
    private string? _here;

    public bool HasHere => Here is not null;

    public ObservableCollection<TodaySection> Sections { get; } = [];

    protected override string DefaultEmptyMessage => L.T("Pull down to see what is left today.");

    [RelayCommand]
    public Task RefreshAsync() => RunAsync(async ct =>
    {
        Sections.Clear();

        // Asked beside the API rather than before it, so a PC that is off never delays the list.
        // Needs no key either: it is the PC's answer, not the account's.
        var playing = ReadGameAsync(ct);

        var loaded = await LoadSectionsAsync(ct);

        // Beside the PC's answer rather than after it: the recap does not depend on it.
        var reading = loaded ? ReadSessionAsync(ct) : null;

        var report = await playing;
        _loaded = loaded;

        // After the trackers, whose fresh lists it reads; see HereService.
        await ApplyGameAsync(report, ct);

        if (reading is not null) Session = await reading;
    });

    /// <summary>Whether the last refresh read today's trackers, which the Here line builds on.</summary>
    private bool _loaded;

    /// <summary>
    /// Where the last look found the game, or null for no live game. The map's name is part of
    /// it: the bridge names a new map a moment after reporting its id, and "in Map 50" should not
    /// stand until the minute's tick.
    /// </summary>
    private (string? Character, int? MapId, string? MapName)? _seen;

    /// <summary>One look between refreshes at a time; the 15-second and the minute's can meet.</summary>
    private int _looking;

    /// <summary>
    /// A look at the game between full refreshes, while the page is open: the PC again, and the
    /// playing and Here lines when they would read differently. A new map or character always
    /// redoes them; <paramref name="clockChanged"/> — the minute's tick — redoes the Here line
    /// anyway, whose "in 8 min" goes stale on its own. Never an error on the page: a PC that does
    /// not answer leaves the lines as they were until it does, or until a full refresh says otherwise.
    /// </summary>
    public async Task LookAtGameAsync(bool clockChanged, CancellationToken ct = default)
    {
        // A full refresh reads the game itself, and the trackers the Here line needs.
        if (IsBusy || Interlocked.Exchange(ref _looking, 1) == 1) return;

        try
        {
            var report = await ReadGameAsync(ct);
            var seen = Where(report);

            if (seen == _seen && !clockChanged) return;

            await ApplyGameAsync(report, ct);
        }
        catch (Exception)
        {
            // Unreachable, mid-restart, rate limited: the next look is a few seconds away.
        }
        finally
        {
            Interlocked.Exchange(ref _looking, 0);
        }
    }

    private async Task ApplyGameAsync(GameReport? report, CancellationToken ct)
    {
        _seen = Where(report);

        Playing = PlayingLine.Describe(report);
        PlayingMap = Playing is null ? null : report?.MapName;
        _playingName = Playing is null ? null : report?.State?.CharacterName;

        Here = _loaded && report is not null ? await DescribeHereAsync(report, ct) : null;

        // The Here widget shows the same thing; it should not wait for its own poll to say so.
        await widgets.StoreHereAsync(report, Here, ct);
    }

    private static (string? Character, int? MapId, string? MapName)? Where(GameReport? report) =>
        report is { IsLive: true, State: { } state } ? (state.CharacterName, state.MapId, report.MapName) : null;

    /// <summary>
    /// Takes a ledger point — opening Today is a moment worth recording, between the background
    /// polls — and says the latest session. A key without the scopes has no recap and no section.
    /// </summary>
    private async Task<SessionText?> ReadSessionAsync(CancellationToken ct)
    {
        try
        {
            await ledger.RecordAsync(ct);

            return await ledger.LatestAsync(ct) is { } played ? await ledger.DescribeAsync(played, ct) : null;
        }
        catch (Gw2ApiException)
        {
            // Offline or rate limited: the last recap is still true, but it is not worth an error here.
            return await ledger.LatestAsync(ct) is { } kept ? await ledger.DescribeAsync(kept, ct) : null;
        }
    }

    private async Task<string?> DescribeHereAsync(GameReport report, CancellationToken ct)
    {
        try
        {
            return await here.DescribeAsync(report, ct);
        }
        catch (Gw2ApiException)
        {
            // A line that could not be worked out is no line, not an error over today's list.
            return null;
        }
    }

    /// <returns>Whether today's trackers were read, which is what <see cref="Here"/> builds on.</returns>
    private async Task<bool> LoadSectionsAsync(CancellationToken ct)
    {
        // First, and whatever the key: the countdown needs none. Set only after the key checks,
        // a page without a key showed no headline until the view's 30-second timer came round.
        UpdateReset();

        await session.EnsureRestoredAsync(ct);

        if (!session.IsAuthenticated)
        {
            Notice = L.T("Add your API key under Settings to see what is left today.");
            return false;
        }

        if (!session.HasPermission(Gw2Permissions.Progression))
        {
            Notice = L.T("This key has no 'progression' permission. Create a new key that includes it.");
            return false;
        }

        Notice = null;

        // What was read last time, at once, under the loading stroke; today's replaces it below.
        if (await today.GetStoredAsync(ct) is { } kept)
        {
            await ReadNextAsync(stored: true, ct);

            foreach (var section in kept)
                Sections.Add(section);

            UpdateNext();
        }

        // The recap as the ledger has it, with them: today's trackers, a new point and the prices
        // take seconds, and the card used to turn up only after them all, below a list already
        // scrolled to its end. ReadSessionAsync replaces it.
        if (Session is null && await ledger.LatestAsync(ct) is { } played)
            Session = await ledger.DescribeKeptAsync(played, ct);

        var fresh = await today.GetAsync(ct);

        // Before the list is cleared, so it comes back whole, with this at its head.
        await ReadNextAsync(stored: false, ct);

        Sections.Clear();
        foreach (var section in fresh)
            Sections.Add(section);

        UpdateNext();
        if (Sections.FirstOrDefault()?.Key == NextKey) evidence.Saw("next-up");

        if (await GoalsAsync(ct) is { } pinned) Sections.Add(pinned);

        return true;
    }

    /// <summary>The "Next up" section's key, as <see cref="GoalsKey"/>.</summary>
    private const string NextKey = "Next";

    /// <summary>What "Next up" was last worked out from; null until it has been read.</summary>
    private NextFacts? _next;

    private async Task ReadNextAsync(bool stored, CancellationToken ct)
    {
        using var _ = stored ? OfflineReader.StoredOnly() : null;

        try
        {
            _next = await nextUp.ReadAsync(ct);
        }
        catch (Gw2ApiException)
        {
            // Everything in it is also further down or on its own page: today's list does without.
            _next = null;
        }
    }

    /// <summary>
    /// "Next up" as it stands this minute, at the head of the list. From what was last read, so it
    /// costs no request; the view asks every minute, since events draw nearer and pass.
    /// </summary>
    public void UpdateNext()
    {
        var old = Sections.FirstOrDefault(section => section.Key == NextKey);
        var rows = _next is { } facts ? nextUp.Rows(facts) : [];

        // Left alone when it reads the same, so the list does not redraw under a finger.
        if (old is null ? rows.Count == 0 : old.SequenceEqual(rows)) return;

        var fresh = rows.Count == 0
            ? null
            : new TodaySection(L.T("Next up"), L.T("What waits least comes first"), rows, NextKey);

        if (old is null) Sections.Insert(0, fresh!);
        else if (fresh is null) Sections.Remove(old);
        else Sections[0] = fresh;
    }

    /// <summary>The goals section's key: its name is in the phone's language, so it is found by this.</summary>
    private const string GoalsKey = "Goals";

    /// <summary>Which pin or unpin the goals on screen were read after.</summary>
    private int _goalsVersion = -1;

    /// <summary>
    /// Re-reads the goals alone when one was pinned or unpinned since they were read — which is
    /// always on another screen, so coming back to Today used to show the list as it was before.
    /// The trackers above are left as they are: they are not what changed.
    /// </summary>
    public Task RefreshGoalsIfChangedAsync() =>
        Sections.Count == 0 || goals.Version == _goalsVersion
            ? Task.CompletedTask
            : RunAsync(async ct =>
            {
                var fresh = await GoalsAsync(ct);

                if (Sections.FirstOrDefault(section => section.Key == GoalsKey) is { } old) Sections.Remove(old);
                if (fresh is not null) Sections.Add(fresh);
            });

    /// <summary>
    /// The pinned goals, after what resets: those expire tonight, a goal does not. Pinned and
    /// unpinned on an item's own page; tapping one goes back there.
    /// </summary>
    private async Task<TodaySection?> GoalsAsync(CancellationToken ct)
    {
        _goalsVersion = goals.Version;

        try
        {
            if (await goals.RowsAsync(ct) is not { } rows) return null;

            if (rows.Any(row => row.Route?.StartsWith("item?") == true)) evidence.Saw("goal-pin");
            if (rows.Any(row => row.Route?.StartsWith("achievement?") == true)) evidence.Saw("achievement-goal");

            return new TodaySection(L.T("Goals"), TodaySummary.Of(rows), rows.OrderBy(row => row.IsComplete), GoalsKey);
        }
        catch (Gw2ApiException)
        {
            // Holdings unreadable all at once: the trackers above are still worth the screen.
            return null;
        }
    }

    /// <summary>
    /// The bridge's answer, on a short leash. Today opens with the app and is refreshed often, so
    /// no subnet sweep — see <see cref="BridgeFinder.ResolveAsync"/> — and five seconds before a
    /// silent PC counts as no answer at all.
    /// </summary>
    private async Task<GameReport?> ReadGameAsync(CancellationToken ct)
    {
        using var leash = CancellationTokenSource.CreateLinkedTokenSource(ct);
        leash.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            var report = await bridge.GameAsync(leash.Token, sweep: false);

            return report is null ? null : await names.NameAsync(report, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the screen behind a tracker — the vault for its objectives, the timetable for
    /// world bosses. Rows with nowhere to go are inert, and say so by showing no chevron.
    /// </summary>
    [RelayCommand]
    public Task OpenAsync(TodayRow? row) =>
        row is null || !row.CanOpen
            ? Task.CompletedTask
            : navigator.GoToAsync(row.Route!);

    /// <summary>
    /// How long the list stays true. Without it "3 unfinished" is missing the only piece of
    /// context that decides whether you can still do anything about it.
    /// </summary>
    /// <returns>Whether a reset has passed since the last call: the list is then yesterday's.</returns>
    public bool UpdateReset()
    {
        var now = DateTimeOffset.UtcNow;
        var next = TodayService.NextDailyReset(now);
        var remaining = next - now;

        ResetIn = remaining.TotalHours >= 1
            ? $"{(int)remaining.TotalHours}h {remaining.Minutes:00}m"
            : L.F("{0} min", remaining.Minutes);

        var passed = _nextReset is { } before && next > before;
        _nextReset = next;
        return passed;
    }

    /// <summary>The reset the countdown last counted down to.</summary>
    private DateTimeOffset? _nextReset;
}
