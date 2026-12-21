using GuildWarsCompanion.Data;

namespace GuildWarsCompanion.Services;

/// <summary>A currency's balance from <see cref="At"/> until the next step.</summary>
public sealed record CurrencyStep(DateTimeOffset At, long Value);

/// <summary>One day's net change, and the label under its bar.</summary>
/// <param name="Day">The local date.</param>
public sealed record CurrencyDay(DateTime Day, long Change, string Label);

/// <summary>
/// What the chart draws: the balance as steps over the range, and each day's net change.
/// <see cref="From"/> and <see cref="To"/> are the edges of the line, the start of the first day
/// and the end of the last, so the line's days stand over the bars'; it is drawn up to
/// <see cref="Now"/>.
/// </summary>
public sealed record CurrencyChart(
    DateTimeOffset From, DateTimeOffset To, DateTimeOffset Now, IReadOnlyList<CurrencyStep> Steps,
    IReadOnlyList<CurrencyDay> Days)
{
    public bool IsEmpty => Steps.Count == 0;

    public long Min => Steps.Count == 0 ? 0 : Steps.Min(step => step.Value);

    public long Max => Steps.Count == 0 ? 0 : Steps.Max(step => step.Value);
}

/// <summary>A session that moved the currency, as the currency page lists it.</summary>
/// <param name="Key">When the session was measured from: what opens it on the session page.</param>
public sealed record CurrencySession(DateTimeOffset Key, string When, string Change, bool Gain)
{
    public string Route => $"session?at={Key.ToUnixTimeSeconds()}";

    public Color ChangeColor => Gain ? Theme.Gain : Theme.Loss;
}

/// <summary>
/// One currency's history, read out of the session ledger, and beyond its fortnight out of the
/// day table, which keeps each day's last reading for a year.
///
/// The API keeps no history of the wallet; the ledger does, a point every half hour or so for a
/// fortnight (see <see cref="LedgerService"/>). Between two points only the difference is known,
/// so a gain and a spend in the same half hour show as their sum: everything here is net. The
/// wallet leaves a currency out when the account holds none, so a point without it is a zero;
/// a point with no wallet at all says nothing.
/// </summary>
public static class CurrencyHistory
{
    /// <summary>The currency's balance at a point, or null when the point has no wallet.</summary>
    public static long? ValueAt(LedgerPoint point, int currencyId) =>
        point.Wallet.Count == 0 ? null : point.Wallet.GetValueOrDefault(currencyId);

    /// <summary>
    /// The balance from <paramref name="from"/> to the last point: the value held at the start
    /// (or at the first point, when the ledger begins later), then a step at each point where it
    /// changed, and the last point, so the line runs up to the latest reading.
    /// </summary>
    public static IReadOnlyList<CurrencyStep> Steps(IReadOnlyList<LedgerPoint> points, int currencyId, DateTimeOffset from)
    {
        var readings = Readings(points, currencyId);
        var steps = new List<CurrencyStep>();

        if (readings.LastOrDefault(reading => reading.At <= from) is { } before)
            steps.Add(new CurrencyStep(from, before.Value));

        foreach (var reading in readings.Where(reading => reading.At > from))
            if (steps.Count == 0 || steps[^1].Value != reading.Value)
                steps.Add(reading);

        if (readings.Count > 0 && steps.Count > 0 && readings[^1].At > steps[^1].At)
            steps.Add(readings[^1]);

        return steps;
    }

    /// <summary>
    /// The net change on each of <paramref name="count"/> local days ending with
    /// <paramref name="lastDay"/>: the balance at the day's last reading less the balance it
    /// started with. A day before the ledger's first reading changed by nothing it can tell.
    /// </summary>
    public static IReadOnlyList<CurrencyDay> Days(
        IReadOnlyList<LedgerPoint> points, int currencyId, DateTime lastDay, int count, TimeZoneInfo zone)
    {
        var readings = Readings(points, currencyId);
        var days = new List<CurrencyDay>();

        for (var i = count - 1; i >= 0; i--)
        {
            var day = lastDay.Date.AddDays(-i);
            var start = Start(day, zone);
            var end = Start(day.AddDays(1), zone);

            var opening = readings.LastOrDefault(reading => reading.At < start)
                          ?? readings.FirstOrDefault(reading => reading.At >= start && reading.At < end);
            var closing = readings.LastOrDefault(reading => reading.At < end);

            var change = opening is null || closing is null ? 0 : closing.Value - opening.Value;
            days.Add(new CurrencyDay(day, change, Label(day, count)));
        }

        return days;
    }

