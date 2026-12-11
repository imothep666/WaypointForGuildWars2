using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

using GuildWarsCompanion.Data;
using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>
/// What the wiki says about one achievement: the how, which the API never carries.
///
/// <paramref name="Url"/> is where the full page is, for the button under it.
/// <paramref name="Summary"/> is the wiki's own description, or a dedicated page's first
/// paragraph. <paramref name="Notes"/> are the tips the wiki's editors left.
/// <paramref name="Steps"/> are the rows of a walkthrough or collection table: one place, one
/// item, and where it comes from.
/// </summary>
public sealed record WikiAchievement(
    string Url, string? Summary, string? Notes, IReadOnlyList<WikiStep>? Entries)
{
    /// <summary>Each entry as one line: "Chest 1 — First Level: up some ramps".</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Steps => (Entries ?? []).Select(entry => entry.Line).ToList();

    public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public bool HasSteps => Entries is { Count: > 0 };

    /// <summary>Whether the wiki had anything to say beyond its address.</summary>
    public bool HasText => HasSummary || HasNotes || HasSteps;
}

/// <summary>
/// One row of a walkthrough or collection table: the thing, and where it comes from when the
/// wiki says.
/// </summary>
public sealed record WikiStep(string Name, string? How)
{
    public string Line => How is { Length: > 0 } ? $"{Name} — {How}" : Name;
}

/// <summary>
/// Reading an achievement's guide from the English Guild Wars 2 Wiki.
///
/// The wiki keeps achievements in two shapes, and both were checked against the live pages:
///
/// <list type="bullet">
/// <item>Most live as a row on their category's page, <c>{{Achievement table row | id = 1101 |
/// description = … | notes = …}}</c>. Asking for the achievement's name redirects there. The row
/// is found by its id, never its name: one category page holds dozens.</item>
/// <item>Bigger ones have a page of their own, with <c>{{Achievement box}}</c>, a first paragraph
/// saying what it is, and a walkthrough or a collection table: one row per chest or item and where
/// it is found. A category row names that page as <c>page = …</c>.</item>
/// </list>
///
/// English only, whatever the phone's language: the other wikis do not keep these tables, and the
/// English names are the ones every guide uses.
/// </summary>
public sealed partial class AchievementWiki(SnapshotStore snapshots)
{
    public const string Root = "https://wiki.guildwars2.com/";

    private static readonly HttpClient Http = Client();

    /// <summary>
    /// The guide for one achievement, by its English name. Kept on the phone once read, so it is
    /// there on the train; with no connection and nothing kept, null.
    /// </summary>
    public async Task<WikiAchievement?> GetAsync(int id, string englishName, CancellationToken ct = default)
    {
        var key = $"achievement-wiki/{id}";

        try
        {
            var found = await FetchAsync(id, englishName, ct);

            await snapshots.SaveAsync(key, found, Gw2JsonContext.Default.WikiAchievement, ct);

            return found;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException
                                       or InvalidOperationException
                                   || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return (await snapshots.LoadAsync(key, Gw2JsonContext.Default.WikiAchievement, ct))?.Value;
        }
    }

    private static async Task<WikiAchievement> FetchAsync(int id, string englishName, CancellationToken ct)
    {
        if (await PageAsync(englishName, ct) is not { } page)
            return new WikiAchievement(Wiki.UrlFor(englishName), null, null, []);

        if (Row(page.Text, id) is { } row)
        {
            var notes = Plain(row.GetValueOrDefault("notes"));
            var description = Plain(row.GetValueOrDefault("description"));

            // A row that names a page of its own: the walkthrough is there.
            if (row.GetValueOrDefault("page") is { Length: > 0 } own
                && await PageAsync(Plain(own) ?? own, ct) is { } dedicated)
            {
                return new WikiAchievement(
                    ArticleUrl(dedicated.Title),
                    Intro(dedicated.Text) ?? description,
                    notes,
                    Steps(dedicated.Text));
            }

            return new WikiAchievement(
                $"{ArticleUrl(page.Title)}#achievement{id}", description, notes, []);
        }

        return Elsewhere(page.Title, page.Text, page.Fragment, page.Redirected, englishName);
    }

