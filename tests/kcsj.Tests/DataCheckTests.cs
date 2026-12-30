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
}