    /// <summary>
    /// The day table's points up to where the ledger's own begin, then the ledger's: a reading a
    /// day for the year, and every reading for the last fortnight.
    /// </summary>
    public static IReadOnlyList<LedgerPoint> Merge(IReadOnlyList<LedgerPoint> days, IReadOnlyList<LedgerPoint> points) =>
        points.Count == 0
            ? days
            : [.. days.Where(day => day.At < points[0].At), .. points];

    /// <summary>
    /// The net change in each of the <paramref name="count"/> months ending with the one
    /// <paramref name="lastDay"/> falls in, labelled with the month's short name: a year at a glance,
    /// where 365 bars would be hairs.
    /// </summary>
    public static IReadOnlyList<CurrencyDay> Months(
        IReadOnlyList<LedgerPoint> points, int currencyId, DateTime lastDay, int count, TimeZoneInfo zone)
    {
        var readings = Readings(points, currencyId);
        var first = new DateTime(lastDay.Year, lastDay.Month, 1);
        var months = new List<CurrencyDay>();

        for (var i = count - 1; i >= 0; i--)
        {
            var month = first.AddMonths(-i);
            var start = Start(month, zone);
            var end = Start(month.AddMonths(1), zone);

            var opening = readings.LastOrDefault(reading => reading.At < start)
                          ?? readings.FirstOrDefault(reading => reading.At >= start && reading.At < end);
            var closing = readings.LastOrDefault(reading => reading.At < end);

            var change = opening is null || closing is null || closing.At < start ? 0 : closing.Value - opening.Value;
            months.Add(new CurrencyDay(month, change, month.ToString("MMM")));
        }

        return months;
    }

    /// <summary>The start of a local day as a moment; midnight, or the hour after on a day the clocks skip it.</summary>
    public static DateTimeOffset StartOf(DateTime day, TimeZoneInfo zone) => Start(day, zone);

    /// <summary>The net change over the steps, last less first; zero without any.</summary>
    public static long Change(IReadOnlyList<CurrencyStep> steps) =>
        steps.Count == 0 ? 0 : steps[^1].Value - steps[0].Value;

    /// <summary>
    /// The sessions that moved the currency, newest first, each with when it was played and what
    /// it changed. <paramref name="sessions"/> come newest first, as <see cref="LedgerService.AllAsync"/>
    /// gives them.
    /// </summary>
    public static IReadOnlyList<CurrencySession> Sessions(
        IReadOnlyList<Session> sessions, int currencyId, DateTimeOffset from, TimeZoneInfo zone) =>
        sessions
            .Where(played => played.End.At > from)
            .Where(played => played.WalletChange.GetValueOrDefault(currencyId) != 0)
            .Select(played =>
            {
                var change = played.WalletChange[currencyId];
                var start = TimeZoneInfo.ConvertTime(played.Before.At, zone);
                var end = TimeZoneInfo.ConvertTime(played.LastSeen.At, zone);
                var when = played.IsOngoing
                    ? L.F("{0:ddd HH:mm} · playing now", start)
                    : L.F("{0:ddd HH:mm}–{1:HH:mm}", start, end);

                return new CurrencySession(played.Before.At, when, Signed(currencyId, change), change > 0);
            })
            .ToList();

    /// <summary>"+1,250" or "−3g 20s 00c": a change, always with its sign.</summary>
    public static string Signed(int currencyId, long change) =>
        (change < 0 ? "−" : "+") + Coin.FormatAmount(currencyId, Math.Abs(change));

    private static List<CurrencyStep> Readings(IReadOnlyList<LedgerPoint> points, int currencyId) =>
        points
            .Select(point => (point.At, Value: ValueAt(point, currencyId)))
            .Where(reading => reading.Value is not null)
            .OrderBy(reading => reading.At)
            .Select(reading => new CurrencyStep(reading.At, reading.Value!.Value))
            .ToList();

    private static DateTimeOffset Start(DateTime day, TimeZoneInfo zone)
    {
        var local = DateTime.SpecifyKind(day.Date, DateTimeKind.Unspecified);

        // Midnight may not exist on a day the clocks go forward; the hour after it does.
        while (zone.IsInvalidTime(local)) local = local.AddHours(1);

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    /// <summary>
    /// A week gets weekday names; a fortnight, too narrow for them, the day of the month; a month
    /// only every fifth day and the first, so the numbers do not run into each other.
    /// </summary>
    private static string Label(DateTime day, int count) =>
        count <= 7 ? day.ToString("ddd")
        : count <= 14 || day.Day == 1 || day.Day % 5 == 0 && day.Day < 30 ? day.Day.ToString()
        : "";
}
