using System.Text;
using kcsj.Models;

namespace kcsj.Services
{
    public static class Report
    {
        public static string BuildResultText(LeastSquaresResult result)
        {
            StringBuilder builder = new StringBuilder();

            builder.AppendLine("========== 平差结果 ==========");
            builder.AppendLine($"观测数：{result.ObservationCount}");
            builder.AppendLine($"未知点数：{result.UnknownCount}");
            builder.AppendLine($"多余观测数：{result.Redundancy}");
            builder.AppendLine($"单位权中误差：{FormatSigma0(result)}");
            builder.AppendLine($"定权方式：{FormatWeightModel(result.WeightModel)}");
            if (result.RobustWeighting != RobustWeightingMethod.None)
            {
                builder.AppendLine(
                    $"抗差估计：{FormatRobustMethod(result.RobustWeighting)}" +
                    $"（迭代 {result.RobustIterations} 次）");
            }
            builder.AppendLine($"法方程条件数估计：{FormatScientific(result.ConditionNumber)}");
            if (result.WeakestPoint is not null)
            {
                builder.AppendLine(
                    $"最弱点：{result.WeakestPoint}（中误差 ±{FormatValue(result.WeakestPointError, 4)} m）");
            }
            builder.AppendLine();

            builder.AppendLine("一、未知点高程平差值");
            builder.AppendLine("点名\t平差高程(m)\t中误差(m)");
            foreach (KeyValuePair<string, double> item in result.UnknownElevations)
            {
                double error = result.UnknownElevationErrors.TryGetValue(item.Key, out double value)
                    ? value
                    : double.NaN;

                builder.AppendLine($"{item.Key}\t{item.Value:F4}\t{FormatValue(error, 4)}");
            }
            builder.AppendLine();

            builder.AppendLine("二、高差平差值");
            builder.AppendLine(
                "序号\t起点\t终点\t观测高差(m)\t改正数(m)\t平差后高差(m)\t中误差(m)\t标准化残差");
            foreach (ObservationAdjustmentResult observationResult in result.ObservationResults)
            {
                builder.AppendLine(
                    $"{observationResult.Index}\t{observationResult.FromPoint}\t" +
                    $"{observationResult.ToPoint}\t" +
                    $"{observationResult.ObservedHeightDiff:F6}\t{observationResult.Residual:F6}\t" +
                    $"{observationResult.AdjustedHeightDiff:F6}\t" +
                    $"{FormatValue(observationResult.AdjustedHeightDiffError, 6)}\t" +
                    $"{FormatValue(observationResult.StandardizedResidual, 3)}");
            }

            if (result.LoopClosures.Count > 0 || result.KnownPointClosures.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine("三、闭合差检核");
                AppendClosureDiagnostics(builder, result);
            }

            if (result.Warnings.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine("四、警告信息");
                foreach (string warning in result.Warnings)
                {
                    builder.AppendLine(warning);
                }
            }

            return builder.ToString();
        }

        public static string BuildHeightText(LeastSquaresResult result)
        {
            StringBuilder builder = new StringBuilder();

            builder.AppendLine("点名\t高程平差值(m)\t中误差(m)");
            foreach (KeyValuePair<string, double> item in result.UnknownElevations)
            {
                double error = result.UnknownElevationErrors.TryGetValue(item.Key, out double value)
                    ? value
                    : double.NaN;

                builder.AppendLine($"{item.Key}\t{item.Value:F4}\t{FormatValue(error, 4)}");
            }

            return builder.ToString();
        }

        public static string BuildSurveyText(LeastSquaresResult result)
        {
            StringBuilder builder = new StringBuilder();

            builder.AppendLine("序号\t起点\t终点\t高差平差值(m)\t中误差(m)");
            foreach (ObservationAdjustmentResult observationResult in result.ObservationResults)
            {
                builder.AppendLine(
                    $"{observationResult.Index}\t{observationResult.FromPoint}\t" +
                    $"{observationResult.ToPoint}\t" +
                    $"{observationResult.AdjustedHeightDiff:F6}\t" +
                    $"{FormatValue(observationResult.AdjustedHeightDiffError, 6)}");
            }

            return builder.ToString();
        }

