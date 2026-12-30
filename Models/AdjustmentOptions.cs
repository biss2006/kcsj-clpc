namespace kcsj.Models;

public enum WeightModel
{
    /// <summary>按水准路线长度定权：p = 1 / S，S 单位为 km。</summary>
    Distance,

    /// <summary>按测站数定权：p = 1 / 测站数。</summary>
    StationCount,

    /// <summary>等权观测：p = 1。</summary>
    UnitWeight,

    /// <summary>使用观测自带的自定义权。</summary>
    CustomWeight
}

public enum RobustWeightingMethod
{
    None,
    Huber,
    TukeyBiweight
}

public sealed class AdjustmentOptions
{
    public WeightModel WeightModel { get; set; } = WeightModel.Distance;

    /// <summary>标准化残差超过该阈值时提示可能存在粗差；小于等于 0 表示关闭。</summary>
    public double OutlierWarningThreshold { get; set; } = 3.0;

    /// <summary>法方程条件数估计超过该阈值时给出警告；小于等于 0 表示关闭。</summary>
    public double ConditionNumberWarningThreshold { get; set; } = 1e12;

    /// <summary>抗差估计方法，默认不启用。</summary>
    public RobustWeightingMethod RobustWeighting { get; set; } = RobustWeightingMethod.None;

    public double HuberThreshold { get; set; } = 1.345;

    public double TukeyThreshold { get; set; } = 4.685;

    public int MaxRobustIterations { get; set; } = 20;

    public double RobustConvergenceTolerance { get; set; } = 1e-8;
}
