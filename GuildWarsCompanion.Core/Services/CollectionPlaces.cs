using System.Globalization;
using System.Text;

namespace GuildWarsCompanion.Services;

/// <summary>
/// Where one entry of an achievement is, as a marker pack says it.
///
/// The API says what a collection wants and which entries the account has; where an entry lies it
/// says at most in half a sentence. Packs file their points under the achievement and the entry's
/// position in its bit array, which is the same index the account's progress uses, so the two
/// halves meet without matching a single name.
/// </summary>
/// <param name="Bit">The entry's index in the achievement's own bit array.</param>
/// <param name="Hint">How to get there, in the pack author's English. Empty when they wrote nothing.</param>
public sealed record StoredPlace(
    int AchievementId, int Bit, int MapId, double MetresX, double MetresZ, double? MetresUp,
    string Name, string Hint);

/// <summary>
/// The file the places are kept in, a tab-separated line each, for the reasons
/// <see cref="MarkerLibrary"/> gives for its own.
/// </summary>
public static class CollectionPlaces
{
    public const string Version = "places 1";

    public static string Write(IEnumerable<StoredPlace> places)
    {
        var text = new StringBuilder().AppendLine(Version);

        foreach (var place in places)
            text.Append(place.AchievementId.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(place.Bit.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(place.MapId.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(place.MetresX.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(place.MetresZ.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(place.MetresUp?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty).Append('\t')
                .Append(OneLine(place.Name)).Append('\t')
                .AppendLine(OneLine(place.Hint));

        return text.ToString();
    }

    public static IReadOnlyList<StoredPlace> Read(string text)
    {
        var places = new List<StoredPlace>();

        using var lines = new StringReader(text);

        if (lines.ReadLine()?.Trim() != Version) return places;

        while (lines.ReadLine() is { } line)
        {
            var parts = line.Split('\t');

            if (parts.Length < 8 ||
                !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var achievement) ||
                !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bit) ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var map) ||
                !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
                !double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
                continue;

            double? up = double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var height)
                ? height
                : null;

            places.Add(new StoredPlace(achievement, bit, map, x, z, up, parts[6], parts[7]));
        }

        return places;
    }

    /// <summary>Text with every run of white space, line breaks and tabs among them, as one space.</summary>
    public static string OneLine(string? text) =>
        text is null ? string.Empty : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
