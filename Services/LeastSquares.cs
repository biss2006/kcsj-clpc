using System;
using System.Collections.Generic;
using System.Linq;
using kcsj.I18n;
using kcsj.Models;

namespace kcsj.Services
{
    public static class LeastSquaresAdjustmentService
    {
        private sealed class NormalEquationSolution
        {
            public MatrixOperations Qxx { get; set; } = null!;
            public MatrixOperations X { get; set; } = null!;
            public double ConditionNumber { get; set; }
            public double[] Weights { get; set; } = [];
            public double[] Residuals { get; set; } = [];
            public double[] AdjustedHeightDifferences { get; set; } = [];
            public double[] DifferenceCofactors { get; set; } = [];
            public double[] ResidualCofactors { get; set; } = [];
            public double[] RedundancyContributions { get; set; } = [];
            public double VtPv { get; set; }
        }

        /// <summary>
        /// 水准网间接平差
        ///
        /// 观测关系：
        /// h_AB = H_B - H_A
        ///
        /// 误差方程：
        /// v = Bx - L
        ///
        /// 法方程：
        /// N x = W
        /// N = B^T P B
        /// W = B^T P L
        /// x = N^-1 W
        /// </summary>
        public static LeastSquaresResult Adjust(
            List<KnownPoint> knownPoints,
            List<Observation> observations,
            AdjustmentOptions? options = null)
        {
            options ??= new AdjustmentOptions();
            ValidateOptions(options);

            if (knownPoints == null || knownPoints.Count == 0)
            {
                throw new ArgumentException(Localization.Get("Error_KnownPointsRequired"));
            }

            if (observations == null || observations.Count == 0)
            {
                throw new ArgumentException(Localization.Get("Error_ObservationsRequired"));
            }

            Dictionary<string, double> knownElevations = ValidateKnownPoints(knownPoints);
            ValidateObservations(observations, options);

            NetworkTopology topology = NetworkTopology.Build(knownPoints, observations);

            if (topology.UnconnectedPoints.Count > 0)
            {
                string names = string.Join(
                    Localization.Get("Common_ListSeparator"),
                    topology.UnconnectedPoints.OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
                throw new InvalidOperationException(Localization.Format("Error_UnconnectedPoints", names));
            }

            List<string> unknownNames = topology.UnknownNames;
            int observationCount = observations.Count;
            int unknownCount = unknownNames.Count;

            if (unknownCount == 0)
            {
                throw new InvalidOperationException(Localization.Get("Error_NoUnknownPoints"));
            }

            if (observationCount < unknownCount)
            {
                throw new InvalidOperationException(Localization.Get("Error_InsufficientObservations"));
            }

            Dictionary<string, int> unknownIndex = topology.UnknownIndex;
            int[] fromIndices = new int[observationCount];
            int[] toIndices = new int[observationCount];
            double[] baseWeights = new double[observationCount];
            double[] reducedObservations = new double[observationCount];
            double[] observedHeightDifferences = new double[observationCount];

            for (int i = 0; i < observationCount; i++)
            {
                Observation observation = observations[i];
                string from = observation.FromPoint.Trim();
                string to = observation.ToPoint.Trim();

                fromIndices[i] = unknownIndex.TryGetValue(from, out int fromUnknownIndex)
                    ? fromUnknownIndex
                    : -1;
                toIndices[i] = unknownIndex.TryGetValue(to, out int toUnknownIndex)
                    ? toUnknownIndex
                    : -1;

                double knownContribution = 0.0;
                if (knownElevations.TryGetValue(to, out double toElevation))
                {
                    knownContribution += toElevation;
                }

                if (knownElevations.TryGetValue(from, out double fromElevation))
                {
                    knownContribution -= fromElevation;
                }

                reducedObservations[i] = observation.HeightDiff - knownContribution;
                observedHeightDifferences[i] = observation.HeightDiff;

                double weight = ComputeWeight(observation, options.WeightModel);
                if (!double.IsFinite(weight) || weight <= 0)
                {
                    throw new InvalidOperationException(
                        Localization.Format("Error_InvalidWeight", i + 1));
                }

                baseWeights[i] = weight;
            }

            int redundancy = observationCount - unknownCount;
            double[] workingWeights = (double[])baseWeights.Clone();
            NormalEquationSolution solution = SolveNormalEquations(
                fromIndices,
                toIndices,
                observedHeightDifferences,
                reducedObservations,
                workingWeights,
                unknownCount);

            int robustIterations = 0;

            if (options.RobustWeighting != RobustWeightingMethod.None && redundancy > 0)
            {
                for (int iteration = 1; iteration <= options.MaxRobustIterations; iteration++)
                {
                    robustIterations = iteration;
                    double[] updatedWeights = ComputeRobustWeights(
                        solution,
                        baseWeights,
                        redundancy,
                        options);

                    double maxChange = 0.0;
                    for (int i = 0; i < observationCount; i++)
                    {
                        double change = Math.Abs(updatedWeights[i] - workingWeights[i]) /
                                        baseWeights[i];
                        maxChange = Math.Max(maxChange, change);
                    }

                    if (maxChange <= options.RobustConvergenceTolerance)
                    {
                        break;
                    }

                    workingWeights = updatedWeights;
                    solution = SolveNormalEquations(
                        fromIndices,
                        toIndices,
                        observedHeightDifferences,
                        reducedObservations,
                        workingWeights,
                        unknownCount);
                }

                LogService.AddLog(Localization.Format(
                    "Log_RobustCompleted",
                    FormatRobustMethod(options.RobustWeighting),
                    robustIterations));
            }
            else if (options.RobustWeighting != RobustWeightingMethod.None)
            {
                LogService.AddLog(Localization.Get("Log_RobustNoRedundancy"));
            }

            double[] weights = solution.Weights;
            MatrixOperations Qxx = solution.Qxx;
            MatrixOperations X = solution.X;
            double conditionNumber = solution.ConditionNumber;
            double[] residuals = solution.Residuals;
            double[] adjustedHeightDifferences = solution.AdjustedHeightDifferences;
            double[] adjustedDifferenceCofactors = solution.DifferenceCofactors;
            double[] residualCofactors = solution.ResidualCofactors;
            double[] redundancyContributions = solution.RedundancyContributions;

            double sigma0 = redundancy > 0
                ? Math.Sqrt(Math.Max(0.0, solution.VtPv) / redundancy)
                : double.NaN;

            LeastSquaresResult result = new LeastSquaresResult
            {
                ObservationCount = observationCount,
                UnknownCount = unknownCount,
                Redundancy = redundancy,
                Sigma0 = sigma0,
                WeightModel = options.WeightModel,
                RobustWeighting = options.RobustWeighting,
                RobustIterations = robustIterations,
                ConditionNumber = conditionNumber
            };

            result.LoopClosures.AddRange(topology.LoopClosures);
            result.KnownPointClosures.AddRange(topology.KnownPointClosures);

            foreach (LoopClosureResult closure in result.LoopClosures)
            {
                closure.ClosureCofactor = closure.ObservationIndices.Sum(index => 1.0 / weights[index]);
            }

            foreach (KnownPointClosureResult closure in result.KnownPointClosures)
            {
                closure.ClosureCofactor = closure.ObservationIndices.Sum(index => 1.0 / weights[index]);
            }

            if (options.ConditionNumberWarningThreshold > 0 &&
                double.IsFinite(conditionNumber) &&
                conditionNumber > options.ConditionNumberWarningThreshold)
            {
                string message = Localization.Format("Warning_ConditionNumber", conditionNumber, options.ConditionNumberWarningThreshold);
                result.Warnings.Add(message);
                LogService.AddLog(Localization.Get("WarningPrefix") + message);
            }

            if (!double.IsNaN(sigma0))
            {
                foreach (LoopClosureResult closure in result.LoopClosures)
                {
                    AddClosureWarningIfNeeded(
                        result,
                        options,
                        sigma0,
                        closure.Misclosure,
                        closure.ClosureCofactor,
                        Localization.Format("Closure_LabelLoop", FormatObservationIndices(closure.ObservationIndices)));
                }

                foreach (KnownPointClosureResult closure in result.KnownPointClosures)
                {
                    AddClosureWarningIfNeeded(
                        result,
                        options,
                        sigma0,
                        closure.Misclosure,
                        closure.ClosureCofactor,
                        Localization.Format(
                            "Closure_LabelKnownRoute",
                            closure.FromPoint,
                            closure.ToPoint,
                            FormatObservationIndices(closure.ObservationIndices)));
                }
            }

            foreach ((string pointName, double elevation) in knownElevations)
            {
                result.AdjustedElevations[pointName] = elevation;
            }

            result.UnknownPointNames.AddRange(unknownNames);
            double[,] cofactorMatrix = new double[unknownCount, unknownCount];
            for (int row = 0; row < unknownCount; row++)
            {
                for (int column = 0; column < unknownCount; column++)
                {
                    cofactorMatrix[row, column] = Qxx[row, column];
                }
            }

            result.CofactorMatrix = cofactorMatrix;
            if (!double.IsNaN(sigma0))
            {
                double[,] covarianceMatrix = new double[unknownCount, unknownCount];
                double sigmaSquared = sigma0 * sigma0;
                for (int row = 0; row < unknownCount; row++)
                {
                    for (int column = 0; column < unknownCount; column++)
                    {
                        covarianceMatrix[row, column] = sigmaSquared * Qxx[row, column];
                    }
                }

                result.CovarianceMatrix = covarianceMatrix;
            }

            string? weakestPoint = null;
            double weakestPointError = double.NaN;

            for (int i = 0; i < unknownCount; i++)
            {
                string pointName = unknownNames[i];
                double elevation = X[i, 0];
                double pointCofactor = ClampNonNegative(
                    Qxx[i, i],
                    Math.Abs(Qxx[i, i]),
                    Localization.Format("Error_NegativePointCofactor", pointName));

                double pointError = double.IsNaN(sigma0)
                    ? double.NaN
                    : sigma0 * Math.Sqrt(pointCofactor);

                result.UnknownElevations[pointName] = elevation;
                result.AdjustedElevations[pointName] = elevation;
                result.UnknownElevationErrors[pointName] = pointError;

                if (double.IsFinite(pointError) &&
                    (double.IsNaN(weakestPointError) || pointError > weakestPointError))
                {
                    weakestPoint = pointName;
                    weakestPointError = pointError;
                }
            }

            result.WeakestPoint = weakestPoint;
            result.WeakestPointError = weakestPointError;

            for (int i = 0; i < observationCount; i++)
            {
                Observation observation = observations[i];
                double residual = residuals[i];
                double adjustedHeightDiff = adjustedHeightDifferences[i];
                double adjustedHeightDiffError = double.NaN;
                double standardizedResidual = double.NaN;

                if (!double.IsNaN(sigma0))
                {
                    adjustedHeightDiffError =
                        sigma0 * Math.Sqrt(adjustedDifferenceCofactors[i]);

                    double residualScale = sigma0 * Math.Sqrt(residualCofactors[i]);
                    if (residualScale > 0 && double.IsFinite(residualScale))
                    {
                        standardizedResidual = residual / residualScale;
                    }
                }

                double robustWeightFactor = weights[i] / baseWeights[i];

                result.Residuals.Add(residual);
                result.AdjustedHeightDiffs.Add(adjustedHeightDiff);

                ObservationAdjustmentResult observationResult = new ObservationAdjustmentResult
                {
                    Index = i + 1,
                    FromPoint = observation.FromPoint,
                    ToPoint = observation.ToPoint,
                    ObservedHeightDiff = observation.HeightDiff,
                    Distance = observation.Distance,
                    BaseWeight = baseWeights[i],
                    Weight = weights[i],
                    RobustWeightFactor = robustWeightFactor,
                    Residual = residual,
                    AdjustedHeightDiff = adjustedHeightDiff,
                    AdjustedHeightDiffError = adjustedHeightDiffError,
                    ResidualCofactor = residualCofactors[i],
                    RedundancyContribution = redundancyContributions[i],
                    StandardizedResidual = standardizedResidual
                };
                result.ObservationResults.Add(observationResult);

                bool flagged = false;
                if (options.OutlierWarningThreshold > 0 &&
                    double.IsFinite(standardizedResidual) &&
                    Math.Abs(standardizedResidual) > options.OutlierWarningThreshold)
                {
                    string message = Localization.Format(
                        "Warning_OutlierResidual",
                        i + 1,
                        observation.FromPoint,
                        observation.ToPoint,
                        standardizedResidual,
                        options.OutlierWarningThreshold);
                    result.Warnings.Add(message);
                    LogService.AddLog(Localization.Get("WarningPrefix") + message);
                    flagged = true;
                }

                if (!flagged &&
                    options.RobustWeighting != RobustWeightingMethod.None &&
                    robustWeightFactor < 0.5)
                {
                    string message = Localization.Format(
                        "Warning_RobustDownweighted",
                        i + 1,
                        observation.FromPoint,
                        observation.ToPoint,
                        robustWeightFactor);
                    result.Warnings.Add(message);
                    LogService.AddLog(Localization.Get("WarningPrefix") + message);
                }
            }

            LogService.AddLog(Localization.Get("Log_AdjustmentCompleted"));
            LogService.AddLog(Localization.Format("Report_ObservationCount", observationCount));
            LogService.AddLog(Localization.Format("Report_UnknownCount", unknownCount));
            LogService.AddLog(Localization.Format("Report_Redundancy", redundancy));
            LogService.AddLog(Localization.Format("Log_ConditionNumber", conditionNumber));

            if (weakestPoint is not null)
            {
                LogService.AddLog(Localization.Format(
                    "Log_WeakestPoint", weakestPoint, weakestPointError));
            }

            if (double.IsNaN(sigma0))
            {
                LogService.AddLog(Localization.Get("Log_Sigma0Unavailable"));
            }
            else
            {
                string sigmaUnit = Localization.Get(options.WeightModel switch
                {
                    WeightModel.Distance => "Unit_m_per_sqrt_km",
                    WeightModel.StationCount => "Unit_m_per_sqrt_station",
                    _ => "Unit_m"
                });
                LogService.AddLog(Localization.Format("Log_Sigma0", sigma0, sigmaUnit));
            }

            return result;
        }

        private static NormalEquationSolution SolveNormalEquations(
            int[] fromIndices,
            int[] toIndices,
            double[] observedHeightDifferences,
            double[] reducedObservations,
            double[] weights,
            int unknownCount)
        {
            int observationCount = weights.Length;
            MatrixOperations N = new MatrixOperations(unknownCount, unknownCount);
            MatrixOperations W = new MatrixOperations(unknownCount, 1);

            for (int i = 0; i < observationCount; i++)
            {
                int fromIndex = fromIndices[i];
                int toIndex = toIndices[i];
                double weight = weights[i];
                double l = reducedObservations[i];

                // 每条观测最多包含两个未知点，直接组装法方程，避免构造稠密权阵
                if (fromIndex >= 0)
                {
                    N[fromIndex, fromIndex] += weight;
                    W[fromIndex, 0] -= weight * l;
                }

                if (toIndex >= 0)
                {
                    N[toIndex, toIndex] += weight;
                    W[toIndex, 0] += weight * l;
                }

                if (fromIndex >= 0 && toIndex >= 0)
                {
                    N[fromIndex, toIndex] -= weight;
                    N[toIndex, fromIndex] -= weight;
                }
            }

            MatrixOperations Qxx = N.InverseSymmetricPositiveDefinite();
            MatrixOperations X = Qxx.Multiply(W);
            double conditionNumber = N.InfinityNorm() * Qxx.InfinityNorm();

            double[] residuals = new double[observationCount];
            double[] adjustedHeightDifferences = new double[observationCount];
            double[] differenceCofactors = new double[observationCount];
            double[] residualCofactors = new double[observationCount];
            double[] redundancyContributions = new double[observationCount];
            double vtPv = 0.0;

            for (int i = 0; i < observationCount; i++)
            {
                int fromIndex = fromIndices[i];
                int toIndex = toIndices[i];

                double predicted = 0.0;
                if (fromIndex >= 0)
                {
                    predicted -= X[fromIndex, 0];
                }

                if (toIndex >= 0)
                {
                    predicted += X[toIndex, 0];
                }

                double residual = predicted - reducedObservations[i];
                residuals[i] = residual;
                adjustedHeightDifferences[i] = observedHeightDifferences[i] + residual;

                double differenceCofactor = 0.0;
                double differenceScale = 0.0;

                if (fromIndex >= 0)
                {
                    differenceCofactor += Qxx[fromIndex, fromIndex];
                    differenceScale += Math.Abs(Qxx[fromIndex, fromIndex]);
                }

                if (toIndex >= 0)
                {
                    differenceCofactor += Qxx[toIndex, toIndex];
                    differenceScale += Math.Abs(Qxx[toIndex, toIndex]);
                }

                if (fromIndex >= 0 && toIndex >= 0)
                {
                    double crossTerm = Qxx[fromIndex, toIndex];
                    differenceCofactor -= 2.0 * crossTerm;
                    differenceScale += 2.0 * Math.Abs(crossTerm);
                }

                differenceCofactor = ClampNonNegative(
                    differenceCofactor,
                    differenceScale,
                    Localization.Get("Error_NegativeAdjustedDiffCofactor"));
                differenceCofactors[i] = differenceCofactor;

                double residualCofactor = 1.0 / weights[i] - differenceCofactor;
                residualCofactor = ClampNonNegative(
                    residualCofactor,
                    1.0 / weights[i],
                    Localization.Get("Error_NegativeResidualCofactor"));
                residualCofactors[i] = residualCofactor;
                redundancyContributions[i] = residualCofactor * weights[i];
                vtPv += weights[i] * residual * residual;
            }

            return new NormalEquationSolution
            {
                Qxx = Qxx,
                X = X,
                ConditionNumber = conditionNumber,
                Weights = (double[])weights.Clone(),
                Residuals = residuals,
                AdjustedHeightDifferences = adjustedHeightDifferences,
                DifferenceCofactors = differenceCofactors,
                ResidualCofactors = residualCofactors,
                RedundancyContributions = redundancyContributions,
                VtPv = vtPv
            };
        }

        private static double[] ComputeRobustWeights(
            NormalEquationSolution solution,
            double[] baseWeights,
            int redundancy,
            AdjustmentOptions options)
        {
            int observationCount = baseWeights.Length;
            double[] updatedWeights = new double[observationCount];
            double sigmaEstimate = EstimateRobustSigma0(solution, baseWeights, redundancy);

            for (int i = 0; i < observationCount; i++)
            {
                double factor = 1.0;

                if (double.IsFinite(sigmaEstimate) && sigmaEstimate > 0)
                {
                    double weightedResidual =
                        solution.Residuals[i] * Math.Sqrt(baseWeights[i]);
                    double standardizedResidual = weightedResidual / sigmaEstimate;

                    factor = options.RobustWeighting switch
                    {
                        RobustWeightingMethod.Huber =>
                            HuberFactor(standardizedResidual, options.HuberThreshold),
                        RobustWeightingMethod.TukeyBiweight =>
                            TukeyFactor(standardizedResidual, options.TukeyThreshold),
                        _ => 1.0
                    };

                    if (!double.IsFinite(factor) || factor < 1e-6)
                    {
                        factor = 1e-6;
                    }
                    else if (factor > 1.0)
                    {
                        factor = 1.0;
                    }
                }

                updatedWeights[i] = baseWeights[i] * factor;
            }

            return updatedWeights;
        }

        private static double EstimateRobustSigma0(
            NormalEquationSolution solution,
            double[] baseWeights,
            int redundancy)
        {
            int observationCount = baseWeights.Length;
            double[] weightedAbsoluteResiduals = new double[observationCount];
            double sumSquares = 0.0;

            for (int i = 0; i < observationCount; i++)
            {
                double residual = solution.Residuals[i];
                weightedAbsoluteResiduals[i] = Math.Abs(residual) * Math.Sqrt(baseWeights[i]);
                sumSquares += baseWeights[i] * residual * residual;
            }

            if (observationCount >= 3)
            {
                Array.Sort(weightedAbsoluteResiduals);
                int middle = observationCount / 2;
                double median = observationCount % 2 == 0
                    ? 0.5 * (weightedAbsoluteResiduals[middle - 1] + weightedAbsoluteResiduals[middle])
                    : weightedAbsoluteResiduals[middle];
                double robustScale = median / 0.6744897501960817;
                if (double.IsFinite(robustScale) && robustScale > 1e-15)
                {
                    return robustScale;
                }
            }

            return redundancy > 0
                ? Math.Sqrt(Math.Max(0.0, sumSquares) / redundancy)
                : double.NaN;
        }

        private static double HuberFactor(double residual, double threshold)
        {
            double absolute = Math.Abs(residual);
            return absolute <= threshold ? 1.0 : threshold / absolute;
        }

        private static double TukeyFactor(double residual, double threshold)
        {
            if (Math.Abs(residual) >= threshold)
            {
                return 0.0;
            }

            double u = residual / threshold;
            double value = 1.0 - u * u;
            return value * value;
        }

        private static void AddClosureWarningIfNeeded(
            LeastSquaresResult result,
            AdjustmentOptions options,
            double sigma0,
            double misclosure,
            double closureCofactor,
            string description)
        {
            if (options.OutlierWarningThreshold <= 0 ||
                closureCofactor <= 0 ||
                sigma0 <= 0)
            {
                return;
            }

            double denominator = sigma0 * Math.Sqrt(closureCofactor);
            if (!double.IsFinite(denominator) || denominator <= 0)
            {
                return;
            }

            double standardizedClosure = misclosure / denominator;
            if (Math.Abs(standardizedClosure) <= options.OutlierWarningThreshold)
            {
                return;
            }

            string message = Localization.Format("Warning_Closure", description, misclosure, standardizedClosure, options.OutlierWarningThreshold);
            result.Warnings.Add(message);
            LogService.AddLog(Localization.Get("WarningPrefix") + message);
        }

        private static string FormatObservationIndices(IReadOnlyList<int> indices) =>
            string.Join(", ", indices.Select(index => (index + 1).ToString()));

        private static string FormatRobustMethod(RobustWeightingMethod method) =>
            Localization.Get(method switch
            {
                RobustWeightingMethod.Huber => "Robust_Format_Huber",
                RobustWeightingMethod.TukeyBiweight => "Robust_Format_Tukey",
                _ => "Robust_Format_None"
            });

        private static Dictionary<string, double> ValidateKnownPoints(
            List<KnownPoint> knownPoints)
        {
            Dictionary<string, double> knownElevations = new(StringComparer.OrdinalIgnoreCase);

            foreach (KnownPoint point in knownPoints)
            {
                if (point == null)
                {
                    throw new ArgumentException(Localization.Get("Error_KnownPointNull"));
                }

                if (string.IsNullOrWhiteSpace(point.Name))
                {
                    throw new ArgumentException(Localization.Get("Error_KnownPointEmptyName"));
                }

                string name = point.Name.Trim();
                if (double.IsNaN(point.Elevation) || double.IsInfinity(point.Elevation))
                {
                    throw new ArgumentException(Localization.Format("Error_KnownPointInvalidElevation", name));
                }

                if (!knownElevations.TryAdd(name, point.Elevation))
                {
                    throw new ArgumentException(Localization.Format("Error_DuplicateKnownPoint", name));
                }
            }

            return knownElevations;
        }

        private static void ValidateObservations(
            List<Observation> observations,
            AdjustmentOptions options)
        {
            for (int i = 0; i < observations.Count; i++)
            {
                Observation observation = observations[i];
                if (observation == null)
                {
                    throw new ArgumentException(Localization.Format("Error_ObservationNull", i + 1));
                }

                if (string.IsNullOrWhiteSpace(observation.FromPoint) ||
                    string.IsNullOrWhiteSpace(observation.ToPoint))
                {
                    throw new ArgumentException(Localization.Format("Error_ObservationEmptyName", i + 1));
                }

                string from = observation.FromPoint.Trim();
                string to = observation.ToPoint.Trim();
                if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(Localization.Format("Error_ObservationSameEndpoints", i + 1, from));
                }

                if (double.IsNaN(observation.HeightDiff) ||
                    double.IsInfinity(observation.HeightDiff))
                {
                    throw new ArgumentException(Localization.Format("Error_ObservationInvalidHeightDiff", i + 1));
                }

                if (double.IsNaN(observation.Distance) ||
                    double.IsInfinity(observation.Distance) ||
                    observation.Distance <= 0)
                {
                    throw new ArgumentException(Localization.Format("Error_ObservationInvalidDistance", i + 1));
                }

                if (observation.StationCount is <= 0)
                {
                    throw new ArgumentException(Localization.Format("Error_ObservationInvalidStationCount", i + 1));
                }

                if (observation.CustomWeight is { } customWeight &&
                    (!double.IsFinite(customWeight) || customWeight <= 0))
                {
                    throw new ArgumentException(Localization.Format("Error_ObservationInvalidCustomWeight", i + 1));
                }

                if (options.WeightModel == WeightModel.StationCount &&
                    observation.StationCount is null)
                {
                    throw new InvalidOperationException(Localization.Format(
                        "Error_ObservationMissingStationCount", i + 1));
                }

                if (options.WeightModel == WeightModel.CustomWeight &&
                    observation.CustomWeight is null)
                {
                    throw new InvalidOperationException(Localization.Format(
                        "Error_ObservationMissingCustomWeight", i + 1));
                }
            }
        }

