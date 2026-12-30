using System;
using System.Collections.Generic;
using System.Linq;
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

            lines.Add("数据检查结果:");

            foreach (string info in Infos)
            {
                lines.Add("[信息] " + info);
            }

            foreach (string warning in Warnings)
            {
                lines.Add("[警告] " + warning);
            }

            foreach (string error in Errors)
            {
                lines.Add("[错误] " + error);
            }

            lines.Add(IsValid ? "数据检查通过。" : "数据检查未通过。");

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
                result.Errors.Add("未导入已知点数据。");
            }
            else
            {
                result.Infos.Add($"已知点数量：{knownPoints.Count}");
            }

            if (observations == null || observations.Count == 0)
            {
                result.Errors.Add("未导入观测数据。");
            }
            else
            {
                result.Infos.Add($"观测数据数量：{observations.Count}");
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
                result.Errors.Add("不支持的定权模型。");
                return;
            }

            if (options.WeightModel == WeightModel.StationCount)
            {
                for (int i = 0; i < observations.Count; i++)
                {
                    if (observations[i].StationCount is null)
                    {
                        result.Errors.Add(
                            $"第 {i + 1} 条观测缺少测站数，无法按测站数定权。");
                    }
                }
            }
            else if (options.WeightModel == WeightModel.CustomWeight)
            {
                for (int i = 0; i < observations.Count; i++)
                {
                    if (observations[i].CustomWeight is null)
                    {
                        result.Errors.Add(
                            $"第 {i + 1} 条观测缺少自定义权，无法按自定义权定权。");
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
                    result.Errors.Add($"第 {i + 1} 个已知点点名为空。");
                    continue;
                }

                string name = point.Name.Trim();

                if (!names.Add(name))
                {
                    result.Errors.Add($"已知点点名重复：{name}");
                }

                if (double.IsNaN(point.Elevation) || double.IsInfinity(point.Elevation))
                {
                    result.Errors.Add($"已知点 {name} 的高程不是有效数字。");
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
                    result.Errors.Add($"第 {i + 1} 条观测起点为空。");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(obs.ToPoint))
                {
                    result.Errors.Add($"第 {i + 1} 条观测终点为空。");
                    continue;
                }

                string from = obs.FromPoint.Trim();
                string to = obs.ToPoint.Trim();

                if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                {
                    result.Errors.Add($"第 {i + 1} 条观测起点和终点相同：{from}");
                }

                if (double.IsNaN(obs.HeightDiff) || double.IsInfinity(obs.HeightDiff))
                {
                    result.Errors.Add($"第 {i + 1} 条观测高差不是有效数字。");
                }

                if (double.IsNaN(obs.Distance) || double.IsInfinity(obs.Distance))
                {
                    result.Errors.Add($"第 {i + 1} 条观测距离不是有效数字。");
                }
                else if (obs.Distance <= 0)
                {
                    result.Errors.Add($"第 {i + 1} 条观测距离必须大于 0。");
                }

                if (obs.StationCount is <= 0)
                {
                    result.Errors.Add($"第 {i + 1} 条观测测站数必须大于 0。");
                }

                if (obs.CustomWeight is { } customWeight &&
                    (!double.IsFinite(customWeight) || customWeight <= 0))
                {
                    result.Errors.Add($"第 {i + 1} 条观测自定义权必须是大于 0 的有效数字。");
                }

                EdgeKey edge = string.Compare(from, to, StringComparison.OrdinalIgnoreCase) < 0
                    ? new EdgeKey(from, to)
                    : new EdgeKey(to, from);

                if (!edges.Add(edge))
                {
                    result.Warnings.Add($"第 {i + 1} 条观测边可能重复：{from} - {to}");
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
                result.Errors.Add($"点 {name} 没有与任何已知点连通。");
            }

            result.Infos.Add($"总点数：{topology.AllPointNames.Count}");
            result.Infos.Add($"未知点数：{topology.UnknownNames.Count}");

            foreach (LoopClosureResult closure in topology.LoopClosures)
            {
                string indices = FormatObservationIndices(closure.ObservationIndices);
                result.Infos.Add(
                    $"闭合环（观测 {indices}）：闭合差 = {closure.Misclosure:F6} m，" +
                    $"路线总长 = {closure.TotalDistanceKm:F4} km，" +
                    $"归一化闭合差 = {closure.NormalizedMisclosure:F6} m/√km");
            }

            foreach (KnownPointClosureResult closure in topology.KnownPointClosures)
            {
                string indices = FormatObservationIndices(closure.ObservationIndices);
                result.Infos.Add(
                    $"已知点 {closure.FromPoint} -> {closure.ToPoint} 附合路线" +
                    $"（观测 {indices}）：推算高差 = {closure.ObservedHeightDifference:F6} m，" +
                    $"已知高差 = {closure.KnownHeightDifference:F6} m，" +
                    $"不符值 = {closure.Misclosure:F6} m，" +
                    $"路线长 = {closure.RouteDistanceKm:F4} km");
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

            result.Infos.Add($"多余观测数：r = {observationCount} - {unknownCount} = {redundancy}");

            if (observationCount < unknownCount)
            {
                result.Errors.Add("观测数少于未知点数，无法平差。");
            }
            else if (redundancy == 0)
            {
                result.Warnings.Add("多余观测数为 0，无法进行精度评定。");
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
