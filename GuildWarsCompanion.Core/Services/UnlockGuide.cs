using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>What one step of an unlock is, and so how the account's state of it is read.</summary>
public enum UnlockStepKind
{
    /// <summary>An achievement, read from the account's progress.</summary>
    Achievement,

    /// <summary>A mastery level, read from the account's mastery tracks.</summary>
    Mastery,

    /// <summary>A word with somebody, or anything else the API says nothing of.</summary>
    Story
}

/// <summary>
/// One step of an unlock. <see cref="Id"/> is the achievement or the mastery track;
/// <see cref="Level"/> the 0-based level of that track; <see cref="Text"/> what a story step says,
/// or for an achievement, what it is for: a story chapter's journal entry reads as its bare name.
/// </summary>
public sealed record UnlockStep(UnlockStepKind Kind, int Id = 0, int Level = 0, string? Text = null)
{
    public static UnlockStep Achievement(int id, string? hint = null) => new(UnlockStepKind.Achievement, id, Text: hint);
    public static UnlockStep Mastery(int track, int level) => new(UnlockStepKind.Mastery, track, level);
    public static UnlockStep Story(string text) => new(UnlockStepKind.Story, Text: text);
}

/// <summary>
/// Steps done together, before the next stage opens. <see cref="Heading"/> is the achievement
/// that counts the stage's parts, where the game has one.
/// </summary>
public sealed record UnlockStage(int? Heading, IReadOnlyList<UnlockStep> Steps);

/// <summary>One way to the unlock: what it needs first, what is worth knowing, and its stages.</summary>
public sealed record UnlockPath(string Title, string Requires, string Note, IReadOnlyList<UnlockStage> Stages);

/// <summary>Something the game unlocks by a route the API does not link up, written out by hand.</summary>
/// <param name="MountType">The id <c>/v2/account/mounts/types</c> lists once it is unlocked.</param>
/// <param name="WikiPage">The English wiki page, which has the walkthrough.</param>
public sealed record UnlockGuide(
    string Key, string Name, string MountType, string WikiPage, IReadOnlyList<UnlockPath> Paths);

/// <summary>
/// The unlocks written out by hand. The API names no prerequisites for any of the skyscale's
/// collections, so the order is the wiki's (Skyscale, "Unlocking"), and the achievement and
/// mastery ids are the API's. Each story chapter is its journal achievement, so it ticks for
/// real; Heart to Heart is the one the API names as Newborn Skyscales' prerequisite. Places are
/// named as the German wiki names them.
/// </summary>
public static class UnlockGuides
{
    /// <summary>Flight Training, Secrets of the Obscure. Its first level is Who Rescues Whom?</summary>
    private const int FlightTraining = 36;

    /// <summary>Skyscale Mount, Living World Season 4. Its second level is Rift Repair.</summary>
    private const int SkyscaleMastery = 21;

