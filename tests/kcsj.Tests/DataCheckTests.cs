using kcsj.Models;
using kcsj.Services;

namespace kcsj.Tests;

public class DataCheckTests
{
    [Fact]
    public void Check_DuplicateEdgeWithHyphenatedNames_DoesNotCollide()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0),
            new KnownPoint("A-B", 1.0),
            new KnownPoint("C", 2.0),
            new KnownPoint("B-C", 3.0)
        ];
        List<Observation> observations =
        [
            new Observation("A-B", "C", 1.0, 1.0),
            new Observation("A", "B-C", 3.0, 1.0)
        ];

        DataCheckResult result = DataCheck.Check(known, observations);

        Assert.DoesNotContain(result.Warnings, warning => warning.Contains("重复"));
    }

    [Fact]
    public void Check_ReportsLoopClosureAndKnownPointRoute()
    {
        List<KnownPoint> known =
        [
            new KnownPoint("A", 0.0),
            new KnownPoint("B", 2.0)
        ];
        List<Observation> observations =
        [
            new Observation("A", "P", 1.0, 1.0),
            new Observation("P", "B", 0.8, 2.0),
            new Observation("A", "P", 1.05, 3.0)
        ];

        DataCheckResult result = DataCheck.Check(known, observations);

        Assert.True(result.IsValid);
        Assert.Contains(result.Infos, info => info.Contains("闭合环"));
        Assert.Contains(result.Infos, info => info.Contains("A -> B"));
        Assert.Contains(result.Infos, info => info.Contains("不符值"));
    }

    [Fact]
    public void Check_StationCountWeightModel_RequiresStationCounts()
    {
        List<KnownPoint> known = [new KnownPoint("A", 0.0)];
        List<Observation> observations =
        [
            new Observation("A", "B", 1.0, 1.0, 4),
            new Observation("A", "C", 2.0, 1.0)
        ];

        DataCheckResult result = DataCheck.Check(
            known,
            observations,
            new AdjustmentOptions { WeightModel = WeightModel.StationCount });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("第 2 条观测缺少测站数"));
    }

    [Fact]
    public void Check_CustomWeightModel_RequiresCustomWeights()
    {
        List<KnownPoint> known = [new KnownPoint("A", 0.0)];
        List<Observation> observations =
        [
            new Observation("A", "B", 1.0, 1.0, null, 0.5),
            new Observation("A", "C", 2.0, 1.0)
        ];

        DataCheckResult result = DataCheck.Check(
            known,
            observations,
            new AdjustmentOptions { WeightModel = WeightModel.CustomWeight });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("第 2 条观测缺少自定义权"));
    }

    [Fact]
    public void Check_DefaultDistanceModel_DoesNotRequireOptionalColumns()
    {
        List<KnownPoint> known = [new KnownPoint("A", 0.0)];
        List<Observation> observations =
        [
            new Observation("A", "B", 1.0, 1.0),
            new Observation("A", "B", 1.1, 2.0)
        ];

        DataCheckResult result = DataCheck.Check(known, observations);

        Assert.True(result.IsValid);
    }
}
