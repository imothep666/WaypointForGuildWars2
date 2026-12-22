using System.Globalization;

using GuildWarsCompanion.Bridge.Protocol;
using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>
/// The collection being gathered: its missing entries as marks on the map and the dial, and the
/// nearest of them as the objective, one after the other.
///
/// Shared by both screens for the reason <see cref="Objective"/> is. Neither is told when the
/// marks change; each compares <see cref="Version"/> with the one it drew, on the report it gets
/// ten times a second anyway.
///
/// <b>Reached is not found.</b> Arriving at a place moves the objective on, but its mark stays until
/// the account's progress has the entry: the game knows whether it was picked up, and this does
/// not. The API is some minutes behind, so the mark is too.
///
/// Not kept between runs, as the objective is not: it is what is being done now.
///
/// <b>An achievement counting events is gathered here too</b>, in place of a collection and never
/// beside one: its part of the map is shaded and marked instead; see <see cref="EventRegions"/>.
/// No next is chosen there, because nothing says which event is running.
/// </summary>
/// <param name="progress">The account's word on one achievement; null when it has none.</param>
public sealed class CollectionHunt(
    MarkerStore markers, Objective objective,
    Func<int, CancellationToken, Task<AccountAchievement?>> progress, TimeProvider? time = null)
{
    /// <summary>How often the account is asked what has been found. The API itself serves an
    /// answer some minutes old, so asking faster would be told the same thing again.</summary>
    private static readonly TimeSpan AskEvery = TimeSpan.FromMinutes(2);

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    // Reports arrive on the stream's thread, taps on the UI thread, answers on neither.
    private readonly object _gate = new();

    private IReadOnlyDictionary<int, string> _names = new Dictionary<int, string>();
    private IReadOnlyList<StoredPlace> _places = [];
    private readonly HashSet<int> _done = [];
    private readonly HashSet<int> _reached = [];

    /// <summary>Passed over in the game. Unlike the reached ones they come round again, once
    /// nothing else is left on the map.</summary>
    private readonly HashSet<int> _skipped = [];

    /// <summary>The objective that is over with, for the next report to replace. By reference,
    /// so that one chosen by hand is never taken for it, reached before or not.</summary>
    private CompassTarget? _spent;

    /// <summary>How many entries the collection has in all.</summary>
    private int _total;

    /// <summary>One target per place for as long as the hunt lasts. The screens tell the chosen
    /// mark by reference, and a new object on every load would leave it drawn twice.</summary>
    private readonly Dictionary<StoredPlace, CompassTarget> _targets = [];

    /// <summary>Whether the next place is to be chosen as soon as the character stands on a map
    /// that has one.</summary>
    private bool _due;

    private DateTimeOffset _asked;
    private bool _asking;

    /// <summary>How many events have counted, and the waypoint they were set out for.</summary>
    private int _counted;

    private CompassTarget? _camp;

    private readonly Dictionary<EventPlace, CompassTarget> _eventTargets = [];

    /// <summary>The achievement being gathered, or null.</summary>
    public int? Achievement { get; private set; }

    /// <summary>Where its events take place, or null when it is a collection.</summary>
    public EventRegion? Region { get; private set; }

    /// <summary>What it is called, in the phone's language.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Goes up whenever the marks change.</summary>
    public int Version { get; private set; }

    /// <summary>
    /// Starts on a collection, in place of whatever was being gathered or walked towards.
    /// </summary>
    /// <param name="missing">The entries still wanted: their bit and their name.</param>
    /// <param name="total">How many entries it has, found ones too.</param>
    public void Start(int achievement, string title, IReadOnlyDictionary<int, string> missing, int total)
    {
        lock (_gate)
        {
            Clear();

            Achievement = achievement;
            Title = title;
            _places = [.. markers.Places(achievement).Where(place => missing.ContainsKey(place.Bit))];
            _names = Distinct(missing);
            _total = total;
            _due = true;
            _asked = _time.GetUtcNow();
            Version++;
        }

        objective.Choose(null);
    }

    /// <summary>
    /// Starts on an achievement that counts events in one part of a map.
    /// </summary>
    /// <param name="counted">How many have counted already.</param>
    /// <param name="camp">The waypoint to set out for, where the map has one in hand.</param>
    public void Start(EventRegion region, string title, int counted, CompassTarget? camp)
    {
        lock (_gate)
        {
            Clear();

            Achievement = region.Achievement;
            Region = region;
            Title = title;
            _counted = counted;
            _camp = camp;
            _asked = _time.GetUtcNow();
            Version++;
        }

        objective.Choose(camp);
    }

    /// <summary>How many events are still wanted. Nought for a collection.</summary>
    public int EventsLeft
    {
        get
        {
            lock (_gate) return Region is { } region ? Math.Max(0, region.Goal - _counted) : 0;
        }
    }

    /// <summary>Takes the marks off again, and the objective with them if it was one of them.</summary>
    public void Stop()
    {
        var ours = Bit(objective.Chosen) is not null || objective.Chosen is { } chosen &&
            (ReferenceEquals(chosen, _camp) || chosen.Kind == TargetKind.Event);

        lock (_gate)
        {
            if (Achievement is null) return;

            Clear();
            Version++;
        }

        if (ours) objective.Choose(null);
    }

    /// <summary>The missing entries on one map, where a pack places them, or where the events being
    /// counted take place.</summary>
    public IReadOnlyList<CompassTarget> OnMap(MapInfo map)
    {
        lock (_gate)
            return Region is { } region ? Events(region, map) : [.. Missing(map).Select(found => found.Target)];
    }

    /// <summary>How many entries, not points, are still missing on one map.</summary>
    public int LeftOn(MapInfo map)
    {
        lock (_gate) return Missing(map).Select(found => found.Bit).Distinct().Count();
    }

    /// <summary>
    /// How far along the gathering is, for an objective that is part of it: "7 of 21 found". Null
    /// for any other.
    /// </summary>
    public string? Progress(CompassTarget target)
    {
        lock (_gate)
        {
            if (Region is not null)
                return !ReferenceEquals(target, _camp) && target.Kind != TargetKind.Event ? null
                    : EventsLeft == 1 ? L.T("1 more event")
                    : L.F("{0} more events", EventsLeft);

            return Bit(target) is null
                ? null
                : L.F("{0} of {1} found", _total - _names.Keys.Count(bit => !_done.Contains(bit)), _total);
        }
    }

    /// <summary>Whether another entry on this map could take the objective's place.</summary>
    public bool CanSkip(CompassTarget target, MapInfo map)
    {
        lock (_gate)
            return Bit(target) is { } bit &&
                   Missing(map).Any(found => found.Bit != bit && !_reached.Contains(found.Bit));
    }

    /// <summary>
    /// The player passed the objective over in the game. <see cref="Follow"/> chooses the nearest
    /// of the others; this one's mark stays, and its turn comes again after them.
    /// </summary>
    public void Skip()
    {
        if (objective.Chosen is not { } chosen || Bit(chosen) is not { } bit) return;

        lock (_gate)
        {
            _skipped.Add(bit);
            _spent = chosen;
            _due = true;
        }
    }

    /// <summary>
    /// The game says the objective has been reached. True when it was one of this collection's, and
    /// the next is then this class's to choose; see <see cref="Follow"/>.
    /// </summary>
    public bool Reached()
    {
        if (objective.Chosen is not { } chosen || Bit(chosen) is not { } bit) return false;

        lock (_gate)
        {
            _reached.Add(bit);
            _spent = chosen;
            _due = true;
        }

        return true;
    }

    /// <summary>
    /// One report from the game: chooses the nearest missing entry when one is due, and asks the
    /// account now and then what has been found.
    ///
    /// Anything the player chooses by hand is left alone, and an objective they cleared stays
    /// cleared: only arriving, or the account having the one being walked to, asks for the next.
    /// </summary>
    /// <param name="map">The map the screen has in hand, which converts the places. Nothing is
    /// chosen while it is not the one the character is on.</param>
    public void Follow(GameState here, MapInfo? map)
    {
        if (Achievement is null) return;

        Ask();

        if (map is null || map.Id != here.MapId) return;

        var chosen = objective.Chosen;
        CompassTarget? next;

        lock (_gate)
        {
            if (!_due) return;

            if (chosen is not null && !ReferenceEquals(chosen, _spent))
            {
                _due = false;
                return;
            }

            var left = Missing(map).Where(found => !_reached.Contains(found.Bit)).ToList();

            // All passed over: round again, from the nearest but the one just skipped.
            if (left.Count > 0 && left.All(found => _skipped.Contains(found.Bit)))
            {
                var last = Bit(_spent);

                _skipped.Clear();
                if (last is { } just && left.Any(found => found.Bit != just)) _skipped.Add(just);
            }

            _spent = null;

            next = left
                .Where(found => !_skipped.Contains(found.Bit))
                .Select(found => found.Target)
                .MinBy(target => Bearing.Distance(here.PlayerX, here.PlayerY, target.X, target.Y));

            // Still due with none left here: the next map may have one.
            if (next is not null) _due = false;
        }

        objective.Choose(next);
    }

    /// <summary>What the account has now. Only ever adds: an answer can be older than the last.</summary>
    internal void Learn(AccountAchievement account)
    {
        bool finished;

        lock (_gate)
        {
            if (Achievement != account.Id) return;

            if (Region is { } region)
            {
                // Forwards only, as with entries: an answer can be older than the last.
                if (!account.Done && account.Current <= _counted) return;

                _counted = Math.Max(_counted, account.Current);
                finished = account.Done || _counted >= region.Goal;
                Version++;
            }
            else if (!Found(account, out finished)) return;
        }

        if (finished) Stop();
    }

    /// <summary>Called with the gate held. Whether the account had anything new to say of a
    /// collection's entries.</summary>
    private bool Found(AccountAchievement account, out bool finished)
    {
        var before = _done.Count;

        if (!account.Done) _done.UnionWith(account.Bits ?? []);

        finished = account.Done || _names.Keys.All(_done.Contains);

        if (_done.Count == before && !finished) return false;

        if (objective.Chosen is { } chosen && Bit(chosen) is { } bit && _done.Contains(bit))
        {
            _spent = chosen;
            _due = true;
        }

        Version++;

        return true;
    }

    private void Ask()
    {
        int id;

        lock (_gate)
        {
            if (Achievement is not { } wanted || _asking || _time.GetUtcNow() - _asked < AskEvery) return;

            id = wanted;
            _asking = true;
            _asked = _time.GetUtcNow();
        }

        _ = AskAsync(id);
    }

    private async Task AskAsync(int id)
    {
        try
        {
            if (await progress(id, CancellationToken.None) is { } account) Learn(account);
        }
        catch (Gw2ApiException)
        {
            // Asked again in two minutes. Until then a mark stays that could have gone.
        }
        finally
        {
            lock (_gate) _asking = false;
        }
    }

    private void Clear()
    {
        Achievement = null;
        Region = null;
        Title = string.Empty;
        _places = [];
        _names = new Dictionary<int, string>();
        _done.Clear();
        _reached.Clear();
        _skipped.Clear();
        _spent = null;
        _total = 0;
        _targets.Clear();
        _eventTargets.Clear();
        _counted = 0;
        _camp = null;
        _due = false;
    }

    /// <summary>Called with the gate held. One target per place, for the reason
    /// <see cref="_targets"/> gives.</summary>
    private List<CompassTarget> Events(EventRegion region, MapInfo map)
    {
        var found = new List<CompassTarget>();

        if (map.Id != region.MapId || map.MapArea is not { } area || map.ContinentArea is not { } continent)
            return found;

        foreach (var place in region.Places)
        {
            if (!_eventTargets.TryGetValue(place, out var target))
            {
                var at = MapSpace.ToContinent(place.MapX, place.MapY, area, continent);

                _eventTargets[place] = target = new CompassTarget(
                    place.Name, TargetKind.Event, map.Id, map.Name, at.X, at.Y, Hint: place.Hint);
            }

            found.Add(target);
        }

        return found;
    }

    /// <summary>
    /// Called with the gate held. Two packs that both place an entry agree to within a step, so the
    /// second copy goes; two places further apart are two ways to the same entry, and both stay.
    /// </summary>
    private List<(int Bit, CompassTarget Target)> Missing(MapInfo map)
    {
        var found = new List<(int Bit, CompassTarget Target)>();

        if (map.MapArea is not { } area || map.ContinentArea is not { } continent) return found;

        foreach (var place in _places)
        {
            if (place.MapId != map.Id || _done.Contains(place.Bit)) continue;

            if (!_targets.TryGetValue(place, out var target))
            {
                var (mapX, mapY) = MapSpace.FromMetres(place.MetresX, place.MetresZ);

                if (!MapSpace.Inside(mapX, mapY, area)) continue;

                var at = MapSpace.ToContinent(mapX, mapY, area, continent);

                target = new CompassTarget(
                    _names[place.Bit], TargetKind.Collectible, map.Id, map.Name, at.X, at.Y,
                    Id: Key + place.Bit.ToString(CultureInfo.InvariantCulture), Up: place.MetresUp,
                    Hint: place.Hint is { Length: > 0 } hint ? hint : null);

                _targets[place] = target;
            }

            if (found.Any(other => other.Bit == place.Bit && Bearing.Distance(
                    other.Target.X, other.Target.Y, target.X, target.Y) <= MarkerLibrary.SameThing))
                continue;

            found.Add((place.Bit, target));
        }

        return found;
    }

    private string Key => $"collection/{Achievement?.ToString(CultureInfo.InvariantCulture)}/";

    /// <summary>Which entry a target stands for, or null when it is not one of this collection's.</summary>
    private int? Bit(CompassTarget? target) =>
        Achievement is not null && target is { Kind: TargetKind.Collectible, Id: { } id } &&
        id.StartsWith(Key, StringComparison.Ordinal) &&
        int.TryParse(id.AsSpan(Key.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bit)
            ? bit
            : null;

    /// <summary>
    /// The entries' names, numbered where several share one: twenty-one marks all called "Skyscale
    /// Scale" cannot be told apart in a list. The number is the entry's place in the collection,
    /// which is the one guides use.
    /// </summary>
    private static Dictionary<int, string> Distinct(IReadOnlyDictionary<int, string> names)
    {
        var shared = names.Values.GroupBy(name => name).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet();

        return names.ToDictionary(
            entry => entry.Key,
            entry => shared.Contains(entry.Value) ? $"{entry.Value} #{entry.Key + 1}" : entry.Value);
    }
}