    /// <summary>
    /// The guide from a page that has no table row for the achievement: a section a redirect
    /// points at, or the achievement's own page. Nothing at all when the page is about something
    /// else — a link to the wiki still serves, wrong text does not.
    /// </summary>
    public static WikiAchievement Elsewhere(
        string title, string text, string? fragment, bool redirected, string englishName)
    {
        // A section of a bigger page: Maguuma Explorer redirects to the region's page, to the
        // heading that lists the areas most often missed. The rest of that page is about the region.
        if (fragment is { Length: > 0 })
        {
            if (Section(text, fragment) is { } section)
                return new WikiAchievement(
                    $"{ArticleUrl(title)}#{Uri.EscapeDataString(fragment.Replace(' ', '_'))}",
                    Plain(section), null, Steps(section));

            // The heading is gone, so the rest of the page is all there is, and it is about
            // something else: Fashion Forward redirects to "Fashion#Fashion Forward", and the
            // Fashion page is about the hero panel's tab, with no such heading.
            return new WikiAchievement(Wiki.UrlFor(englishName), null, null, []);
        }

        // Redirected to a page without an achievement box: the name was taken by something else.
        if (redirected && !text.Contains("{{Achievement box", StringComparison.OrdinalIgnoreCase))
            return new WikiAchievement(Wiki.UrlFor(englishName), null, null, []);

        // Its own page.
        return new WikiAchievement(ArticleUrl(title), Intro(text), null, Steps(text));
    }

    /// <summary>
    /// One page's title and wikitext, following redirects; null when there is none.
    /// <c>Fragment</c> is the heading a redirect points at, when it points at one.
    /// </summary>
    private static async Task<(string Title, string Text, string? Fragment, bool Redirected)?> PageAsync(
        string title, CancellationToken ct)
    {
        var address = $"{Root}api.php?action=parse&format=json&formatversion=2&redirects=1" +
                      $"&prop=wikitext&page={Uri.EscapeDataString(title)}";

        using var document = JsonDocument.Parse(await Http.GetStringAsync(address, ct));

        if (!document.RootElement.TryGetProperty("parse", out var parse)) return null;

        string? fragment = null;
        var redirected = false;

        if (parse.TryGetProperty("redirects", out var redirects))
        {
            foreach (var redirect in redirects.EnumerateArray())
            {
                redirected = true;

                if (redirect.TryGetProperty("tofragment", out var to))
                    fragment = to.GetString();
            }
        }

        return (parse.GetProperty("title").GetString() ?? title,
                parse.GetProperty("wikitext").GetString() ?? string.Empty,
                fragment,
                redirected);
    }

    private static string ArticleUrl(string title) =>
        $"{Root}wiki/{Uri.EscapeDataString(title.Replace(' ', '_')).Replace("%2F", "/")}";

    // --- reading the wikitext --------------------------------------------

    /// <summary>
    /// The named parameters of the <c>Achievement table row</c> whose id is this one, or null when
    /// the page has none. A row's parameters run to the template's closing braces, and a value can
    /// span lines: tiers and objectives are one per line.
    /// </summary>
    public static Dictionary<string, string>? Row(string wikitext, int id)
    {
        foreach (var body in Templates(wikitext, "Achievement table row"))
        {
            var fields = Named(body);

            if (fields.TryGetValue("id", out var value) && value.Trim() == id.ToString())
                return fields;
        }

        return null;
    }

    /// <summary>
    /// A dedicated page's opening: the prose before its first heading, without the images and
    /// notices that sit above it. Null when there is none.
    /// </summary>
    public static string? Intro(string wikitext)
    {
        var heading = Heading().Match(wikitext);
        var opening = heading.Success ? wikitext[..heading.Index] : wikitext;

        return Plain(opening);
    }

