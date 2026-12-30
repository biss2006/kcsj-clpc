namespace kcsj.Models;

public sealed class LoopClosureResult
{
    public IReadOnlyList<int> ObservationIndices { get; }

    /// <summary>闭合差（预测高差 - 观测高差），单位 m。</summary>
    public double Misclosure { get; }

    public double TotalDistanceKm { get; }

    /// <summary>按当前定权模型计算的闭合差权倒数。</summary>
    public double ClosureCofactor { get; set; }

    public double NormalizedMisclosure =>
        TotalDistanceKm > 0 ? Misclosure / Math.Sqrt(TotalDistanceKm) : double.NaN;

    public LoopClosureResult(
        IReadOnlyList<int> observationIndices,
        double misclosure,
        double totalDistanceKm)
    {
        ObservationIndices = observationIndices;
        Misclosure = misclosure;
        TotalDistanceKm = totalDistanceKm;
        ClosureCofactor = totalDistanceKm;
    }
}

public sealed class KnownPointClosureResult
{
    public string FromPoint { get; }
    public string ToPoint { get; }

    /// <summary>沿水准路线推算的高差。</summary>
    public double ObservedHeightDifference { get; }

    /// <summary>由已知点高程计算的高差。</summary>
    public double KnownHeightDifference { get; }

    /// <summary>不符值（推算高差 - 已知高差），单位 m。</summary>
    public double Misclosure { get; }

    public double RouteDistanceKm { get; }

    /// <summary>按当前定权模型计算的路线高差权倒数。</summary>
    public double ClosureCofactor { get; set; }

    public IReadOnlyList<int> ObservationIndices { get; }

    public KnownPointClosureResult(
        string fromPoint,
        string toPoint,
        double observedHeightDifference,
        double knownHeightDifference,
        double misclosure,
        double routeDistanceKm,
        IReadOnlyList<int> observationIndices)
    {
        FromPoint = fromPoint;
        ToPoint = toPoint;
        ObservedHeightDifference = observedHeightDifference;
        KnownHeightDifference = knownHeightDifference;
        Misclosure = misclosure;
        RouteDistanceKm = routeDistanceKm;
        ClosureCofactor = routeDistanceKm;
        ObservationIndices = observationIndices;
    }
}
