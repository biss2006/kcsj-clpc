using kcsj.Models;
using kcsj.Services;

namespace kcsj.Tests;

public class LeastSquaresTests
{
    [Fact]
    public void Adjust_SimpleNetwork_ComputesExpectedResults()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("BM1", 100.0),
            new KnownPoint("BM2", 102.0)
        ];
        List<Observation> observations =
        [
            new Observation("BM1", "P", 1.1, 1.0),
            new Observation("P", "BM2", 0.8, 1.0)
        ];

        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(known, observations);

        Assert.Equal(101.15, result.UnknownElevations["P"], 10);
        Assert.Equal(0.05, result.Residuals[0], 10);
        Assert.Equal(0.05, result.Residuals[1], 10);
        Assert.Equal(Math.Sqrt(0.005), result.Sigma0, 10);
        Assert.Equal(0.05, result.UnknownElevationErrors["P"], 10);
        Assert.Equal(0.05, result.ObservationResults[0].AdjustedHeightDiffError, 10);
        Assert.Equal(0.5, result.ObservationResults[0].ResidualCofactor, 10);
        Assert.Equal(0.5, result.ObservationResults[0].RedundancyContribution, 10);
        Assert.Equal(1.0, result.ObservationResults[0].StandardizedResidual, 10);
        Assert.Equal("P", result.WeakestPoint);
        Assert.Equal(0.05, result.WeakestPointError, 10);
        Assert.Equal(0.5, result.CofactorMatrix![0, 0], 10);
        Assert.Equal(0.0025, result.CovarianceMatrix![0, 0], 10);
        Assert.Equal(0.05, result.GetRelativeElevationError("BM1", "P"), 10);
        Assert.Equal(0.0, result.GetRelativeElevationError("BM1", "BM2"), 10);
    }

    [Fact]
    public void Adjust_LongDistances_DoesNotFalselyFailInversion()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("BM1", 0.0),
            new KnownPoint("BM2", 2.0)
        ];
        List<Observation> observations =
        [
            new Observation("BM1", "P", 1.1, 1000.0),
            new Observation("P", "BM2", 0.8, 1000.0)
        ];

        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(known, observations);

        Assert.Equal(1.15, result.UnknownElevations["P"], 8);
        Assert.Equal(0.05, result.UnknownElevationErrors["P"], 6);
    }

    [Fact]
    public void Adjust_StationCountWeighting_ChangesResult()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0),
            new KnownPoint("B", 2.0)
        ];
        List<Observation> observations =
        [
            new Observation("A", "P", 1.0, 1.0, 1),
            new Observation("P", "B", 0.8, 1.0, 3)
        ];

        LeastSquaresResult distanceResult = LeastSquaresAdjustmentService.Adjust(
            known,
            observations,
            new AdjustmentOptions { WeightModel = WeightModel.Distance });
        LeastSquaresResult stationResult = LeastSquaresAdjustmentService.Adjust(
            known,
            observations,
            new AdjustmentOptions { WeightModel = WeightModel.StationCount });

        Assert.Equal(1.1, distanceResult.UnknownElevations["P"], 10);
        Assert.Equal(1.05, stationResult.UnknownElevations["P"], 10);
        Assert.Equal(1.0, stationResult.ObservationResults[0].Weight, 10);
        Assert.Equal(1.0 / 3.0, stationResult.ObservationResults[1].Weight, 10);
    }

    [Fact]
    public void Adjust_CustomWeightWeighting_UsesObservationWeight()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0),
            new KnownPoint("B", 2.0)
        ];
        List<Observation> observations =
        [
            new Observation("A", "P", 1.0, 1.0, null, 1.0),
            new Observation("P", "B", 0.8, 1.0, null, 3.0)
        ];

        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(
            known,
            observations,
            new AdjustmentOptions { WeightModel = WeightModel.CustomWeight });

        Assert.Equal(1.15, result.UnknownElevations["P"], 10);
        Assert.Equal(1.0, result.ObservationResults[0].Weight, 10);
        Assert.Equal(3.0, result.ObservationResults[1].Weight, 10);
    }

    [Fact]
    public void Adjust_CustomWeightWeighting_ThrowsWhenWeightMissing()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0)
        ];
        List<Observation> observations =
        [
            new Observation("A", "P", 1.0, 1.0)
        ];

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => LeastSquaresAdjustmentService.Adjust(
                known,
                observations,
                new AdjustmentOptions { WeightModel = WeightModel.CustomWeight }));

        Assert.Contains("缺少自定义权", exception.Message);
    }

    [Fact]
    public void Adjust_FlagsObservationWithLargeStandardizedResidual()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0)
        ];
        List<Observation> observations = [];
        for (int i = 0; i < 10; i++)
        {
            observations.Add(new Observation("A", "P", 1.0, 1.0));
        }
        observations.Add(new Observation("A", "P", 2.0, 1.0));

        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(known, observations);

        Assert.True(result.ObservationResults[10].StandardizedResidual < -3.0);
        Assert.Contains(result.Warnings, warning => warning.Contains("第 11 条观测"));
        Assert.Contains("粗差", result.Warnings[0]);
    }

    [Theory]
    [InlineData(RobustWeightingMethod.Huber)]
    [InlineData(RobustWeightingMethod.TukeyBiweight)]
    public void Adjust_RobustEstimation_DownweightsOutlier(RobustWeightingMethod method)
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0)
        ];
        List<Observation> observations = [];
        for (int i = 0; i < 10; i++)
        {
            observations.Add(new Observation("A", "P", 1.0, 1.0));
        }
        observations.Add(new Observation("A", "P", 2.0, 1.0));

        LeastSquaresResult classic =
            LeastSquaresAdjustmentService.Adjust(known, observations);
        LeastSquaresResult robust = LeastSquaresAdjustmentService.Adjust(
            known,
            observations,
            new AdjustmentOptions { RobustWeighting = method });

        Assert.True(robust.UnknownElevations["P"] < classic.UnknownElevations["P"]);
        Assert.InRange(robust.UnknownElevations["P"], 0.999, 1.05);
        Assert.True(robust.ObservationResults[10].RobustWeightFactor < 0.5);
        Assert.Contains(
            robust.Warnings,
            warning => warning.Contains("第 11 条观测") &&
                       (warning.Contains("降权") || warning.Contains("粗差")));
        Assert.True(robust.RobustIterations >= 1);
    }

    [Fact]
    public void Adjust_DisconnectedNetwork_ThrowsFriendlyError()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0)
        ];
        List<Observation> observations =
        [
            new Observation("A", "P", 1.0, 1.0),
            new Observation("Q", "R", 1.0, 1.0)
        ];

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => LeastSquaresAdjustmentService.Adjust(known, observations));

        Assert.Contains("没有与任何已知点连通", exception.Message);
    }

    [Fact]
    public void Adjust_DuplicateKnownPoint_ThrowsFriendlyError()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0),
            new KnownPoint(" a ", 1.0)
        ];
        List<Observation> observations =
        [
            new Observation("A", "P", 1.0, 1.0)
        ];

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => LeastSquaresAdjustmentService.Adjust(known, observations));

        Assert.Contains("已知点点名重复", exception.Message);
    }

    [Fact]
    public void Adjust_SquareLoop_ReportsLoopClosure()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0)
        ];
        List<Observation> observations =
        [
            new Observation("A", "P", 1.0, 1.0),
            new Observation("P", "Q", 1.0, 1.0),
            new Observation("Q", "A", -2.1, 1.0)
        ];

        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(known, observations);

        LoopClosureResult closure = Assert.Single(result.LoopClosures);
        Assert.Equal(0.1, closure.Misclosure, 10);
        Assert.Equal(3.0, closure.TotalDistanceKm, 10);
        Assert.Equal(3, closure.ObservationIndices.Count);
    }

    [Fact]
    public void Adjust_KnownPointRoute_ReportsKnownPointClosure()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("BM1", 100.0),
            new KnownPoint("BM2", 102.0)
        ];
        List<Observation> observations =
        [
            new Observation("BM1", "P", 1.1, 1.0),
            new Observation("P", "BM2", 0.8, 1.0)
        ];

        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(known, observations);

        KnownPointClosureResult closure = Assert.Single(result.KnownPointClosures);
        Assert.Equal("BM1", closure.FromPoint);
        Assert.Equal("BM2", closure.ToPoint);
        Assert.Equal(-0.1, closure.Misclosure, 10);
        Assert.Equal(2.0, closure.RouteDistanceKm, 10);
    }

    [Fact]
    public void Adjust_LowOutlierThreshold_ReportsClosureWarning()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0)
        ];
        List<Observation> observations =
        [
            new Observation("A", "P", 1.0, 1.0),
            new Observation("P", "Q", 1.0, 1.0),
            new Observation("Q", "A", -2.1, 1.0)
        ];

        LeastSquaresResult result = LeastSquaresAdjustmentService.Adjust(
            known,
            observations,
            new AdjustmentOptions { OutlierWarningThreshold = 0.5 });

        Assert.Contains(result.Warnings, warning => warning.Contains("闭合环"));
        Assert.Equal(3.0, result.LoopClosures[0].ClosureCofactor, 10);
    }
}
