using GuildWarsCompanion.Data;
using GuildWarsCompanion.Services;
using Xunit;

namespace GuildWarsCompanion.Tests;

public class CurrencyHistoryTests
{
    private const int Karma = 2;
    private static readonly DateTimeOffset Monday = new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);

    private static LedgerPoint At(double hours, long? karma, bool walletRead = true) =>
        new(Monday.AddHours(hours), new Dictionary<string, (long, int)>(),
            !walletRead ? new Dictionary<int, long>()
            : karma is { } value ? new Dictionary<int, long> { [Karma] = value, [1] = 500 }
            : new Dictionary<int, long> { [1] = 500 });

    [Fact]
    public void Steps_start_from_what_was_held_and_step_only_where_it_changed()
    {
        var points = new[] { At(-5, 100), At(2, 100), At(3, 160), At(4, 160), At(5, 140) };

        var steps = CurrencyHistory.Steps(points, Karma, Monday);

        Assert.Equal([(Monday, 100L), (Monday.AddHours(3), 160L), (Monday.AddHours(5), 140L)],
            steps.Select(step => (step.At, step.Value)));
        Assert.Equal(40, CurrencyHistory.Change(steps));
    }

    [Fact]
    public void The_line_runs_up_to_the_last_reading_even_when_nothing_changed()
    {
        var steps = CurrencyHistory.Steps([At(1, 70), At(9, 70)], Karma, Monday);

        Assert.Equal([Monday.AddHours(1), Monday.AddHours(9)], steps.Select(step => step.At));
        Assert.Equal(0, CurrencyHistory.Change(steps));
    }

    [Fact]
    public void A_currency_left_out_of_the_wallet_is_none_but_a_point_without_a_wallet_says_nothing()
    {
        var points = new[] { At(1, 50), At(2, null), At(3, 0, walletRead: false), At(4, 20) };

        var steps = CurrencyHistory.Steps(points, Karma, Monday);

        Assert.Equal([50L, 0L, 20L], steps.Select(step => step.Value));
    }

    [Fact]
    public void Nothing_read_means_no_steps() =>
        Assert.Empty(CurrencyHistory.Steps([At(1, 0, walletRead: false)], Karma, Monday));

    [Fact]
    public void Each_day_is_its_net_change()
    {
        var points = new[] { At(-30, 10), At(10, 40), At(20, 30), At(34, 25) };

        var days = CurrencyHistory.Days(points, Karma, Monday.AddDays(1).Date, 3, TimeZoneInfo.Utc);

        // Sunday held 10 and nothing moved; Monday went 10 to 30; Tuesday 30 to 25.
        Assert.Equal([0L, 20L, -5L], days.Select(day => day.Change));
        Assert.Equal([Monday.AddDays(-1).Date, Monday.Date, Monday.AddDays(1).Date], days.Select(day => day.Day));
    }

    [Fact]
    public void A_day_before_the_first_reading_changed_by_nothing_and_the_first_day_counts_from_its_first()
    {
        var days = CurrencyHistory.Days([At(10, 40), At(12, 55)], Karma, Monday.Date, 2, TimeZoneInfo.Utc);

        Assert.Equal([0L, 15L], days.Select(day => day.Change));
    }

    [Fact]
    public void A_week_is_labelled_by_weekday_and_a_fortnight_by_date()
    {
        Assert.Equal(Monday.Date.ToString("ddd"), CurrencyHistory.Days([], Karma, Monday.Date, 7, TimeZoneInfo.Utc)[^1].Label);
        Assert.Equal("14", CurrencyHistory.Days([], Karma, Monday.Date, 14, TimeZoneInfo.Utc)[^1].Label);
    }

    [Fact]
    public void Sessions_that_moved_it_are_listed_signed_and_open_their_recap()
    {
        Session Played(double from, double to, long change, bool ongoing = false) => new(
            At(from, 0), At(to, 0), ongoing ? null : At(to + 0.5, 0), 3600, [],
            new Dictionary<int, long> { [Karma] = change });

        var sessions = new[] { Played(30, 32, -200, ongoing: true), Played(20, 22, 0), Played(10, 12, 1500), Played(-60, -58, 9) };

        var rows = CurrencyHistory.Sessions(sessions, Karma, Monday, TimeZoneInfo.Utc);

        Assert.Equal(["−200", "+" + 1500.ToString("N0")], rows.Select(row => row.Change));
        Assert.Equal([false, true], rows.Select(row => row.Gain));
        Assert.Contains("playing now", rows[0].When);
        Assert.Equal($"session?at={Monday.AddHours(10).ToUnixTimeSeconds()}", rows[1].Route);
    }

    [Fact]
    public void Coin_is_signed_as_coin() =>
        Assert.Equal("−3g 20s 00c", CurrencyHistory.Signed(1, -32_000));
}