    /// <summary>Built on each call, so the words follow the app's language.</summary>
    public static UnlockGuide Skyscale => new(
        "skyscale",
        L.T("Skyscale"),
        "skyscale",
        "Skyscale",
        [
            new UnlockPath(
                L.T("Living World Season 4"),
                L.T("Needs Path of Fire and every episode of Living World Season 4."),
                L.T("The longer way: at least 3 days and 8 hours, since each new collection opens two " +
                    "hours after the last and Skyscale Care takes three days. Only this way trains Rift " +
                    "Repair, which the legendary trinket Vision needs."),
                [
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(4392, L.T("story, A Star to Guide Us (episode 4): opens Sun's Refuge")),
                        UnlockStep.Achievement(4747, L.T("story, War Eternal (episode 6): the first collection then comes by mail to that character"))
                    ]),
                    new UnlockStage(4714,
                    [
                        UnlockStep.Story(L.T("Talk to Gorrik at Skyscale Eyrie in Dragonfall for the next collections.")),
                        UnlockStep.Achievement(4707), // Skyscale Scales
                        UnlockStep.Achievement(4719), // Skyscale Medicine
                        UnlockStep.Achievement(4667), // Skyscale Fever
                        UnlockStep.Achievement(4666)  // Skyscale Eggs
                    ]),
                    new UnlockStage(4712, // Saving Skyscales
                    [
                        UnlockStep.Achievement(4704), UnlockStep.Achievement(4694), UnlockStep.Achievement(4678),
                        UnlockStep.Achievement(4680), UnlockStep.Achievement(4746), UnlockStep.Achievement(4730),
                        UnlockStep.Achievement(4684), UnlockStep.Achievement(4711), UnlockStep.Achievement(4695),
                        UnlockStep.Achievement(4724), UnlockStep.Achievement(4736), UnlockStep.Achievement(4665)
                    ]),
                    new UnlockStage(4693, // Raising Skyscales
                    [
                        UnlockStep.Achievement(4671), // Skyscale Care
                        UnlockStep.Achievement(4725), // Skyscale Treats
                        UnlockStep.Achievement(4733)  // Skyscale Toys
                    ]),
                    new UnlockStage(4675, // Troublesome Skyscales
                    [
                        UnlockStep.Achievement(4692), // Skyscale Lost
                        UnlockStep.Achievement(4662), // Skyscale Reflexes
                        UnlockStep.Achievement(4710)  // Skyscale Stealth
                    ]),
                    new UnlockStage(4745, // Riding Skyscales
                    [
                        UnlockStep.Achievement(4709), // Skyscale Saddle
                        UnlockStep.Achievement(4668)  // Skyscale Flight
                    ]),
                    new UnlockStage(null, [UnlockStep.Mastery(SkyscaleMastery, 1)]) // Rift Repair
                ]),
            new UnlockPath(
                L.T("Secrets of the Obscure"),
                L.T("Needs Secrets of the Obscure."),
                L.T("The quicker way. It does not open the Living World Season 4 mastery track, so Rift " +
                    "Repair and Vision still need the other way. Afterwards the collection A New Look " +
                    "gives a skyscale skin of its own."),
                [
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(7175, L.T("story: the skyscale flies in Secrets of the Obscure maps from then on"))
                    ]),
                    new UnlockStage(null, [UnlockStep.Mastery(FlightTraining, 0)]), // Who Rescues Whom?
                    new UnlockStage(7225, // A New Friend
                    [
                        UnlockStep.Achievement(6993), // Skyscale Growing Comforts
                        UnlockStep.Achievement(6984), // Skyscale Egg Infusions
                        UnlockStep.Achievement(7134)  // Skyscale Saddle Materials
                    ])
                ])
        ]);

    public static UnlockGuide? ByKey(string? key) =>
        string.Equals(key, "skyscale", StringComparison.OrdinalIgnoreCase) ? Skyscale : null;
}

/// <summary>One stage of a path as the account stands: its heading line, if any, and its steps.</summary>
public sealed record UnlockStageView(GoalLine? Heading, IReadOnlyList<GoalLine> Lines)
{
    public bool HasHeading => Heading is not null;
}

/// <summary>One path as the account stands.</summary>
public sealed record UnlockPathView(
    string Title, string Requires, string Note, string StateText, bool Done, IReadOnlyList<UnlockStageView> Stages)
{
    /// <summary>In capitals, as every heading in the app is.</summary>
    public string Heading => Title.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
}

/// <summary>An unlock as the account stands.</summary>
public sealed record UnlockGuideView(string Name, string StateText, bool? Unlocked, string WikiPage,
    IReadOnlyList<UnlockPathView> Paths)
{
    public Color EdgeColor => Unlocked == true ? Theme.Banked : Theme.Brass;
}

