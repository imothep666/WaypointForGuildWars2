using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// One currency over the last week, fortnight, month or year: the balance now, its net change, a
/// line of the balance, a bar for each day (each month, over a year), and the sessions that moved
/// it. Read from the session ledger and its day table, since the API keeps no history of the wallet.
/// </summary>
public sealed partial class CurrencyViewModel(
    AccountDataService data, LedgerService ledger, ApiKeySession session, INavigator navigator, TestEvidence evidence)
    : BaseViewModel, IQueryTarget
{
    /// <summary>As far back as the ledger's own points reach.</summary>
    public const int Fortnight = 14;

    public const int Week = 7;

    /// <summary>From the day table, a reading a day.</summary>
    public const int Month = 30;

    /// <summary>From the day table, drawn as twelve months.</summary>
    public const int Year = 365;

    private int _currencyId;

    [ObservableProperty] private string? _title;
    [ObservableProperty] private string? _iconUrl;
    [ObservableProperty] private string? _amount;
    [ObservableProperty] private string? _description;

    /// <summary>"+48,200 in 7 days".</summary>
    [ObservableProperty] private string? _change;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ChangeColor))] private bool _isGain;

    public Color ChangeColor => IsGain ? Theme.Gain : Theme.Loss;

    /// <summary>Which currency the page is about; coin is drawn as coin.</summary>
    public int CurrencyId => _currencyId;
    [ObservableProperty] private CurrencyChart? _chart;

    /// <summary>What the ledger cannot tell, said under the chart.</summary>
    [ObservableProperty] private string? _caveat;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWeek), nameof(IsFortnight), nameof(IsMonth), nameof(IsYear))]
    private int _range = Week;

    public bool IsWeek => Range == Week;

    public bool IsFortnight => Range == Fortnight;

    public bool IsMonth => Range == Month;

    public bool IsYear => Range == Year;

    public bool HasChart => Chart is { IsEmpty: false };

    public bool HasChange => Change is not null;

    public ObservableCollection<CurrencySession> Sessions { get; } = [];

    public bool HasSessions => Sessions.Count > 0;

    protected override string DefaultEmptyMessage =>
        L.T("No history yet: the wallet is recorded about every half hour from now on.");

    public void ApplyQuery(IDictionary<string, object> query)
    {
        _currencyId = RouteQuery.Int(query, "id") ?? 0;
        OnPropertyChanged(nameof(CurrencyId));
        _ = LoadAsync();
    }

    partial void OnChartChanged(CurrencyChart? value) => OnPropertyChanged(nameof(HasChart));

    partial void OnChangeChanged(string? value) => OnPropertyChanged(nameof(HasChange));

    [RelayCommand]
    public Task ShowRangeAsync(string? days)
    {
        if (!int.TryParse(days, out var count) || count == Range) return Task.CompletedTask;

        Range = count;
        return LoadAsync();
    }

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async ct =>
    {
        Sessions.Clear();
        OnPropertyChanged(nameof(HasSessions));
        Chart = null;
        Change = Caveat = null;

        if (_currencyId == 0) return;

        await session.EnsureRestoredAsync(ct);

        if (!session.IsAuthenticated)
        {
            Notice = L.T("Add your API key under Settings to see your wallet.");
            return;
        }

        if (!ledger.CanRecord)
        {
            Notice = L.T("A currency's history needs the 'characters' and 'wallet' permissions: the session ledger keeps it. Create a new key that includes them.");
            return;
        }

        Notice = null;

        var wallet = await data.GetWalletAsync([_currencyId], ct);
        if (wallet.Value.FirstOrDefault(row => row.CurrencyId == _currencyId) is { } row)
        {
            Title = row.Name;
            IconUrl = row.IconUrl;
            Amount = row.Amount;
            Description = row.Description;
        }

        var fine = await ledger.PointsAsync(ct);
        var points = Range > Fortnight ? CurrencyHistory.Merge(await ledger.DaysAsync(ct), fine) : fine;
        var zone = TimeZoneInfo.Local;
        var now = DateTimeOffset.Now;
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;

        // A year is drawn by month, so its line starts with the first of the twelve.
        var first = Range == Year
            ? new DateTime(today.Year, today.Month, 1).AddMonths(-11)
            : today.AddDays(1 - Range);
        var last = Range == Year ? new DateTime(today.Year, today.Month, 1).AddMonths(1) : today.AddDays(1);
        var from = CurrencyHistory.StartOf(first, zone);

        var steps = CurrencyHistory.Steps(points, _currencyId, from);
        var days = Range == Year
            ? CurrencyHistory.Months(points, _currencyId, today, 12, zone)
            : CurrencyHistory.Days(points, _currencyId, today, Range, zone);

        if (steps.Count == 0) return;

        Chart = new CurrencyChart(from, CurrencyHistory.StartOf(last, zone), now, steps, days);

        var change = CurrencyHistory.Change(steps);
        IsGain = change >= 0;
        var signed = CurrencyHistory.Signed(_currencyId, change);
        Change = (change == 0, Range == Year) switch
        {
            (true, true) => L.T("No change in a year"),
            (true, false) => L.F("No change in {0} days", Range),
            (false, true) => L.F("{0} in a year", signed),
            _ => L.F("{0} in {1} days", signed, Range)
        };

        var how = Range > Fortnight
            ? L.T("Over the last two weeks each step is the net change between two readings, about half an hour apart; before that, one reading a day.")
            : L.T("Each step is the net change between two readings, about half an hour apart.");
        Caveat = points.Count > 0 && points[0].At > from
            ? L.F("Recorded since {0:dddd d MMMM HH:mm}.", points[0].At.ToLocalTime()) + " " + how
            : how;

        foreach (var played in CurrencyHistory.Sessions(await ledger.AllAsync(ct), _currencyId, from, zone))
            Sessions.Add(played);
        OnPropertyChanged(nameof(HasSessions));

        evidence.Saw("currency-history");
    });

    [RelayCommand]
    public Task OpenSessionAsync(CurrencySession? played) =>
        played is null ? Task.CompletedTask : navigator.GoToAsync(played.Route);
}
