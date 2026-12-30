using System;
using System.Collections.Generic;
using System.Linq;
using kcsj.I18n;

namespace kcsj.Models
{
    public class LeastSquaresResult
    {
        public int ObservationCount { get; set; }
        public int UnknownCount { get; set; }
        public int Redundancy { get; set; }

        /// <summary>
        /// 单位权中误差
        /// </summary>
        public double Sigma0 { get; set; }

        public WeightModel WeightModel { get; set; } = WeightModel.Distance;

        public RobustWeightingMethod RobustWeighting { get; set; } = RobustWeightingMethod.None;

        public int RobustIterations { get; set; }

        /// <summary>
        /// 法方程条件数估计
        /// </summary>
        public double ConditionNumber { get; set; } = double.NaN;

        public List<string> Warnings { get; } = new();

        public List<LoopClosureResult> LoopClosures { get; } = new();

        public List<KnownPointClosureResult> KnownPointClosures { get; } = new();

        /// <summary>未知点顺序，与协因数阵/协方差阵行列顺序一致。</summary>
        public List<string> UnknownPointNames { get; } = new();

        /// <summary>未知点高程协因数阵 Qxx。</summary>
        public double[,]? CofactorMatrix { get; set; }

        /// <summary>未知点高程协方差阵，单位 m²；无法评定精度时为 null。</summary>
        public double[,]? CovarianceMatrix { get; set; }

        public string? WeakestPoint { get; set; }

        public double WeakestPointError { get; set; } = double.NaN;

        /// <summary>
        /// 计算任意两点的相对高程中误差，已知点视为无误差。
        /// </summary>
        public double GetRelativeElevationError(string pointA, string pointB)
        {
            if (string.IsNullOrWhiteSpace(pointA) || string.IsNullOrWhiteSpace(pointB))
            {
                throw new ArgumentException(Localization.Get("Error_PointNameEmpty"));
            }

            string a = pointA.Trim();
            string b = pointB.Trim();
            if (!AdjustedElevations.ContainsKey(a) &&
                !AdjustedElevations.Keys.Any(name => string.Equals(name, a, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException(Localization.Format("Error_PointNotFound", a));
            }

            if (!AdjustedElevations.ContainsKey(b) &&
                !AdjustedElevations.Keys.Any(name => string.Equals(name, b, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException(Localization.Format("Error_PointNotFound", b));
            }

            int indexA = UnknownPointNames.FindIndex(
                name => string.Equals(name, a, StringComparison.OrdinalIgnoreCase));
            int indexB = UnknownPointNames.FindIndex(
                name => string.Equals(name, b, StringComparison.OrdinalIgnoreCase));

            if (indexA < 0 && indexB < 0)
            {
                return 0.0;
            }

            if (double.IsNaN(Sigma0) || CofactorMatrix is null)
            {
                throw new InvalidOperationException(Localization.Get("Error_RelativeErrorUnavailable"));
            }

            double cofactor;
            if (indexA >= 0 && indexB >= 0)
            {
                cofactor = CofactorMatrix[indexA, indexA] +
                           CofactorMatrix[indexB, indexB] -
                           2.0 * CofactorMatrix[indexA, indexB];
            }
            else
            {
                int index = indexA >= 0 ? indexA : indexB;
                cofactor = CofactorMatrix[index, index];
            }

            if (cofactor < 0 && cofactor > -1e-12)
            {
                cofactor = 0;
            }

            if (cofactor < 0)
            {
                throw new InvalidOperationException(Localization.Get("Error_NegativeRelativeCofactor"));
            }

            return Sigma0 * Math.Sqrt(cofactor);
        }

        /// <summary>
        /// 未知点平差高程
        /// </summary>
        public Dictionary<string, double> UnknownElevations { get; } = new();

        /// <summary>
        /// 所有点平差后高程，包括已知点和未知点
        /// </summary>
        public Dictionary<string, double> AdjustedElevations { get; } = new();

        /// <summary>
        /// 未知点高程中误差
        /// </summary>
        public Dictionary<string, double> UnknownElevationErrors { get; } = new();

        /// <summary>
        /// 每条观测的改正数 v
        /// </summary>
        public List<double> Residuals { get; } = new();

        /// <summary>
        /// 每条观测的平差后高差
        /// </summary>
        public List<double> AdjustedHeightDiffs { get; } = new();

        /// <summary>
        /// 每条观测的详细结果
        /// </summary>
        public List<ObservationAdjustmentResult> ObservationResults { get; } = new();
    }

    public class ObservationAdjustmentResult
    {
        public int Index { get; set; }

        public string FromPoint { get; set; } = "";
        public string ToPoint { get; set; } = "";

        public double ObservedHeightDiff { get; set; }
        public double Distance { get; set; }

        /// <summary>按定权模型计算的基准权</summary>
        public double BaseWeight { get; set; }

        /// <summary>参与最终平差计算的有效权（抗差估计时为基准权乘以抗差因子）</summary>
        public double Weight { get; set; }

        /// <summary>抗差权因子，未启用抗差估计时为 1</summary>
        public double RobustWeightFactor { get; set; } = 1.0;

        /// <summary>
        /// 改正数 v
        /// </summary>
        public double Residual { get; set; }

        /// <summary>
        /// 平差后高差 h + v
        /// </summary>
        public double AdjustedHeightDiff { get; set; }

        /// <summary>
        /// 平差后高差中误差
        /// </summary>
        public double AdjustedHeightDiffError { get; set; }

        /// <summary>
        /// 残差协因数 Qvv
        /// </summary>
        public double ResidualCofactor { get; set; }

        /// <summary>
        /// 冗余度贡献 r_i
        /// </summary>
        public double RedundancyContribution { get; set; }

        /// <summary>
        /// 标准化残差
        /// </summary>
        public double StandardizedResidual { get; set; } = double.NaN;
    }
}
