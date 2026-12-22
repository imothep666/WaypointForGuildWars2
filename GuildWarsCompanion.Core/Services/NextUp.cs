using GuildWarsCompanion.Data;
using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>What Today's "Next up" is made from, as last read. The clock is not in it.</summary>
/// <param name="Daily">The vault's daily objectives; empty when unread or still yesterday's.</param>
/// <param name="Weekly">The weekly ones, likewise.</param>
/// <param name="Rewards">Rewards waiting in the vault, by name.</param>
/// <param name="BossesDone">The world bosses done since the reset; null when not known, and then
/// no boss is announced, since it might be one already done.</param>
/// <param name="Metas">The meta timetable, as far as the phone holds it.</param>
/// <param name="Guide">The step of an unlock guide that is furthest along, or null.</param>
public sealed record NextFacts(
    IReadOnlyList<VaultObjective> Daily,
    IReadOnlyList<VaultObjective> Weekly,
    IReadOnlyList<string> Rewards,
    IReadOnlyCollection<string>? BossesDone,
    IReadOnlyList<MetaMap> Metas,
    TodayRow? Guide);

/// <summary>
/// The few things worth doing first, out of everything Today and the timetable list: a reward that
/// only has to be claimed, what is about to start, the dailies nearest to done, a weekly nearly
/// done, and the guide step furthest along.
///
/// In that order because that is how long each will wait. It says nothing of how long a thing
/// takes: the API publishes no durations, and an estimate would look like one of its numbers.
///
/// Pure, so the choice can be tested at any time of day.
/// </summary>
public static class NextUp
{
    /// <summary>How far ahead a start is worth a place here: long enough to finish something and
    /// travel, short enough to be next.</summary>
    public static readonly TimeSpan Soon = TimeSpan.FromMinutes(30);

    /// <summary>How long after its start an event stays, as one that can still be joined.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    private const int MostEvents = 2;
    private const int MostDailies = 2;

    /// <param name="chosen">Whether the player asked to be reminded of a meta, by map key and event.</param>
    public static IReadOnlyList<TodayRow> Rows(
        NextFacts facts, Func<string, string, bool> chosen, DateTimeOffset utcNow)
    {
        var rows = new List<TodayRow>();

        if (facts.Rewards.Count > 0)
            rows.Add(new TodayRow(
                L.T("Claim your vault rewards"), 0, 0, TodayService.Join(facts.Rewards),
                Route: "//vault", Figure: facts.Rewards.Count.ToString("N0")));

        rows.AddRange(Events(facts, chosen, utcNow));

        rows.AddRange(facts.Daily
            .Where(IsOpen)
            .OrderByDescending(Fraction)
            .Take(MostDailies)
            .Select(objective => Row(objective, L.T("Wizard's Vault, daily"))));

        rows.AddRange(facts.Weekly
            .Where(objective => IsOpen(objective) && IsNearlyDone(objective))
            .OrderByDescending(Fraction)
            .Take(1)
            .Select(objective => Row(objective, L.T("Wizard's Vault, weekly: nearly done"))));

        if (facts.Guide is { } guide) rows.Add(guide);

        return rows;
    }

    /// <summary>
    /// World bosses not done today, and the metas the player set a reminder for. Not every meta:
    /// some two dozen maps have one, and three or four are always about to start.
    /// </summary>
    private static IEnumerable<TodayRow> Events(
        NextFacts facts, Func<string, string, bool> chosen, DateTimeOffset utcNow)
    {
        var from = utcNow - Grace;

        var bosses = facts.BossesDone is not { } done
            ? []
            : EventSchedule.NextAppearances(from)
                .Where(boss => !done.Contains(boss.ApiId, StringComparer.OrdinalIgnoreCase))
                .Select(boss => (Name: GameNames.Boss(boss.Name), Place: boss.Location, At: boss.Next, Chosen: false));

        var metas = facts.Metas
            .SelectMany(map => MetaSchedule.Events(map)
                .Where(name => chosen(map.Key, name))
                .Select(name => (Map: map, Next: MetaSchedule.NextOf(map, name, from))))
            .Where(meta => meta.Next is not null)
            .Select(meta => (meta.Next!.Value.Name, Place: meta.Map.Name, At: meta.Next.Value.Start, Chosen: true));

        // The player's own choice keeps its place when more than two are due; then by the clock.
        return metas.Concat(bosses)
            .Where(due => due.At - utcNow <= Soon)
            .OrderByDescending(due => due.Chosen)
            .ThenBy(due => due.At)
            .Take(MostEvents)
            .OrderBy(due => due.At)
            .Select(due => new TodayRow(
                due.Name, 0, 0, $"{due.Place} · {due.At.ToLocalTime():HH:mm}", Route: "//events",
                Figure: due.At <= utcNow ? L.T("now") : L.F("in {0}", Meta.Until(due.At - utcNow))));
    }

