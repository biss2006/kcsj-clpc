namespace kcsj.Models;

public enum WeightModel
{
    /// <summary>按水准路线长度定权：p = 1 / S，S 单位为 km。</summary>
    Distance,

    /// <summary>按测站数定权：p = 1 / 测站数。</summary>
    StationCount,

    /// <summary>等权观测：p = 1。</summary>
    UnitWeight
}

public sealed class AdjustmentOptions
{
    public WeightModel WeightModel { get; set; } = WeightModel.Distance;

    /// <summary>标准化残差超过该阈值时提示可能存在粗差；小于等于 0 表示关闭。</summary>
    public double OutlierWarningThreshold { get; set; } = 3.0;

    /// <summary>法方程条件数估计超过该阈值时给出警告；小于等于 0 表示关闭。</summary>
    public double ConditionNumberWarningThreshold { get; set; } = 1e12;
}
