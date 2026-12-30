using kcsj.Services;

namespace kcsj.Tests;

public class InputParserTests
{
    [Fact]
    public void ParseObservationsText_AcceptsOptionalStationCount()
    {
        var observations = InputParser.ParseObservationsText("A B 1.2 2.5 7");

        var observation = Assert.Single(observations);
        Assert.Equal("A", observation.FromPoint);
        Assert.Equal("B", observation.ToPoint);
        Assert.Equal(1.2, observation.HeightDiff, 10);
        Assert.Equal(2.5, observation.Distance, 10);
        Assert.Equal(7, observation.StationCount);
    }

    [Fact]
    public void ParseObservationsText_RejectsInvalidStationCount()
    {
        Assert.Throws<FormatException>(
            () => InputParser.ParseObservationsText("A B 1.2 2.5 0"));
        Assert.Throws<FormatException>(
            () => InputParser.ParseObservationsText("A B 1.2 2.5 abc"));
    }

    [Fact]
    public void BuildObservationsPreview_IncludesStationCountColumn()
    {
        var observations = InputParser.ParseObservationsText("A B 1.2 2.5 7\nA C 0.8 1.0");

        string preview = InputParser.BuildObservationsPreview(observations);

        Assert.Contains("测站数", preview);
        Assert.Contains("\t7", preview);
        Assert.Contains("\t-", preview);
    }
}
