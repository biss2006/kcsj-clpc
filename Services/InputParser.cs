using System.Globalization;
using System.Text;
using kcsj.I18n;
using kcsj.Models;

namespace kcsj.Services;

public static class InputParser
{
    private static readonly char[] Separators = [' ', '\t', ',', '，'];

    public static List<KnownPoint> ReadKnownPointsFile(string filePath) =>
        ParseKnownPoints(File.ReadLines(filePath, Encoding.UTF8), Path.GetFileName(filePath));

    public static List<Observation> ReadObservationsFile(string filePath) =>
        ParseObservations(File.ReadLines(filePath, Encoding.UTF8), Path.GetFileName(filePath));

    public static List<KnownPoint> ParseKnownPointsText(string text) =>
        ParseKnownPoints(SplitText(text), Localization.Get("DataSource_ManualInput"));

    public static List<Observation> ParseObservationsText(string text) =>
        ParseObservations(SplitText(text), Localization.Get("DataSource_ManualInput"));

    public static string BuildKnownPointsPreview(IEnumerable<KnownPoint> points)
    {
        StringBuilder text = new(Localization.Get("Preview_Header_KnownPoints") + "\n");
        foreach (KnownPoint point in points)
        {
            text.AppendLine($"{point.Name}\t{point.Elevation:F4}");
        }

        return text.ToString();
    }

    public static string BuildObservationsPreview(IEnumerable<Observation> observations)
    {
        StringBuilder text = new(Localization.Get("Preview_Header_Observations") + "\n");
        foreach (Observation observation in observations)
        {
            string stations = observation.StationCount?.ToString(CultureInfo.InvariantCulture) ?? "-";
            string customWeight = observation.CustomWeight?.ToString("F6", CultureInfo.InvariantCulture) ?? "-";
            text.AppendLine(
                $"{observation.FromPoint}\t{observation.ToPoint}\t" +
                $"{observation.HeightDiff:F6}\t{observation.Distance:F4}\t" +
                $"{stations}\t{customWeight}");
        }

        return text.ToString();
    }

    private static List<KnownPoint> ParseKnownPoints(IEnumerable<string> lines, string sourceName)
    {
        List<KnownPoint> result = [];
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        int lineNumber = 0;

        foreach (string rawLine in lines)
        {
            lineNumber++;
            string line = rawLine.Trim();
            if (ShouldSkip(line))
            {
                continue;
            }

            string[] parts = SplitLine(line);
            if (parts.Length != 2)
            {
                throw new FormatException(
                    Localization.Format("Error_ParseKnownPointFormat", sourceName, lineNumber));
            }

            string name = parts[0].Trim();
            if (!names.Add(name))
            {
                throw new FormatException(
                    Localization.Format("Error_ParseDuplicateKnownPoint", sourceName, lineNumber, name));
            }

            if (!TryParseNumber(parts[1], out double elevation))
            {
                throw new FormatException(
                    Localization.Format("Error_ParseInvalidElevation", sourceName, lineNumber));
            }

            result.Add(new KnownPoint(name, elevation));
        }

        if (result.Count == 0)
        {
            throw new FormatException(
                Localization.Format("Error_ParseNoKnownPoints", sourceName));
        }

        return result;
    }

    private static List<Observation> ParseObservations(IEnumerable<string> lines, string sourceName)
    {
        List<Observation> result = [];
        int lineNumber = 0;

        foreach (string rawLine in lines)
        {
            lineNumber++;
            string line = rawLine.Trim();
            if (ShouldSkip(line))
            {
                continue;
            }

            string[] parts = SplitLine(line);
            if (parts.Length < 4 || parts.Length > 6)
            {
                throw new FormatException(
                    Localization.Format("Error_ParseObservationFormat", sourceName, lineNumber));
            }

            string from = parts[0].Trim();
            string to = parts[1].Trim();
            if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException(
                    Localization.Format("Error_ParseSameEndpoints", sourceName, lineNumber));
            }

            if (!TryParseNumber(parts[2], out double heightDiff))
            {
                throw new FormatException(
                    Localization.Format("Error_ParseInvalidHeightDiff", sourceName, lineNumber));
            }

            if (!TryParseNumber(parts[3], out double distance) || distance <= 0)
            {
                throw new FormatException(
                    Localization.Format("Error_ParseInvalidDistance", sourceName, lineNumber));
            }

            int? stationCount = null;
            if (parts.Length >= 5 && parts[4] != "-")
            {
                if (!int.TryParse(
                        parts[4],
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int stations) ||
                    stations <= 0)
                {
                    throw new FormatException(
                        Localization.Format("Error_ParseInvalidStationCount", sourceName, lineNumber));
                }

                stationCount = stations;
            }

            double? customWeight = null;
            if (parts.Length == 6 && parts[5] != "-")
            {
                if (!TryParseNumber(parts[5], out double weight) ||
                    !double.IsFinite(weight) ||
                    weight <= 0)
                {
                    throw new FormatException(
                        Localization.Format("Error_ParseInvalidCustomWeight", sourceName, lineNumber));
                }

                customWeight = weight;
            }

            result.Add(new Observation(
                from, to, heightDiff, distance, stationCount, customWeight));
        }

        if (result.Count == 0)
        {
            throw new FormatException(
                Localization.Format("Error_ParseNoObservations", sourceName));
        }

        return result;
    }

    private static string[] SplitText(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');

    private static string[] SplitLine(string line) =>
        line.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool ShouldSkip(string line) =>
        string.IsNullOrWhiteSpace(line) || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal);

    private static bool TryParseNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
}
