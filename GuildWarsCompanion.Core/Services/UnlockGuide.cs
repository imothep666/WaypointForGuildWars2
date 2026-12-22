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
    /// <summary>
    /// The achievement this one is only needed for, and the game never says so: the quartermasters who
    /// sell what Skyscale Medicine wants serve nobody who has not helped them first. Open to anybody
    /// from the start, so having begun it says nothing of how far the unlock has got, and it is behind
    /// the account once what it is for is done.
    /// </summary>
    public int? OnlyFor { get; init; }

    public static UnlockStep Achievement(int id, string? hint = null) => new(UnlockStepKind.Achievement, id, Text: hint);
    public static UnlockStep Mastery(int track, int level) => new(UnlockStepKind.Mastery, track, level);
    public static UnlockStep Story(string text) => new(UnlockStepKind.Story, Text: text);
    public static UnlockStep Helping(int id, int with, string hint) => Achievement(id, hint) with { OnlyFor = with };
}

/// <summary>
/// Steps done together, before the next stage opens. <see cref="Heading"/> is the achievement
/// that counts the stage's parts, where the game has one.
/// </summary>
public sealed record UnlockStage(int? Heading, IReadOnlyList<UnlockStep> Steps);

/// <summary>One way to the unlock: what it needs first, what is worth knowing, and its stages.</summary>
public sealed record UnlockPath(string Title, string Requires, string Note, IReadOnlyList<UnlockStage> Stages);