        public static string BuildReportText(
            IReadOnlyList<KnownPoint> knownPoints,
            IReadOnlyList<Observation> observations,
            LeastSquaresResult result)
        {
            StringBuilder builder = new StringBuilder();

            builder.AppendLine("水准网平差报告");
            builder.AppendLine($"生成时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            builder.AppendLine();

            builder.AppendLine("一、基本信息");
            builder.AppendLine($"数据来源：{DataStore.DataSource}");
            builder.AppendLine($"已知点数：{knownPoints.Count}");
            builder.AppendLine($"观测数：{result.ObservationCount}");
            builder.AppendLine($"未知点数：{result.UnknownCount}");
            builder.AppendLine($"多余观测数：{result.Redundancy}");
            builder.AppendLine($"单位权中误差：{FormatSigma0(result)}");
            builder.AppendLine($"定权方式：{FormatWeightModel(result.WeightModel)}");
            if (result.RobustWeighting != RobustWeightingMethod.None)
            {
                builder.AppendLine(
                    $"抗差估计：{FormatRobustMethod(result.RobustWeighting)}" +
                    $"（迭代 {result.RobustIterations} 次）");
            }
            builder.AppendLine($"法方程条件数估计：{FormatScientific(result.ConditionNumber)}");
            if (result.WeakestPoint is not null)
            {
                builder.AppendLine(
                    $"最弱点：{result.WeakestPoint}（中误差 ±{FormatValue(result.WeakestPointError, 4)} m）");
            }
            builder.AppendLine();

            builder.AppendLine("二、已知点数据");
            builder.AppendLine("点名\t高程(m)");
            foreach (KnownPoint point in knownPoints)
            {
                builder.AppendLine($"{point.Name}\t{point.Elevation:F4}");
            }
            builder.AppendLine();

            builder.AppendLine("三、原始观测数据");
            builder.AppendLine("序号\t起点\t终点\t观测高差(m)\t距离(km)\t测站数\t权");
            for (int i = 0; i < observations.Count; i++)
            {
                Observation observation = observations[i];
                string stations = observation.StationCount?.ToString() ?? "-";
                string customWeight = observation.CustomWeight?.ToString("F6") ?? "-";
                builder.AppendLine(
                    $"{i + 1}\t{observation.FromPoint}\t{observation.ToPoint}\t" +
                    $"{observation.HeightDiff:F6}\t{observation.Distance:F4}\t" +
                    $"{stations}\t{customWeight}");
            }
            builder.AppendLine();

            builder.AppendLine("四、高程成果");
            builder.Append(BuildHeightText(result));
            builder.AppendLine();

            builder.AppendLine("五、高差成果");
            builder.Append(BuildSurveyText(result));
            builder.AppendLine();

            builder.AppendLine("六、观测改正数");
            builder.AppendLine(
                "序号\t起点\t终点\t观测高差(m)\t改正数(m)\t平差后高差(m)\t距离(km)\t" +
                "基准权\t有效权\t抗差因子\t残差协因数 Qvv\t冗余度贡献 r_i\t标准化残差");
            foreach (ObservationAdjustmentResult observationResult in result.ObservationResults)
            {
                builder.AppendLine(
                    $"{observationResult.Index}\t{observationResult.FromPoint}\t" +
                    $"{observationResult.ToPoint}\t" +
                    $"{observationResult.ObservedHeightDiff:F6}\t{observationResult.Residual:F6}\t" +
                    $"{observationResult.AdjustedHeightDiff:F6}\t{observationResult.Distance:F4}\t" +
                    $"{observationResult.BaseWeight:F6}\t{observationResult.Weight:F6}\t" +
                    $"{observationResult.RobustWeightFactor:F4}\t" +
                    $"{observationResult.ResidualCofactor:F6}\t" +
                    $"{observationResult.RedundancyContribution:F6}\t" +
                    $"{FormatValue(observationResult.StandardizedResidual, 3)}");
            }
            builder.AppendLine();

            builder.AppendLine("七、闭合差检核");
            AppendClosureDiagnostics(builder, result);
            builder.AppendLine();

            builder.AppendLine("八、未知点高程协方差矩阵 (m²)");
            AppendCovarianceMatrix(builder, result);
            builder.AppendLine();

            if (result.Warnings.Count > 0)
            {
                builder.AppendLine("九、警告信息");
                foreach (string warning in result.Warnings)
                {
                    builder.AppendLine(warning);
                }
            }

            return builder.ToString();
        }

        private static void AppendClosureDiagnostics(
            StringBuilder builder,
            LeastSquaresResult result)
        {
            if (result.LoopClosures.Count == 0 && result.KnownPointClosures.Count == 0)
            {
                builder.AppendLine("未检测到闭合环或已知点附合路线。");
                return;
            }

            if (result.LoopClosures.Count > 0)
            {
                builder.AppendLine("闭合环\t闭合差(m)\t路线总长(km)\t归一化闭合差(m/√km)");
                foreach (LoopClosureResult closure in result.LoopClosures)
                {
                    string indices = string.Join(
                        ", ", closure.ObservationIndices.Select(index => index + 1));
                    builder.AppendLine(
                        $"{indices}\t{closure.Misclosure:F6}\t" +
                        $"{closure.TotalDistanceKm:F4}\t{closure.NormalizedMisclosure:F6}");
                }
            }

            if (result.KnownPointClosures.Count > 0)
            {
                builder.AppendLine(
                    "已知点附合路线\t推算高差(m)\t已知高差(m)\t不符值(m)\t路线长(km)");
                foreach (KnownPointClosureResult closure in result.KnownPointClosures)
                {
                    builder.AppendLine(
                        $"{closure.FromPoint} -> {closure.ToPoint}\t" +
                        $"{closure.ObservedHeightDifference:F6}\t" +
                        $"{closure.KnownHeightDifference:F6}\t" +
                        $"{closure.Misclosure:F6}\t{closure.RouteDistanceKm:F4}");
                }
            }
        }

        private static void AppendCovarianceMatrix(
            StringBuilder builder,
            LeastSquaresResult result)
        {
            if (result.CovarianceMatrix is null || result.UnknownPointNames.Count == 0)
            {
                builder.AppendLine("无法计算协方差矩阵（可能没有多余观测）。");
                return;
            }

            builder.Append("点名\t");
            builder.AppendLine(string.Join("\t", result.UnknownPointNames));

            for (int row = 0; row < result.UnknownPointNames.Count; row++)
            {
                builder.Append(result.UnknownPointNames[row]);
                for (int column = 0; column < result.UnknownPointNames.Count; column++)
                {
                    builder.Append('\t');
                    builder.Append(result.CovarianceMatrix[row, column].ToString("F8"));
                }

                builder.AppendLine();
            }
        }

        private static string FormatSigma0(LeastSquaresResult result)
        {
            if (!double.IsFinite(result.Sigma0))
            {
                return "无法计算";
            }

            string unit = result.WeightModel switch
            {
                WeightModel.Distance => "m/√km",
                WeightModel.StationCount => "m/√测站",
                _ => "m"
            };

            return $"{result.Sigma0:F6} {unit}";
        }

        private static string FormatWeightModel(WeightModel weightModel) =>
            weightModel switch
            {
                WeightModel.Distance => "按距离定权 (p = 1/S)",
                WeightModel.StationCount => "按测站数定权 (p = 1/N)",
                WeightModel.UnitWeight => "等权 (p = 1)",
                WeightModel.CustomWeight => "自定义权",
                _ => weightModel.ToString()
            };

        private static string FormatRobustMethod(RobustWeightingMethod method) =>
            method switch
            {
                RobustWeightingMethod.Huber => "Huber",
                RobustWeightingMethod.TukeyBiweight => "Tukey 双权",
                _ => "不启用"
            };

        private static string FormatScientific(double value) =>
            double.IsFinite(value) ? value.ToString("E3") : "无法计算";

        private static string FormatValue(double value, int digits)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return "无法计算";
            }

            return value.ToString($"F{digits}");
        }
    }
}