    /// <summary>
    /// The text under one heading, down to the next heading of the same level or above. Null when
    /// the page has no such heading.
    /// </summary>
    public static string? Section(string wikitext, string heading)
    {
        var lines = wikitext.Split('\n');
        var level = 0;
        var taken = new List<string>();

        foreach (var line in lines)
        {
            var match = HeadingLine().Match(line.TrimEnd('\r'));

            if (level == 0)
            {
                if (match.Success && string.Equals(match.Groups[2].Value.Trim(), heading.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                    level = match.Groups[1].Value.Length;

                continue;
            }

            if (match.Success && match.Groups[1].Value.Length <= level) break;

            taken.Add(line);
        }

        return level == 0 ? null : string.Join('\n', taken);
    }

    /// <summary>
    /// The rows of the page's walkthrough or collection table, as "what — where" lines.
    ///
    /// Objectives rows are <c>{{Objectives table row|Chest 1|First Level: up some ramps}}</c> and
    /// collection rows <c>{{collection table row | Item | Complete …}}</c>: both positional, the
    /// thing first and the how after. A row with no how is still worth its name, since that is
    /// what to look up.
    /// </summary>
    public static IReadOnlyList<WikiStep> Steps(string wikitext)
    {
        var steps = new List<WikiStep>();

        foreach (var kind in (string[])["Objectives table row", "collection table row"])
        {
            foreach (var body in Templates(wikitext, kind))
            {
                var parts = Positional(body).Select(Plain).Where(part => !string.IsNullOrWhiteSpace(part)).ToList();

                if (parts.Count == 0) continue;

                steps.Add(new WikiStep(parts[0]!, parts.Count == 1 ? null : string.Join(" ", parts.Skip(1))));
            }
        }

        return steps;
    }

    /// <summary>
    /// What a name is matched by against a wiki row: case and spacing aside, and without the
    /// wiki's own disambiguation in brackets — "White Mantle Elite Guard Mask (heavy skin)" is
    /// the skin the API calls "White Mantle Elite Guard Mask".
    /// </summary>
    public static string MatchKey(string name)
    {
        var key = Bracketed().Replace(name, string.Empty);

        return Spaces().Replace(key, " ").Trim().ToLowerInvariant();
    }

    /// <summary>
    /// The bodies of every use of a template on the page, case-insensitive in its name as the wiki
    /// is ("Collection table row" and "collection table row" are both in use), with nested
    /// templates kept whole inside them.
    /// </summary>
    private static IEnumerable<string> Templates(string wikitext, string name)
    {
        var at = 0;

        while (true)
        {
            var start = wikitext.IndexOf("{{" + name, at, StringComparison.OrdinalIgnoreCase);
            if (start < 0) yield break;

            var bodyStart = start + 2 + name.Length;

            // "{{Achievement table rows}}" is another template; only a parameter or the end may follow.
            var next = bodyStart < wikitext.Length ? wikitext[bodyStart] : '}';
            if (next is not ('|' or '}' or ' ' or '\n' or '\r'))
            {
                at = bodyStart;
                continue;
            }

            var end = Close(wikitext, start);
            if (end < 0) yield break;

            yield return wikitext[bodyStart..end];

            at = end + 2;
        }
    }

    /// <summary>Where the template opened at <paramref name="start"/> closes, counting nested ones.</summary>
    private static int Close(string text, int start)
    {
        var depth = 0;

        for (var i = start; i < text.Length - 1; i++)
        {
            if (text[i] == '{' && text[i + 1] == '{')
            {
                depth++;
                i++;
            }
            else if (text[i] == '}' && text[i + 1] == '}')
            {
                depth--;
                if (depth == 0) return i;
                i++;
            }
        }

        return -1;
    }

    /// <summary>A template body cut at its own pipes, leaving those inside links and nested templates.</summary>
    private static List<string> Split(string body)
    {
        var parts = new List<string>();
        var depth = 0;
        var from = 0;

        for (var i = 0; i < body.Length; i++)
        {
            var two = i + 1 < body.Length ? body.Substring(i, 2) : string.Empty;

            if (two is "{{" or "[[")
            {
                depth++;
                i++;
            }
            else if (two is "}}" or "]]")
            {
                depth = Math.Max(0, depth - 1);
                i++;
            }
            else if (body[i] == '|' && depth == 0)
            {
                parts.Add(body[from..i]);
                from = i + 1;
            }
        }

        parts.Add(body[from..]);

        // What precedes the first pipe is the rest of the template's name line.
        return parts.Skip(1).ToList();
    }

    private static Dictionary<string, string> Named(string body)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var part in Split(body))
        {
            var equals = part.IndexOf('=');
            if (equals <= 0) continue;

            fields[part[..equals].Trim()] = part[(equals + 1)..].Trim();
        }

        return fields;
    }