    private static TodayRow Row(VaultObjective objective, string caption) =>
        new(objective.Title, objective.ProgressCurrent, objective.ProgressComplete, caption, Route: "//vault");

    private static bool IsOpen(VaultObjective objective) =>
        !objective.Claimed && !objective.IsUnclaimedCompletion;

    /// <summary>Three quarters of the way, or begun with one to go.</summary>
    private static bool IsNearlyDone(VaultObjective objective) =>
        objective.ProgressCurrent > 0 &&
        (Fraction(objective) >= 0.75 || objective.ProgressComplete - objective.ProgressCurrent == 1);

    private static double Fraction(VaultObjective objective) =>
        (double)objective.ProgressCurrent / objective.ProgressComplete;

    /// <summary>What a vault track has waiting: its finished objectives, then the track's own reward.</summary>
    public static IEnumerable<string> RewardsOf(VaultTrack track, string metaName) =>
        track.Objectives.Where(objective => objective.IsUnclaimedCompletion).Select(objective => objective.Title)
            .Concat(track.IsMetaUnclaimed ? [metaName] : []);
}

/// <summary>
/// Reads what <see cref="NextUp"/> needs.
///
/// Runs after Today's trackers, whose fresh lists are in the snapshot store by then, so all but the
/// guide step costs no request. A list from before the last reset is yesterday's and is not used.
/// </summary>
public sealed class NextUpService(
    SnapshotStore snapshots, MetaSource metas, MetaReminderStore reminders, UnlockGuideService guides)
{
    public async Task<NextFacts> ReadAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        var daily = await TrackAsync("daily", now, ct);
        var weekly = await TrackAsync("weekly", now, ct);

        var rewards = new List<string>();
        if (daily is not null) rewards.AddRange(NextUp.RewardsOf(daily, L.T("Daily meta reward")));
        if (weekly is not null) rewards.AddRange(NextUp.RewardsOf(weekly, L.T("Weekly meta reward")));

        var bosses = await snapshots.LoadAsync("today/worldbosses/done", Gw2JsonContext.Default.ListString, ct);

        return new NextFacts(
            daily?.Objectives ?? [], weekly?.Objectives ?? [], rewards,
            bosses is { } kept && kept.FetchedAt >= Resets.LastDaily(now) ? kept.Value : null,
            await metas.HeldAsync(ct),
            await guides.FurthestAsync(ct));
    }

    /// <summary>Which rows <paramref name="facts"/> give now; asked again every minute, for no request.</summary>
    public IReadOnlyList<TodayRow> Rows(NextFacts facts) =>
        NextUp.Rows(facts, reminders.IsChosen, DateTimeOffset.UtcNow);

    /// <summary>A track as <see cref="SnapshotStore.RecordAsync"/> keeps it, dated by its last
    /// change; null when that was before the reset and the account has not turned over.</summary>
    private async Task<VaultTrack?> TrackAsync(string track, DateTimeOffset now, CancellationToken ct) =>
        await snapshots.LoadAsync($"vault/{track}", Gw2JsonContext.Default.VaultTrack, ct) is { } kept &&
        IsCurrent(track, kept.FetchedAt, now)
            ? kept.Value
            : null;

    internal static bool IsCurrent(string track, DateTimeOffset changedAt, DateTimeOffset now) =>
        !(Resets.LastFor(track, now) is { } reset && changedAt < reset);
}
