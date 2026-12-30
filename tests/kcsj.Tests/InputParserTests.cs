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
    public void ParseObservationsText_AcceptsOptionalCustomWeight()
    {
        var withStation = InputParser.ParseObservationsText("A B 1.2 2.5 7 0.5");
        var withoutStation = InputParser.ParseObservationsText("A B 1.2 2.5 - 0.25");

        Assert.Equal(0.5, Assert.Single(withStation).CustomWeight);
        var observation = Assert.Single(withoutStation);
        Assert.Null(observation.StationCount);
        Assert.Equal(0.25, observation.CustomWeight);
    }

    [Fact]
    public void ParseObservationsText_RejectsInvalidCustomWeight()
    {
        Assert.Throws<FormatException>(
            () => InputParser.ParseObservationsText("A B 1.2 2.5 7 0"));
        Assert.Throws<FormatException>(
            () => InputParser.ParseObservationsText("A B 1.2 2.5 - -1"));
    }

    [Fact]
    public void BuildObservationsPreview_IncludesStationCountAndWeightColumns()
    {
        var observations = InputParser.ParseObservationsText(
            "A B 1.2 2.5 7 0.5\nA C 0.8 1.0");

        string preview = InputParser.BuildObservationsPreview(observations);

        Assert.Contains("测站数", preview);
        Assert.Contains("权", preview);
        Assert.Contains("\t7\t0.500000", preview);
        Assert.Contains("\t-\t-", preview);
    }
}
