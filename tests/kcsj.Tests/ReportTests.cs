using kcsj.Models;
using kcsj.Services;

namespace kcsj.Tests;

public class ReportTests
{
    [Fact]
    public void BuildReportText_ContainsCovarianceMatrixAndMetadata()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("BM1", 100.0),
            new KnownPoint("BM2", 102.0)
        ];
        List<Observation> observations =
        [
            new Observation("BM1", "P", 1.1, 1.0, 5, 0.8),
            new Observation("P", "BM2", 0.8, 1.0)
        ];
        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(known, observations);

        string report = Report.BuildReportText(known, observations, result);

        Assert.Contains("定权方式：按距离定权", report);
        Assert.Contains("单位权中误差：", report);
        Assert.Contains("m/√km", report);
        Assert.Contains("八、未知点高程协方差矩阵 (m²)", report);
        Assert.Contains("P", report);
        Assert.Contains("0.00250000", report);
        Assert.Contains("闭合差检核", report);
    }

    [Fact]
    public void Adjust_ZeroRedundancy_HasNaNPrecision()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("BM1", 100.0)
        ];
        List<Observation> observations =
        [
            new Observation("BM1", "P", 1.0, 2.0)
        ];

        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(known, observations);

        Assert.True(double.IsNaN(result.Sigma0));
        Assert.Null(result.CovarianceMatrix);
        Assert.Equal(101.0, result.UnknownElevations["P"], 10);
        Assert.Throws<InvalidOperationException>(
            () => result.GetRelativeElevationError("BM1", "P"));
    }
}
