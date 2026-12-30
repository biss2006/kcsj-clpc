using System;
using System.Collections.Generic;
using System.Linq;
using kcsj.I18n;
using kcsj.Models;

namespace kcsj.Services
{
    public class DataCheckResult
    {
        public List<string> Errors { get; } = new();
        public List<string> Warnings { get; } = new();
        public List<string> Infos { get; } = new();

        public bool IsValid => Errors.Count == 0;

        public string ToLogText()
        {
            var lines = new List<string>();

            lines.Add(Localization.Get("DataCheck_LogHeader"));

            foreach (string info in Infos)
            {
                lines.Add(Localization.Get("DataCheck_PrefixInfo") + info);
            }

            foreach (string warning in Warnings)
            {
                lines.Add(Localization.Get("WarningPrefix") + warning);
            }

            foreach (string error in Errors)
            {
                lines.Add(Localization.Get("DataCheck_PrefixError") + error);
            }

            lines.Add(Localization.Get(IsValid ? "DataCheck_Passed" : "DataCheck_Failed"));

            return string.Join(Environment.NewLine, lines);
        }
    }

    public static class DataCheck
    {
        public static DataCheckResult Check(
            List<KnownPoint> knownPoints,
            List<Observation> observations,
            AdjustmentOptions? options = null)
        {
            var result = new DataCheckResult();
            options ??= new AdjustmentOptions();

            if (knownPoints == null || knownPoints.Count == 0)
            {
                result.Errors.Add(Localization.Get("DataCheck_NoKnownPoints"));
            }
            else
            {
                result.Infos.Add(Localization.Format("Log_KnownPointsCount", knownPoints.Count));
            }

            if (observations == null || observations.Count == 0)
            {
                result.Errors.Add(Localization.Get("DataCheck_NoObservations"));
            }
            else
            {
                result.Infos.Add(Localization.Format("Log_ObservationsCount", observations.Count));
            }

            if (!result.IsValid)
            {
                return result;
            }

            CheckKnownPoints(knownPoints!, result);
            CheckObservations(observations!, result);
            CheckWeightModel(observations!, options, result);
            CheckNetwork(knownPoints!, observations!, result);
            CheckRedundancy(knownPoints!, observations!, result);

            return result;
        }

        private static void CheckWeightModel(
            List<Observation> observations,
            AdjustmentOptions options,
            DataCheckResult result)
        {
            if (!Enum.IsDefined(options.WeightModel))
            {
                result.Errors.Add(Localization.Get("Error_UnsupportedWeightModel"));
                return;
            }

            if (options.WeightModel == WeightModel.StationCount)
            {
                for (int i = 0; i < observations.Count; i++)
                {
                    if (observations[i].StationCount is null)
                    {
                        result.Errors.Add(Localization.Format(
                            "Error_ObservationMissingStationCount", i + 1));
                    }
                }
            }
            else if (options.WeightModel == WeightModel.CustomWeight)
            {
                for (int i = 0; i < observations.Count; i++)
                {
                    if (observations[i].CustomWeight is null)
                    {
                        result.Errors.Add(Localization.Format(
                            "Error_ObservationMissingCustomWeight", i + 1));
                    }
                }
            }
        }

