using ImprovedBots.Core.Common;

namespace ImprovedBots.Tests.Common;

public class BotIdCsvTests
{
    [Fact]
    public void FormatIds_NullOrEmpty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, BotIdCsv.FormatIds(botIds: null));
        Assert.Equal(string.Empty, BotIdCsv.FormatIds([]));
    }

    [Fact]
    public void FormatIds_DeduplicatesFiltersZeroAndSorts()
    {
        string csv = BotIdCsv.FormatIds([42, 0, 7, 42, 100]);
        Assert.Equal("7,42,100", csv);
    }

    [Fact]
    public void ParseIds_HandlesWhitespaceInvalidAndZero()
    {
        var ids = BotIdCsv.ParseIds(" 42, , 0, abc, 7, 99999, 12 ");
        Assert.Equal([42, 7, 12], ids);
        Assert.Empty(BotIdCsv.ParseIds(csv: null));
        Assert.Empty(BotIdCsv.ParseIds("   "));
    }

    [Fact]
    public void FormatStates_EncodesReturningSuffix()
    {
        Assert.Equal(string.Empty, BotIdCsv.FormatStates((IReadOnlyCollection<(ushort BotId, bool IsReturning)>?)null));
        Assert.Equal(string.Empty, BotIdCsv.FormatStates(new List<(ushort, bool)>()));

        var states = new List<(ushort BotId, bool IsReturning)> { (5, false), (12, true) };
        Assert.Equal("5,12:R", BotIdCsv.FormatStates(states));
    }

    [Fact]
    public void ParseStates_ClearsPreviousAndParsesReturningFlag()
    {
        var active = new HashSet<ushort> { 99 };
        var returning = new HashSet<ushort> { 99 };

        BotIdCsv.ParseStates(" 5, 12:R , bad , 18 ", active, returning);

        Assert.Equal([5, 12, 18], active);
        Assert.Equal([12], returning);

        BotIdCsv.ParseStates(string.Empty, active, returning);
        Assert.Empty(active);
        Assert.Empty(returning);
    }

    [Fact]
    public void FormatStates_EncodesOutsideAndReturningSuffixes()
    {
        var states = new List<(ushort BotId, bool IsReturning, bool IsOutside)>
        {
            (5, false, true),
            (12, true, true),
            (18, true, false)
        };
        Assert.Equal("5:O,12:R:O,18:R", BotIdCsv.FormatStates(states));
    }

    [Fact]
    public void ParseStates_ParsesOutsideFlag()
    {
        var active = new HashSet<ushort>();
        var returning = new HashSet<ushort>();
        var outside = new HashSet<ushort>();

        BotIdCsv.ParseStates("5:O,12:R:O,18:R", active, returning, outside);

        Assert.Equal([5, 12, 18], active);
        Assert.Equal([12, 18], returning);
        Assert.Equal([5, 12], outside);
    }
}