/// <summary>
/// The pure half of an unlock guide: the account's state laid over the hand-written steps.
/// </summary>
public static class UnlockReading
{
    /// <summary>
    /// One path, step by step.
    ///
    /// The stages run in order, so the open one is the first with anything left in it, and what
    /// is left there says "next", or "locked" where the account has not unlocked it yet. A talk
    /// with somebody leaves no trace in the API; it counts as done once anything after it is in
    /// the account's list, since nothing after it opens before it is done.
    /// </summary>
    /// <param name="details">The achievements, in the phone's language, by id.</param>
    /// <param name="progress">The account's achievements; null when they could not be read.</param>
    /// <param name="masteries">The account's tracks, by id, at their 0-based level; null when unread.</param>
    /// <param name="masteryNames">Mastery level names, by track and level.</param>
    public static UnlockPathView Path(
        UnlockPath path,
        IReadOnlyDictionary<int, Achievement> details,
        IReadOnlyDictionary<int, AccountAchievement>? progress,
        IReadOnlyDictionary<int, int>? masteries,
        IReadOnlyDictionary<(int Track, int Level), string> masteryNames)
    {
        var known = progress is not null;

        bool? AchievementDone(int id) => known ? progress!.GetValueOrDefault(id)?.Done == true : null;
        // In the account's list at all: unlocked, and so past whatever opens it.
        bool Present(int id) => progress?.ContainsKey(id) == true;
        bool Locked(int id) => AchievementGuides.IsLocked(
            AchievementGuides.RequiresUnlock(details.GetValueOrDefault(id)), progress?.GetValueOrDefault(id), known);
        bool? MasteryDone(int track, int level) =>
            masteries is null ? null : masteries.TryGetValue(track, out var reached) && reached >= level;

        // Whether anything at or after this stage shows the account got this far.
        var reachedFrom = new bool[path.Stages.Count + 1];
        for (var i = path.Stages.Count - 1; i >= 0; i--)
        {
            var stage = path.Stages[i];
            reachedFrom[i] = reachedFrom[i + 1]
                             || (stage.Heading is { } heading && Present(heading))
                             || stage.Steps.Any(step => step.Kind switch
                             {
                                 UnlockStepKind.Achievement => Present(step.Id),
                                 UnlockStepKind.Mastery => MasteryDone(step.Id, step.Level) == true,
                                 _ => false
                             });
        }

        bool? StepDone(UnlockStep step, int stage) => step.Kind switch
        {
            UnlockStepKind.Achievement => AchievementDone(step.Id),
            UnlockStepKind.Mastery => MasteryDone(step.Id, step.Level),
            // Done once a later stage shows; or, within its own stage, once a sibling does.
            _ => reachedFrom[stage + 1] || path.Stages[stage].Steps.Any(other =>
                other.Kind == UnlockStepKind.Achievement && Present(other.Id))
                ? true
                : known ? false : null
        };

        bool StageDone(int index) =>
            path.Stages[index].Steps.All(step => StepDone(step, index) == true)
            && (path.Stages[index].Heading is not { } heading || AchievementDone(heading) != false);

        // The open stage: the first with anything left. None while nothing is known.
        int? open = known || masteries is not null
            ? Enumerable.Range(0, path.Stages.Count).Cast<int?>().FirstOrDefault(i => !StageDone(i!.Value))
            : null;

        string? Note(int stage, bool? done, int achievementId)
        {
            if (stage != open || done != false) return null;
            if (achievementId > 0 && Locked(achievementId)) return L.T("locked");

            return achievementId > 0 && progress?.GetValueOrDefault(achievementId) is { Max: > 0, Current: > 0 } started
                ? L.F("next · {0}", AchievementProgress.ProgressText(
                    new Tracked(achievementId, started.Current, started.Max, false)))
                : L.T("next");
        }

        string AchievementName(int id) => details.GetValueOrDefault(id)?.Name ?? L.F("Achievement {0}", id);

        var stages = path.Stages.Select((stage, index) =>
        {
            GoalLine? heading = stage.Heading is { } id
                ? new GoalLine(AchievementName(id), AchievementDone(id) == true, $"achievement?id={id}")
                : null;

            var lines = stage.Steps.Select(step =>
            {
                var done = StepDone(step, index);

                return step.Kind switch
                {
                    UnlockStepKind.Achievement => new GoalLine(
                        step.Text is { Length: > 0 } hint
                            ? $"{AchievementName(step.Id)} — {hint}"
                            : AchievementName(step.Id),
                        done == true,
                        $"achievement?id={step.Id}", Note: Note(index, done, step.Id)),
                    UnlockStepKind.Mastery => new GoalLine(
                        L.F("Mastery: {0}", masteryNames.GetValueOrDefault((step.Id, step.Level))
                                            ?? L.F("track {0}, level {1}", step.Id, step.Level + 1)),
                        done == true, Note: Note(index, done, 0)),
                    _ => new GoalLine(step.Text ?? string.Empty, done == true, Note: Note(index, done, 0))
                };
            }).ToList();

            return new UnlockStageView(heading, lines);
        }).ToList();

        var steps = stages.SelectMany(stage => stage.Lines).ToList();
        var allDone = steps.All(line => line.Done);

        var state = !known && masteries is null
            ? L.T("Progress needs an API key with the 'progression' permission.")
            : allDone
                ? L.T("Done")
                : L.F("{0:N0} of {1:N0} steps", steps.Count(line => line.Done), steps.Count);

        return new UnlockPathView(path.Title, path.Requires, path.Note, state, allDone, stages);
    }

