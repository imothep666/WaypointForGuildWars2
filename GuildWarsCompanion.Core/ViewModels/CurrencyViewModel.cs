using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// One currency over the last week or fortnight: the balance now, its net change, a line of the
/// balance, a bar for each day, and the sessions that moved it. Read from the session ledger,
/// since the API keeps no history of the wallet.
/// </summary>
public sealed partial class CurrencyViewModel(
    AccountDataService data, LedgerService ledger, ApiKeySession session, INavigator navigator, TestEvidence evidence)
    : BaseViewModel, IQueryTarget
{
    /// <summary>As far back as the ledger reaches.</summary>
    public const int Fortnight = 14;

    public const int Week = 7;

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
    [NotifyPropertyChangedFor(nameof(IsWeek), nameof(IsFortnight))]
    private int _range = Week;

    public bool IsWeek => Range == Week;

    public bool IsFortnight => Range == Fortnight;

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

        var points = await ledger.PointsAsync(ct);
        var zone = TimeZoneInfo.Local;
        var now = DateTimeOffset.Now;
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var from = new DateTimeOffset(today.AddDays(1 - Range), zone.GetUtcOffset(today.AddDays(1 - Range)));

        var steps = CurrencyHistory.Steps(points, _currencyId, from);
        var days = CurrencyHistory.Days(points, _currencyId, today, Range, zone);

        if (steps.Count == 0) return;

        var end = today.AddDays(1);
        Chart = new CurrencyChart(from, new DateTimeOffset(end, zone.GetUtcOffset(end)), now, steps, days);

        var change = CurrencyHistory.Change(steps);
        IsGain = change >= 0;
        Change = change == 0
            ? L.F("No change in {0} days", Range)
            : L.F("{0} in {1} days", CurrencyHistory.Signed(_currencyId, change), Range);

        Caveat = points.Count > 0 && points[0].At > from
            ? L.F("Recorded since {0:dddd d MMMM HH:mm}. Each step is the net change between two readings, about half an hour apart.",
                points[0].At.ToLocalTime())
            : L.T("Each step is the net change between two readings, about half an hour apart.");

        foreach (var played in CurrencyHistory.Sessions(await ledger.AllAsync(ct), _currencyId, from, zone))
            Sessions.Add(played);
        OnPropertyChanged(nameof(HasSessions));

        evidence.Saw("currency-history");
    });

    [RelayCommand]
    public Task OpenSessionAsync(CurrencySession? played) =>
        played is null ? Task.CompletedTask : navigator.GoToAsync(played.Route);
}