/// <summary>Something the game unlocks by a route the API does not link up, written out by hand.</summary>
/// <param name="MountType">For a mount, the id <c>/v2/account/mounts/types</c> lists once it is
/// unlocked; null for anything else.</param>
/// <param name="WikiPage">The English wiki page, which has the walkthrough.</param>
public sealed record UnlockGuide(
    string Key, string Name, string? MountType, string WikiPage, IReadOnlyList<UnlockPath> Paths)
{
    /// <summary>For a legendary, its item id, which <c>/v2/account/legendaryarmory</c> lists once made.</summary>
    public int? LegendaryItem { get; init; }
}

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
                        // Three of the medicine's five ingredients are sold by quartermasters who only
                        // deal with somebody who has done ten events for them. It can be done early.
                        UnlockStep.Helping(4740, 4719, L.T("opens the Crystal Bloom Quartermaster, who sells one ingredient of the medicine")),
                        UnlockStep.Helping(4723, 4719, L.T("opens the Olmakhan Quartermaster, who sells one ingredient of the medicine")),
                        UnlockStep.Helping(4715, 4719, L.T("opens the Mist Warden Quartermaster, who sells one ingredient of the medicine")),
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

    /// <summary>
    /// The griffon, Path of Fire: the story, a word with the last spearmarshal, then the Open Skies
    /// collections. The five map collections all count towards Sunspear Sanctuary, whose reward is
    /// the last book of Sunspear Wisdom; On Wings and a Prayer closes it (wiki, Griffon,
    /// "Unlocking").
    /// </summary>
    public static UnlockGuide Griffon => new(
        "griffon",
        L.T("Griffon"),
        "griffon",
        "Griffon",
        [
            new UnlockPath(
                L.T("Path of Fire"),
                L.T("Needs Path of Fire and its story finished."),
                L.T("Ten of the relics are bought from heart merchants for 25 gold each, 250 gold in all. " +
                    "Start before you have it: the eggs and events cost nothing."),
                [
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(3631, L.T("story, the epilogue of Path of Fire"))
                    ]),
                    new UnlockStage(null,
                    [
                        UnlockStep.Story(L.T("Go to the Sunspear Sanctuary above the Yahnur Plateau in the Domain of Vabbi and " +
                                             "talk to the remains of the last spearmarshal: \"I'll see what I can do.\" " +
                                             "That opens the Open Skies collections."))
                    ]),
                    new UnlockStage(3736, // Open Skies: Sunspear Sanctuary
                    [
                        UnlockStep.Achievement(3634), // Crystal Oasis
                        UnlockStep.Achievement(3686), // Desert Highlands
                        UnlockStep.Achievement(3834), // Elon Riverlands
                        UnlockStep.Achievement(3856), // The Desolation
                        UnlockStep.Achievement(3758)  // Domain of Vabbi
                    ]),
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(3662, L.T("books from Kormir's sanctum; the last is the reward of the collection above")),
                        UnlockStep.Achievement(3867, L.T("the writings on the pedestal in the sanctuary: then the griffon is yours"))
                    ])
                ])
        ]);

    /// <summary>
    /// Vision, the Living World Season 4 legendary trinket (wiki, Vision and Vision I: Awakening).
    /// It needs the skyscale with Rift Repair; each episode's mastery achievement gives a part of
    /// one of the six Visions collections, which a Trance Stone opens; Vision I's completion opens
    /// Vision II. The masteries come before the stone: they are in the account's list whether or
    /// not it was bought, so after it they would tick it. The Mystic Forge recipe after that is in the note, since nothing in the API says
    /// which gifts are made.
    /// </summary>
    public static UnlockGuide Vision => new(
        "vision",
        L.T("Vision"),
        null,
        "Vision",
        [
            new UnlockPath(
                L.T("Living World Season 4"),
                L.T("Needs Path of Fire, every episode of Living World Season 4 and the skyscale."),
                L.T("Afterwards, in the Mystic Forge: the Glimpse from Vision II, a Mystic Tribute, a Gift of Prescience " +
                    "(the Shattered Gift of Prescience from Vision I, a Gift of Energy, a Gift of the Mists and 100 Icy " +
                    "Runestones) and a Gift of Arid Mastery make Vision."),
                [
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(4745, L.T("the skyscale; its own guide is under Achievements")),
                        UnlockStep.Mastery(SkyscaleMastery, 1) // Rift Repair
                    ]),
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(3988, L.T("or the Domain of Istan reward track")),
                        UnlockStep.Achievement(4093, L.T("or the Sandswept Isles reward track")),
                        UnlockStep.Achievement(4195, L.T("or the Domain of Kourna reward track")),
                        UnlockStep.Achievement(4359, L.T("no reward track gives its part")),
                        UnlockStep.Achievement(4544, L.T("or the Thunderhead Peaks reward track")),
                        UnlockStep.Achievement(4689, L.T("or the Dragonfall reward track"))
                    ]),
                    new UnlockStage(null,
                    [
                        UnlockStep.Story(L.T("Buy a Trance Stone from a Volatile Magic merchant in a Season 4 map: " +
                                             "it opens the six Visions collections."))
                    ]),
                    new UnlockStage(4762, // Vision I: Awakening
                    [
                        UnlockStep.Achievement(4765), // Visions of Istan
                        UnlockStep.Achievement(4774), // Visions of Sandswept Isles
                        UnlockStep.Achievement(4760), // Visions of Kourna
                        UnlockStep.Achievement(4770), // Visions of Jahai
                        UnlockStep.Achievement(4764), // Visions of Thunderhead Peaks
                        UnlockStep.Achievement(4757)  // Visions of Dragonfall
                    ]),
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(4771, L.T("kneel at 20 Season 4 mastery insights"))
                    ])
                ])
        ])
    {
        LegendaryItem = 91048
    };

    /// <summary>
    /// Aurora, the Living World Season 3 legendary trinket (wiki, Aurora and Aurora: Awakening).
    /// Four episode achievements each give a converter; the four make the Gleam of Sentience in
    /// the Mystic Forge, which sells the Sentient Seed that opens Aurora: Awakening and its six
    /// map Master collections. Those are flagged RequiresUnlock, so they are in the account's list
    /// only once the seed is used, which is what ticks the seed's step. Completing Awakening opens
    /// Aurora II, its prerequisite in the API.
    /// </summary>
    public static UnlockGuide Aurora => new(
        "aurora",
        L.T("Aurora"),
        null,
        "Aurora",
        [
            new UnlockPath(
                L.T("Living World Season 3"),
                L.T("Needs Heart of Thorns and every episode of Living World Season 3."),
                L.T("Start Draconis Mons Master early: it needs A Henge Away from Home, a druid runestone a day for " +
                    "16 days. Afterwards, in the Mystic Forge: the Spark of Sentience from Aurora II, a Mystic Tribute, " +
                    "a Gift of Sentience (the Gift of Valor from Aurora: Awakening, a Gift of Energy, a Gift of the Mists " +
                    "and 100 Icy Runestones) and a Gift of Draconic Mastery make Aurora."),
                [
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(3053, L.T("episode 1: gives the Sentient Anomaly")),
                        UnlockStep.Achievement(3129, L.T("episode 2: gives the Sentient Aberration")),
                        UnlockStep.Achievement(3383, L.T("episode 4: gives the Sentient Oddity")),
                        UnlockStep.Achievement(3429, L.T("episode 5: gives the Sentient Singularity"))
                    ]),
                    new UnlockStage(null,
                    [
                        UnlockStep.Story(L.T("Combine the four in the Mystic Forge into the Gleam of Sentience and buy the " +
                                             "Sentient Seed from it for 1,000 Unbound Magic: it opens Aurora: Awakening."))
                    ]),
                    new UnlockStage(3522, // Aurora: Awakening
                    [
                        UnlockStep.Achievement(3500), // Bloodstone Fen Master
                        UnlockStep.Achievement(3529), // Ember Bay Master
                        UnlockStep.Achievement(3499), // Bitterfrost Frontier Master
                        UnlockStep.Achievement(3491), // Lake Doric Master
                        UnlockStep.Achievement(3547), // Draconis Mons Master
                        UnlockStep.Achievement(3495)  // Siren's Landing Master
                    ]),
                    new UnlockStage(null,
                    [
                        UnlockStep.Achievement(3489, L.T("infuse Xunlai electrum ingots at places across Tyria"))
                    ])
                ])
        ])
    {
        LegendaryItem = 81908
    };

    /// <summary>
    /// The siege turtle, End of Dragons (wiki, Siege Turtle, "Unlocking"). Stomping Around counts
    /// every step, the egg and each talk with Rota among them, so it heads the stage and its
    /// progress says where the account is; its three collections open one by one through Rota.
    /// </summary>
    public static UnlockGuide SiegeTurtle => new(
        "turtle",
        L.T("Siege Turtle"),
        "turtle",
        "Siege Turtle",
        [
            new UnlockPath(
                L.T("End of Dragons"),
                L.T("Needs End of Dragons, with the story far enough to open Dragon's End."),
                L.T("The turtle carries two: whoever rides along is its gunner."),
                [
                    new UnlockStage(null,
                    [
                        UnlockStep.Story(L.T("Get a turtle egg: from the Dragon's End meta event, The Battle for the Jade Sea, " +
                                             "or for 200 Writs of Dragon's End from the peddler there. Bring it to Rota in Arborstone."))
                    ]),
                    new UnlockStage(6176, // Stomping Around
                    [
                        UnlockStep.Achievement(6408, L.T("talk to Rota, then bring the food to Fidget")),
                        UnlockStep.Achievement(6066, L.T("talk to Rota again, then bring the fillets to Fidget")),
                        UnlockStep.Achievement(6099, L.T("talk to Rota again; once it is done, Rota hands you the turtle"))
                    ])
                ])
        ]);

    /// <summary>Every guide, for looking across them.</summary>
    public static IReadOnlyList<UnlockGuide> All => [Skyscale, Griffon, SiegeTurtle, Vision, Aurora];

    public static UnlockGuide? ByKey(string? key) => key?.ToLowerInvariant() switch
    {
        "turtle" => SiegeTurtle,
        "skyscale" => Skyscale,
        "griffon" => Griffon,
        "vision" => Vision,
        "aurora" => Aurora,
        _ => null
    };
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
                                 UnlockStepKind.Achievement => step.OnlyFor is null && Present(step.Id),
                                 UnlockStepKind.Mastery => MasteryDone(step.Id, step.Level) == true,
                                 _ => false
                             });
        }

        bool? StepDone(UnlockStep step, int stage) => step.Kind switch
        {
            UnlockStepKind.Achievement => step.OnlyFor is { } with && AchievementDone(with) == true
                ? true
                : AchievementDone(step.Id),
            UnlockStepKind.Mastery => MasteryDone(step.Id, step.Level),
            // Done once a later stage shows; or, within its own stage, once a sibling does.
            _ => reachedFrom[stage + 1] || path.Stages[stage].Steps.Any(other =>
                other is { Kind: UnlockStepKind.Achievement, OnlyFor: null } && Present(other.Id))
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

    /// <summary>
    /// The achievements of a guide that are begun, open and not done, furthest along first. What
    /// has not been begun is left out: the guide's own page says what comes next, and which of
    /// several unlocks the player means to go for is not in the API.
    /// </summary>
    public static IReadOnlyList<AccountAchievement> Begun(
        UnlockGuide guide, IReadOnlyDictionary<int, AccountAchievement> progress) =>
        [.. guide.Paths
            .SelectMany(path => path.Stages)
            .SelectMany(stage => stage.Steps)
            .Where(step => step.Kind == UnlockStepKind.Achievement &&
                           !(step.OnlyFor is { } with && progress.GetValueOrDefault(with)?.Done == true))
            .Select(step => progress.GetValueOrDefault(step.Id))
            .OfType<AccountAchievement>()
            .Where(step => step is { Done: false, Current: > 0, Max: > 0 } && step.Unlocked != false)
            .DistinctBy(step => step.Id)
            .OrderByDescending(step => (double)step.Current / step.Max)];

    /// <summary>
    /// Whether the account has it, in words. Null when the mount list could not be read.
    /// <paramref name="ways"/> is how many ways in the guide shows.
    /// </summary>
    public static string State(bool? unlocked, int ways = 1) => unlocked switch
    {
        true => L.T("Unlocked on this account."),
        false when ways > 1 => L.T("Not unlocked yet. Either way below is enough."),
        false => L.T("Not unlocked yet."),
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
        var unlocked = await UnlockedAsync(guide, ct);

        return new UnlockGuideView(
            guide.Name,
            UnlockReading.State(unlocked, guide.Paths.Count),
            unlocked,
            guide.WikiPage,
            [.. guide.Paths.Select(path => UnlockReading.Path(path, details, progress, masteries, masteryNames))]);
    }

    /// <summary>
    /// The begun step furthest along in any guide whose unlock the account has not got yet, as a
    /// row for Today; null when there is none. A guide with nothing begun costs no request.
    /// </summary>
    public async Task<TodayRow?> FurthestAsync(CancellationToken ct = default)
    {
        if (await achievements.ProgressAsync(ct: ct) is not { } progress) return null;

        var begun = UnlockGuides.All
            .Select(guide => (Guide: guide, Step: UnlockReading.Begun(guide, progress).FirstOrDefault()))
            .Where(pair => pair.Step is not null)
            .OrderByDescending(pair => (double)pair.Step!.Current / pair.Step.Max);

        foreach (var (guide, step) in begun)
        {
            if (await UnlockedAsync(guide, ct) == true) continue;

            try
            {
                // Kept by id, so the page drawn from what is stored has the name too.
                var named = (await offline.ReadAsync(
                    $"today/guide-step/{step!.Id}", Gw2JsonContext.Default.ListAchievement,
                    token => client.GetAchievementsAsync([step.Id], token), ct)).Value.FirstOrDefault();

                return named is null
                    ? null
                    : new TodayRow(named.Name, step.Current, step.Max, L.F("Guide: {0}", guide.Name),
                        Route: $"achievement?id={step.Id}");
            }
            catch (Gw2ApiException)
            {
                return null;
            }
        }

        return null;
    }

    private async Task<(Dictionary<int, int>?, Dictionary<(int, int), string>)> MasteriesAsync(CancellationToken ct)
    {
        Dictionary<int, int>? reached;
        try
        {
            reached = AccountMastery.Trained((await offline.ReadAsync(
                "account/masteries", Gw2JsonContext.Default.ListAccountMastery,
                client.GetAccountMasteriesAsync, ct)).Value);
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

    /// <summary>Whether the account has it: the mount among its mounts, or the legendary in its armory.</summary>
    private async Task<bool?> UnlockedAsync(UnlockGuide guide, CancellationToken ct)
    {
        try
        {
            if (guide.LegendaryItem is { } item)
            {
                var armory = await offline.ReadAsync(
                    "account/legendaryarmory", Gw2JsonContext.Default.ListArmoryEntry,
                    client.GetLegendaryArmoryAsync, ct);

                return armory.Value.Any(entry => entry.Id == item);
            }

            if (guide.MountType is not { } mountType) return null;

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
