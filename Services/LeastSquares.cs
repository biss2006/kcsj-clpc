using System;
using System.Collections.Generic;
using System.Linq;
using kcsj.Models;

namespace kcsj.Services
{
    public static class LeastSquaresAdjustmentService
    {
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
            double[] weights = new double[observationCount];
            double[] reducedObservations = new double[observationCount];

            MatrixOperations N = new MatrixOperations(unknownCount, unknownCount);
            MatrixOperations W = new MatrixOperations(unknownCount, 1);

            for (int i = 0; i < observationCount; i++)
            {
                Observation observation = observations[i];
                string from = observation.FromPoint.Trim();
                string to = observation.ToPoint.Trim();

                int fromIndex = unknownIndex.TryGetValue(from, out int fromUnknownIndex)
                    ? fromUnknownIndex
                    : -1;
                int toIndex = unknownIndex.TryGetValue(to, out int toUnknownIndex)
                    ? toUnknownIndex
                    : -1;
                fromIndices[i] = fromIndex;
                toIndices[i] = toIndex;

                double knownContribution = 0.0;
                if (knownElevations.TryGetValue(to, out double toElevation))
                {
                    knownContribution += toElevation;
                }

                if (knownElevations.TryGetValue(from, out double fromElevation))
                {
                    knownContribution -= fromElevation;
                }

                double l = observation.HeightDiff - knownContribution;
                reducedObservations[i] = l;

                double weight = ComputeWeight(observation, options.WeightModel);
                if (!double.IsFinite(weight) || weight <= 0)
                {
                    throw new InvalidOperationException(
                        $"第 {i + 1} 条观测的权不是有效正数。");
                }

                weights[i] = weight;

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
            double[] adjustedDifferenceCofactors = new double[observationCount];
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
                adjustedHeightDifferences[i] = observations[i].HeightDiff + residual;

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
                adjustedDifferenceCofactors[i] = differenceCofactor;

                double residualCofactor = 1.0 / weights[i] - differenceCofactor;
                residualCofactor = ClampNonNegative(
                    residualCofactor,
                    1.0 / weights[i],
                    "观测残差协因数出现明显负值，法方程可能存在数值不稳定。");
                residualCofactors[i] = residualCofactor;
                redundancyContributions[i] = residualCofactor * weights[i];

                vtPv += weights[i] * residual * residual;
            }

            int redundancy = observationCount - unknownCount;
            double sigma0 = redundancy > 0
                ? Math.Sqrt(Math.Max(0.0, vtPv) / redundancy)
                : double.NaN;

            LeastSquaresResult result = new LeastSquaresResult
            {
                ObservationCount = observationCount,
                UnknownCount = unknownCount,
                Redundancy = redundancy,
                Sigma0 = sigma0,
                WeightModel = options.WeightModel,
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

                result.Residuals.Add(residual);
                result.AdjustedHeightDiffs.Add(adjustedHeightDiff);

                ObservationAdjustmentResult observationResult = new ObservationAdjustmentResult
                {
                    Index = i + 1,
                    FromPoint = observation.FromPoint,
                    ToPoint = observation.ToPoint,
                    ObservedHeightDiff = observation.HeightDiff,
                    Distance = observation.Distance,
                    Weight = weights[i],
                    Residual = residual,
                    AdjustedHeightDiff = adjustedHeightDiff,
                    AdjustedHeightDiffError = adjustedHeightDiffError,
                    ResidualCofactor = residualCofactors[i],
                    RedundancyContribution = redundancyContributions[i],
                    StandardizedResidual = standardizedResidual
                };
                result.ObservationResults.Add(observationResult);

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

                if (options.WeightModel == WeightModel.StationCount &&
                    observation.StationCount is null)
                {
                    throw new InvalidOperationException(
                        $"第 {i + 1} 条观测缺少测站数，无法按测站数定权。");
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
        }

        private static double ComputeWeight(Observation observation, WeightModel weightModel) =>
            weightModel switch
            {
                WeightModel.Distance => 1.0 / observation.Distance,
                WeightModel.StationCount => 1.0 / observation.StationCount!.Value,
                WeightModel.UnitWeight => 1.0,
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
