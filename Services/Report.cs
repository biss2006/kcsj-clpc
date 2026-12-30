using System.Text;
using kcsj.I18n;
using kcsj.Models;

namespace kcsj.Services
{
    public static class Report
    {
        public static string BuildResultText(LeastSquaresResult result)
        {
            StringBuilder builder = new StringBuilder();

            builder.AppendLine(Localization.Get("Report_ResultHeader"));
            builder.AppendLine(Localization.Format("Report_ObservationCount", result.ObservationCount));
            builder.AppendLine(Localization.Format("Report_UnknownCount", result.UnknownCount));
            builder.AppendLine(Localization.Format("Report_Redundancy", result.Redundancy));
            builder.AppendLine(Localization.Format("Report_Sigma0", FormatSigma0(result)));
            builder.AppendLine(Localization.Format("Report_WeightModel", FormatWeightModel(result.WeightModel)));
            if (result.RobustWeighting != RobustWeightingMethod.None)
            {
                builder.AppendLine(Localization.Format(
                    "Report_RobustEstimation",
                    FormatRobustMethod(result.RobustWeighting),
                    result.RobustIterations));
            }
            builder.AppendLine(Localization.Format(
                "Report_ConditionNumber", FormatScientific(result.ConditionNumber)));
            if (result.WeakestPoint is not null)
            {
                builder.AppendLine(Localization.Format(
                    "Report_WeakestPoint",
                    result.WeakestPoint,
                    FormatValue(result.WeakestPointError, 4)));
            }
            builder.AppendLine();

            builder.AppendLine(Localization.Get("Report_SectionUnknownElevations"));
            builder.AppendLine(Localization.Get("Report_Header_UnknownElevations"));
            foreach (KeyValuePair<string, double> item in result.UnknownElevations)
            {
                double error = result.UnknownElevationErrors.TryGetValue(item.Key, out double value)
                    ? value
                    : double.NaN;

                builder.AppendLine($"{item.Key}\t{item.Value:F4}\t{FormatValue(error, 4)}");
            }
            builder.AppendLine();

            builder.AppendLine(Localization.Get("Report_SectionAdjustedDiffs"));
            builder.AppendLine(Localization.Get("Report_Header_AdjustedDiffs"));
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
                builder.AppendLine(Localization.Get("Report_SectionClosureCheck"));
                AppendClosureDiagnostics(builder, result);
            }

            if (result.Warnings.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine(Localization.Get("Report_SectionWarningsShort"));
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

            builder.AppendLine(Localization.Get("Report_Header_HeightText"));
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

            builder.AppendLine(Localization.Get("Report_Header_SurveyText"));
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

            builder.AppendLine(Localization.Get("Report_Title"));
            builder.AppendLine(Localization.Format(
                "Report_GeneratedAt", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
            builder.AppendLine();

            builder.AppendLine(Localization.Get("Report_SectionBasicInfo"));
            builder.AppendLine(Localization.Format("Report_DataSource", DataStore.LocalizedDataSource));
            builder.AppendLine(Localization.Format("Report_KnownPointCount", knownPoints.Count));
            builder.AppendLine(Localization.Format("Report_ObservationCount", result.ObservationCount));
            builder.AppendLine(Localization.Format("Report_UnknownCount", result.UnknownCount));
            builder.AppendLine(Localization.Format("Report_Redundancy", result.Redundancy));
            builder.AppendLine(Localization.Format("Report_Sigma0", FormatSigma0(result)));
            builder.AppendLine(Localization.Format("Report_WeightModel", FormatWeightModel(result.WeightModel)));
            if (result.RobustWeighting != RobustWeightingMethod.None)
            {
                builder.AppendLine(Localization.Format(
                    "Report_RobustEstimation",
                    FormatRobustMethod(result.RobustWeighting),
                    result.RobustIterations));
            }
            builder.AppendLine(Localization.Format(
                "Report_ConditionNumber", FormatScientific(result.ConditionNumber)));
            if (result.WeakestPoint is not null)
            {
                builder.AppendLine(Localization.Format(
                    "Report_WeakestPoint",
                    result.WeakestPoint,
                    FormatValue(result.WeakestPointError, 4)));
            }
            builder.AppendLine();

            builder.AppendLine(Localization.Get("Report_SectionKnownPoints"));
            builder.AppendLine(Localization.Get("Report_Header_KnownPoints"));
            foreach (KnownPoint point in knownPoints)
            {
                builder.AppendLine($"{point.Name}\t{point.Elevation:F4}");
            }
            builder.AppendLine();

            builder.AppendLine(Localization.Get("Report_SectionObservations"));
            builder.AppendLine(Localization.Get("Report_Header_Observations"));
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

            builder.AppendLine(Localization.Get("Report_SectionElevationResults"));
            builder.Append(BuildHeightText(result));
            builder.AppendLine();

            builder.AppendLine(Localization.Get("Report_SectionHeightDiffResults"));
            builder.Append(BuildSurveyText(result));
            builder.AppendLine();

            builder.AppendLine(Localization.Get("Report_SectionCorrections"));
            builder.AppendLine(Localization.Get("Report_Header_Corrections"));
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

            builder.AppendLine(Localization.Get("Report_SectionClosureFull"));
            AppendClosureDiagnostics(builder, result);
            builder.AppendLine();

            builder.AppendLine(Localization.Get("Report_SectionCovariance"));
            AppendCovarianceMatrix(builder, result);
            builder.AppendLine();

            if (result.Warnings.Count > 0)
            {
                builder.AppendLine(Localization.Get("Report_SectionWarningsFull"));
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
                builder.AppendLine(Localization.Get("Report_NoClosures"));
                return;
            }

            if (result.LoopClosures.Count > 0)
            {
                builder.AppendLine(Localization.Get("Report_Header_LoopClosures"));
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
                builder.AppendLine(Localization.Get("Report_Header_KnownPointClosures"));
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
                builder.AppendLine(Localization.Get("Report_NoCovariance"));
                return;
            }

            builder.Append(Localization.Get("Report_Header_Covariance"));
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
                return Localization.Get("Common_NotAvailable");
            }

            string unit = Localization.Get(result.WeightModel switch
            {
                WeightModel.Distance => "Unit_m_per_sqrt_km",
                WeightModel.StationCount => "Unit_m_per_sqrt_station",
                _ => "Unit_m"
            });

            return $"{result.Sigma0:F6} {unit}";
        }

        private static string FormatWeightModel(WeightModel weightModel) =>
            Localization.Get(weightModel switch
            {
                WeightModel.Distance => "WeightModel_Report_Distance",
                WeightModel.StationCount => "WeightModel_Report_StationCount",
                WeightModel.UnitWeight => "WeightModel_Report_UnitWeight",
                WeightModel.CustomWeight => "WeightModel_Report_CustomWeight",
                _ => "Error_UnsupportedWeightModel"
            });

        private static string FormatRobustMethod(RobustWeightingMethod method) =>
            Localization.Get(method switch
            {
                RobustWeightingMethod.Huber => "Robust_Report_Huber",
                RobustWeightingMethod.TukeyBiweight => "Robust_Report_Tukey",
                _ => "Robust_Report_None"
            });

        private static string FormatScientific(double value) =>
            double.IsFinite(value)
                ? value.ToString("E3")
                : Localization.Get("Common_NotAvailable");

        private static string FormatValue(double value, int digits)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return Localization.Get("Common_NotAvailable");
            }

            return value.ToString($"F{digits}");
        }
    }
}