    private static IEnumerable<string> Positional(string body) =>
        Split(body).Where(part => !NamedParameter().IsMatch(part)).Select(part => part.Trim());

    /// <summary>
    /// Wikitext as something to read: links as their words, templates that name a thing as that
    /// name, and everything else that is layout — images, references, notices — gone.
    /// </summary>
    public static string? Plain(string? wikitext)
    {
        if (string.IsNullOrWhiteSpace(wikitext)) return null;

        var text = Comments().Replace(wikitext, string.Empty);
        text = MagicWords().Replace(text, string.Empty);
        text = References().Replace(text, string.Empty);
        text = Files().Replace(text, string.Empty);

        // Innermost templates first, until none is left: {{item icon|X}} inside a sentence keeps X.
        string before;
        do
        {
            before = text;
            text = InnerTemplate().Replace(text, match => TemplateText(match.Groups[1].Value));
        } while (text != before);

        text = PipedLink().Replace(text, "$1");
        text = Link().Replace(text, "$1");
        text = ExternalLink().Replace(text, "$1");
        text = text.Replace("'''", string.Empty).Replace("''", string.Empty);
        text = Tags().Replace(text, string.Empty);
        text = Bullet().Replace(text, "• ");
        text = Spaces().Replace(text, " ");
        text = Blank().Replace(text, "\n\n");

        text = text.Replace("&nbsp;", " ").Replace("&amp;", "&").Trim();

        return text.Length == 0 ? null : text;
    }

    /// <summary>
    /// A template inside prose, reduced to its words. Those that name a thing — <c>{{item
    /// icon|Mystic Coin}}</c>, <c>{{currency|Karma}}</c> — become that name; the rest are layout
    /// and go.
    /// </summary>
    private static string TemplateText(string body)
    {
        var parts = body.Split('|');
        var name = parts[0].Trim().ToLowerInvariant();

        var first = parts.Skip(1).Select(part => part.Trim())
            .FirstOrDefault(part => part.Length > 0 && !part.Contains('='));

        return name switch
        {
            _ when first is null => string.Empty,
            _ when name.EndsWith(" icon") || name.EndsWith(" link") || name is "item" or "currency"
                or "skill" or "trait" or "effect" or "w" or "pl" => first,
            _ => string.Empty
        };
    }

    [GeneratedRegex(@"^==[^=\n].*$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"\s*\([^)]*\)\s*$")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"^(=+)\s*(.*?)\s*\1\s*$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^\s*[A-Za-z][\w ]*=")]
    private static partial Regex NamedParameter();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"__[A-Z]+__")]
    private static partial Regex MagicWords();

    [GeneratedRegex(@"<ref[^>/]*/>|<ref[^>]*>.*?</ref>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex References();

    [GeneratedRegex(@"\[\[(?:File|Image|Category):[^\[\]]*(?:\[\[[^\]]*\]\][^\[\]]*)*\]\]", RegexOptions.IgnoreCase)]
    private static partial Regex Files();

    [GeneratedRegex(@"\{\{([^{}]*)\}\}")]
    private static partial Regex InnerTemplate();

    [GeneratedRegex(@"\[\[[^\[\]|]*\|([^\[\]]*)\]\]")]
    private static partial Regex PipedLink();

    [GeneratedRegex(@"\[\[([^\[\]|]*)\]\]")]
    private static partial Regex Link();

    [GeneratedRegex(@"\[https?://[^\s\]]+\s+([^\]]*)\]")]
    private static partial Regex ExternalLink();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"^\*+\s*", RegexOptions.Multiline)]
    private static partial Regex Bullet();

    [GeneratedRegex(@"[ \t]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*\n\s*\n\s*")]
    private static partial Regex Blank();

    private static HttpClient Client()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        http.DefaultRequestHeaders.UserAgent.ParseAdd("GuildWarsCompanion/1.0");

        return http;
    }
}
