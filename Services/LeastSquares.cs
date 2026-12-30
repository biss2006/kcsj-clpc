using System;
using System.Collections.Generic;
using System.Linq;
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
                throw new ArgumentException("已知点不能为空。");
            }

            if (observations == null || observations.Count == 0)
            {
                throw new ArgumentException("观测数据不能为空。");
            }

            Dictionary<string, double> knownElevations = ValidateKnownPoints(knownPoints);
            ValidateObservations(observations, options);

            NetworkTopology topology = NetworkTopology.Build(knownPoints, observations);

            if (topology.UnconnectedPoints.Count > 0)
            {
                string names = string.Join(
                    "、",
                    topology.UnconnectedPoints.OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
                throw new InvalidOperationException($"点 {names} 没有与任何已知点连通。");
            }

            List<string> unknownNames = topology.UnknownNames;
            int observationCount = observations.Count;
            int unknownCount = unknownNames.Count;

            if (unknownCount == 0)
            {
                throw new InvalidOperationException("没有未知点，不需要进行间接平差。");
            }

            if (observationCount < unknownCount)
            {
                throw new InvalidOperationException("观测数小于未知数，无法进行最小二乘平差。");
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
                        $"第 {i + 1} 条观测的权不是有效正数。");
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

                LogService.AddLog(
                    $"抗差估计（{FormatRobustMethod(options.RobustWeighting)}）完成，" +
                    $"迭代 {robustIterations} 次。");
            }
            else if (options.RobustWeighting != RobustWeightingMethod.None)
            {
                LogService.AddLog("多余观测数为 0，无法进行抗差估计。");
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
                string message =
                    $"法方程条件数估计为 {conditionNumber:E3}，超过阈值 " +
                    $"{options.ConditionNumberWarningThreshold:E3}，结果可能存在数值误差。";
                result.Warnings.Add(message);
                LogService.AddLog("[警告] " + message);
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
                        $"闭合环（观测 {FormatObservationIndices(closure.ObservationIndices)}）");
                }

                foreach (KnownPointClosureResult closure in result.KnownPointClosures)
                {
                    AddClosureWarningIfNeeded(
                        result,
                        options,
                        sigma0,
                        closure.Misclosure,
                        closure.ClosureCofactor,
                        $"已知点 {closure.FromPoint} -> {closure.ToPoint} 附合路线" +
                        $"（观测 {FormatObservationIndices(closure.ObservationIndices)}）");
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
                    $"未知点 {pointName} 的协因数出现明显负值，法方程可能存在数值不稳定。");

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
                    string message =
                        $"第 {i + 1} 条观测（{observation.FromPoint} -> {observation.ToPoint}）" +
                        $"标准化残差为 {standardizedResidual:F3}，超过阈值 " +
                        $"{options.OutlierWarningThreshold:F1}，可能存在粗差。";
                    result.Warnings.Add(message);
                    LogService.AddLog("[警告] " + message);
                    flagged = true;
                }

                if (!flagged &&
                    options.RobustWeighting != RobustWeightingMethod.None &&
                    robustWeightFactor < 0.5)
                {
                    string message =
                        $"第 {i + 1} 条观测（{observation.FromPoint} -> {observation.ToPoint}）" +
                        $"在抗差估计中被降权（抗差因子 = {robustWeightFactor:F3}），可能存在粗差。";
                    result.Warnings.Add(message);
                    LogService.AddLog("[警告] " + message);
                }
            }

            LogService.AddLog("间接平差计算完成。");
            LogService.AddLog($"观测数：{observationCount}");
            LogService.AddLog($"未知点数：{unknownCount}");
            LogService.AddLog($"多余观测数：{redundancy}");
            LogService.AddLog($"法方程条件数估计：{conditionNumber:E3}");

            if (weakestPoint is not null)
            {
                LogService.AddLog(
                    $"最弱点：{weakestPoint}，高程中误差 = ±{weakestPointError:F4} m");
            }

            if (double.IsNaN(sigma0))
            {
                LogService.AddLog("单位权中误差：无法计算，多余观测数为 0。");
            }
            else
            {
                string sigmaUnit = options.WeightModel switch
                {
                    WeightModel.Distance => "m/√km",
                    WeightModel.StationCount => "m/√测站",
                    _ => "m"
                };
                LogService.AddLog($"单位权中误差：{sigma0:F6} {sigmaUnit}");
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
                    "观测高差协因数出现明显负值，法方程可能存在数值不稳定。");
                differenceCofactors[i] = differenceCofactor;

                double residualCofactor = 1.0 / weights[i] - differenceCofactor;
                residualCofactor = ClampNonNegative(
                    residualCofactor,
                    1.0 / weights[i],
                    "观测残差协因数出现明显负值，法方程可能存在数值不稳定。");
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

            string message =
                $"{description} 的闭合差为 {misclosure:F6} m，标准化闭合差为 " +
                $"{standardizedClosure:F3}，超过阈值 {options.OutlierWarningThreshold:F1}，" +
                "可能存在粗差或已知点高程不一致。";
            result.Warnings.Add(message);
            LogService.AddLog("[警告] " + message);
        }

        private static string FormatObservationIndices(IReadOnlyList<int> indices) =>
            string.Join(", ", indices.Select(index => (index + 1).ToString()));

        private static string FormatRobustMethod(RobustWeightingMethod method) =>
            method switch
            {
                RobustWeightingMethod.Huber => "Huber",
                RobustWeightingMethod.TukeyBiweight => "Tukey",
                _ => "无"
            };

        private static Dictionary<string, double> ValidateKnownPoints(
            List<KnownPoint> knownPoints)
        {
            Dictionary<string, double> knownElevations = new(StringComparer.OrdinalIgnoreCase);

            foreach (KnownPoint point in knownPoints)
            {
                if (point == null)
                {
                    throw new ArgumentException("已知点数据中存在空项。");
                }

                if (string.IsNullOrWhiteSpace(point.Name))
                {
                    throw new ArgumentException("已知点数据中存在空点名。");
                }

                string name = point.Name.Trim();
                if (double.IsNaN(point.Elevation) || double.IsInfinity(point.Elevation))
                {
                    throw new ArgumentException($"已知点 {name} 的高程不是有效数字。");
                }

                if (!knownElevations.TryAdd(name, point.Elevation))
                {
                    throw new ArgumentException($"已知点点名重复：{name}");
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
                    throw new ArgumentException($"第 {i + 1} 条观测为空。");
                }

                if (string.IsNullOrWhiteSpace(observation.FromPoint) ||
                    string.IsNullOrWhiteSpace(observation.ToPoint))
                {
                    throw new ArgumentException($"第 {i + 1} 条观测存在空点名。");
                }

                string from = observation.FromPoint.Trim();
                string to = observation.ToPoint.Trim();
                if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException($"第 {i + 1} 条观测起点和终点相同：{from}");
                }

                if (double.IsNaN(observation.HeightDiff) ||
                    double.IsInfinity(observation.HeightDiff))
                {
                    throw new ArgumentException($"第 {i + 1} 条观测高差不是有效数字。");
                }

                if (double.IsNaN(observation.Distance) ||
                    double.IsInfinity(observation.Distance) ||
                    observation.Distance <= 0)
                {
                    throw new ArgumentException($"第 {i + 1} 条观测距离必须是大于 0 的有效数字。");
                }

                if (observation.StationCount is <= 0)
                {
                    throw new ArgumentException($"第 {i + 1} 条观测测站数必须大于 0。");
                }

                if (observation.CustomWeight is { } customWeight &&
                    (!double.IsFinite(customWeight) || customWeight <= 0))
                {
                    throw new ArgumentException($"第 {i + 1} 条观测自定义权必须是大于 0 的有效数字。");
                }

                if (options.WeightModel == WeightModel.StationCount &&
                    observation.StationCount is null)
                {
                    throw new InvalidOperationException(
                        $"第 {i + 1} 条观测缺少测站数，无法按测站数定权。");
                }

                if (options.WeightModel == WeightModel.CustomWeight &&
                    observation.CustomWeight is null)
                {
                    throw new InvalidOperationException(
                        $"第 {i + 1} 条观测缺少自定义权，无法按自定义权定权。");
                }
            }
        }

        private static void ValidateOptions(AdjustmentOptions options)
        {
            if (options.OutlierWarningThreshold < 0)
            {
                throw new ArgumentException("粗差提示阈值不能小于 0。");
            }

            if (options.ConditionNumberWarningThreshold < 0)
            {
                throw new ArgumentException("条件数警告阈值不能小于 0。");
            }

            if (!Enum.IsDefined(options.WeightModel))
            {
                throw new ArgumentException("不支持的定权模型。");
            }

            if (!Enum.IsDefined(options.RobustWeighting))
            {
                throw new ArgumentException("不支持的抗差估计方法。");
            }

            if (options.HuberThreshold <= 0)
            {
                throw new ArgumentException("Huber 抗差阈值必须大于 0。");
            }

            if (options.TukeyThreshold <= 0)
            {
                throw new ArgumentException("Tukey 抗差阈值必须大于 0。");
            }

            if (options.MaxRobustIterations < 1)
            {
                throw new ArgumentException("抗差最大迭代次数必须大于等于 1。");
            }

            if (options.RobustConvergenceTolerance <= 0)
            {
                throw new ArgumentException("抗差收敛容差必须大于 0。");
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
                    nameof(weightModel), weightModel, "不支持的定权模型。")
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