        private static void ValidateOptions(AdjustmentOptions options)
        {
            if (options.OutlierWarningThreshold < 0)
            {
                throw new ArgumentException(Localization.Get("Error_OutlierThresholdNegative"));
            }

            if (options.ConditionNumberWarningThreshold < 0)
            {
                throw new ArgumentException(Localization.Get("Error_ConditionThresholdNegative"));
            }

            if (!Enum.IsDefined(options.WeightModel))
            {
                throw new ArgumentException(Localization.Get("Error_UnsupportedWeightModel"));
            }

            if (!Enum.IsDefined(options.RobustWeighting))
            {
                throw new ArgumentException(Localization.Get("Error_UnsupportedRobustMethod"));
            }

            if (options.HuberThreshold <= 0)
            {
                throw new ArgumentException(Localization.Get("Error_HuberThreshold"));
            }

            if (options.TukeyThreshold <= 0)
            {
                throw new ArgumentException(Localization.Get("Error_TukeyThreshold"));
            }

            if (options.MaxRobustIterations < 1)
            {
                throw new ArgumentException(Localization.Get("Error_MaxRobustIterations"));
            }

            if (options.RobustConvergenceTolerance <= 0)
            {
                throw new ArgumentException(Localization.Get("Error_RobustTolerance"));
            }
        }

        private static double ComputeWeight(Observation observation, WeightModel weightModel) =>
            weightModel switch
            {
                WeightModel.Distance => 1.0 / observation.Distance,
                WeightModel.StationCount => 1.0 / observation.StationCount!.Value,
                WeightModel.UnitWeight => 1.0,
                WeightModel.CustomWeight => observation.CustomWeight!.Value,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(weightModel), weightModel, Localization.Get("Error_UnsupportedWeightModel"))
            };

        private static double ClampNonNegative(double value, double scale, string errorMessage)
        {
            double tolerance = 1e-12 * Math.Max(1.0, Math.Abs(scale));
            if (value >= 0)
            {
                return value;
            }

            if (value >= -tolerance)
            {
                return 0;
            }

            throw new InvalidOperationException(errorMessage);
        }
    }
}