        private static void CheckKnownPoints(
            List<KnownPoint> knownPoints,
            DataCheckResult result)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < knownPoints.Count; i++)
            {
                KnownPoint point = knownPoints[i];

                if (string.IsNullOrWhiteSpace(point.Name))
                {
                    result.Errors.Add(Localization.Format(
                        "DataCheck_KnownPointEmptyName", i + 1));
                    continue;
                }

                string name = point.Name.Trim();

                if (!names.Add(name))
                {
                    result.Errors.Add(Localization.Format("Error_DuplicateKnownPoint", name));
                }

                if (double.IsNaN(point.Elevation) || double.IsInfinity(point.Elevation))
                {
                    result.Errors.Add(Localization.Format(
                        "Error_KnownPointInvalidElevation", name));
                }
            }
        }

        private static void CheckObservations(
            List<Observation> observations,
            DataCheckResult result)
        {
            var edges = new HashSet<EdgeKey>(EdgeKeyComparer.Instance);

            for (int i = 0; i < observations.Count; i++)
            {
                Observation obs = observations[i];

                if (string.IsNullOrWhiteSpace(obs.FromPoint))
                {
                    result.Errors.Add(Localization.Format(
                        "DataCheck_ObservationEmptyFrom", i + 1));
                    continue;
                }

                if (string.IsNullOrWhiteSpace(obs.ToPoint))
                {
                    result.Errors.Add(Localization.Format(
                        "DataCheck_ObservationEmptyTo", i + 1));
                    continue;
                }

                string from = obs.FromPoint.Trim();
                string to = obs.ToPoint.Trim();

                if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                {
                    result.Errors.Add(Localization.Format(
                        "Error_ObservationSameEndpoints", i + 1, from));
                }

                if (double.IsNaN(obs.HeightDiff) || double.IsInfinity(obs.HeightDiff))
                {
                    result.Errors.Add(Localization.Format(
                        "Error_ObservationInvalidHeightDiff", i + 1));
                }

                if (double.IsNaN(obs.Distance) || double.IsInfinity(obs.Distance))
                {
                    result.Errors.Add(Localization.Format(
                        "DataCheck_ObservationDistanceNotNumber", i + 1));
                }
                else if (obs.Distance <= 0)
                {
                    result.Errors.Add(Localization.Format(
                        "Error_ObservationInvalidDistance", i + 1));
                }

                if (obs.StationCount is <= 0)
                {
                    result.Errors.Add(Localization.Format(
                        "Error_ObservationInvalidStationCount", i + 1));
                }

                if (obs.CustomWeight is { } customWeight &&
                    (!double.IsFinite(customWeight) || customWeight <= 0))
                {
                    result.Errors.Add(Localization.Format(
                        "Error_ObservationInvalidCustomWeight", i + 1));
                }

                EdgeKey edge = string.Compare(from, to, StringComparison.OrdinalIgnoreCase) < 0
                    ? new EdgeKey(from, to)
                    : new EdgeKey(to, from);

                if (!edges.Add(edge))
                {
                    result.Warnings.Add(Localization.Format(
                        "DataCheck_DuplicateEdge", i + 1, from, to));
                }
            }
        }

        private static void CheckNetwork(
            List<KnownPoint> knownPoints,
            List<Observation> observations,
            DataCheckResult result)
        {
            if (!result.IsValid)
            {
                return;
            }

            NetworkTopology topology = NetworkTopology.Build(knownPoints, observations);

            foreach (string name in topology.UnconnectedPoints
                         .OrderBy(item => item, StringComparer.OrdinalIgnoreCase))
            {
                result.Errors.Add(Localization.Format("Error_UnconnectedPoints", name));
            }

            result.Infos.Add(Localization.Format(
                "DataCheck_TotalPoints", topology.AllPointNames.Count));
            result.Infos.Add(Localization.Format(
                "Report_UnknownCount", topology.UnknownNames.Count));

            foreach (LoopClosureResult closure in topology.LoopClosures)
            {
                string indices = FormatObservationIndices(closure.ObservationIndices);
                result.Infos.Add(Localization.Format(
                    "DataCheck_LoopClosure",
                    indices,
                    closure.Misclosure,
                    closure.TotalDistanceKm,
                    closure.NormalizedMisclosure));
            }

            foreach (KnownPointClosureResult closure in topology.KnownPointClosures)
            {
                string indices = FormatObservationIndices(closure.ObservationIndices);
                result.Infos.Add(Localization.Format(
                    "DataCheck_KnownPointClosure",
                    closure.FromPoint,
                    closure.ToPoint,
                    indices,
                    closure.ObservedHeightDifference,
                    closure.KnownHeightDifference,
                    closure.Misclosure,
                    closure.RouteDistanceKm));
            }
        }

        private static string FormatObservationIndices(IReadOnlyList<int> indices) =>
            string.Join(", ", indices.Select(index => (index + 1).ToString()));

        private static void CheckRedundancy(
            List<KnownPoint> knownPoints,
            List<Observation> observations,
            DataCheckResult result)
        {
            if (!result.IsValid)
            {
                return;
            }

            var knownNames = new HashSet<string>(
                knownPoints.Select(p => p.Name.Trim()),
                StringComparer.OrdinalIgnoreCase);

            var allNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KnownPoint point in knownPoints)
            {
                allNames.Add(point.Name.Trim());
            }

            foreach (Observation obs in observations)
            {
                allNames.Add(obs.FromPoint.Trim());
                allNames.Add(obs.ToPoint.Trim());
            }

            int unknownCount = allNames.Count(name => !knownNames.Contains(name));
            int observationCount = observations.Count;
            int redundancy = observationCount - unknownCount;

            result.Infos.Add(Localization.Format(
                "DataCheck_Redundancy", observationCount, unknownCount, redundancy));

            if (observationCount < unknownCount)
            {
                result.Errors.Add(Localization.Get("Error_InsufficientObservationsCheck"));
            }
            else if (redundancy == 0)
            {
                result.Warnings.Add(Localization.Get("Warning_ZeroRedundancy"));
            }
        }

        private readonly record struct EdgeKey(string First, string Second);

        private sealed class EdgeKeyComparer : IEqualityComparer<EdgeKey>
        {
            public static EdgeKeyComparer Instance { get; } = new();

            public bool Equals(EdgeKey x, EdgeKey y) =>
                StringComparer.OrdinalIgnoreCase.Equals(x.First, y.First) &&
                StringComparer.OrdinalIgnoreCase.Equals(x.Second, y.Second);

            public int GetHashCode(EdgeKey obj) =>
                HashCode.Combine(
                    StringComparer.OrdinalIgnoreCase.GetHashCode(obj.First),
                    StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Second));
        }
    }
}