    /// <summary>Whether the account has it, in words. Null when the mount list could not be read.</summary>
    public static string State(bool? unlocked) => unlocked switch
    {
        true => L.T("Unlocked on this account."),
        false => L.T("Not unlocked yet. Either way below is enough."),
        null => L.T("Whether it is unlocked needs an API key with the 'unlocks' permission.")
    };
}

/// <summary>
/// An unlock guide filled in for the account: the achievement names in the phone's language,
/// the progress, the mastery tracks, and whether the mount is there already.
/// </summary>
public sealed class UnlockGuideService(
    Gw2Client client, OfflineReader offline, AchievementGuideService achievements)
{
    public async Task<UnlockGuideView> GetAsync(UnlockGuide guide, CancellationToken ct = default)
    {
        var ids = guide.Paths
            .SelectMany(path => path.Stages)
            .SelectMany(stage => stage.Steps
                .Where(step => step.Kind == UnlockStepKind.Achievement)
                .Select(step => step.Id)
                .Concat(stage.Heading is { } heading ? [heading] : []))
            .Distinct()
            .ToList();

        Dictionary<int, Achievement> details;
        try
        {
            details = (await client.GetAchievementsAsync(ids, ct)).ToDictionary(a => a.Id);
        }
        catch (Gw2ApiException)
        {
            details = [];
        }

        var progress = await achievements.ProgressAsync(fresh: true, ct: ct);
        var (masteries, masteryNames) = await MasteriesAsync(ct);
        var unlocked = await UnlockedAsync(guide.MountType, ct);

        return new UnlockGuideView(
            guide.Name,
            UnlockReading.State(unlocked),
            unlocked,
            guide.WikiPage,
            [.. guide.Paths.Select(path => UnlockReading.Path(path, details, progress, masteries, masteryNames))]);
    }

    private async Task<(Dictionary<int, int>?, Dictionary<(int, int), string>)> MasteriesAsync(CancellationToken ct)
    {
        Dictionary<int, int>? reached;
        try
        {
            reached = (await offline.ReadAsync(
                    "account/masteries", Gw2JsonContext.Default.ListAccountMastery,
                    client.GetAccountMasteriesAsync, ct))
                .Value.ToDictionary(track => track.Id, track => track.Level);
        }
        catch (Gw2ApiException)
        {
            reached = null;
        }

        var names = new Dictionary<(int, int), string>();
        try
        {
            foreach (var track in await client.GetMasteriesAsync(ct))
                for (var level = 0; level < (track.Levels?.Count ?? 0); level++)
                    names[(track.Id, level)] = track.Levels![level].Name;
        }
        catch (Gw2ApiException)
        {
            // Unnamed levels still say which track and level; see UnlockReading.
        }

        return (reached, names);
    }

    private async Task<bool?> UnlockedAsync(string mountType, CancellationToken ct)
    {
        try
        {
            var mounts = await offline.ReadAsync(
                "account/mounts/types", Gw2JsonContext.Default.ListString,
                client.GetAccountMountTypesAsync, ct);

            return mounts.Value.Contains(mountType, StringComparer.OrdinalIgnoreCase);
        }
        catch (Gw2ApiException)
        {
            return null;
        }
    }
}
