using System.Collections.Generic;
using ImprovedBots.Core.Common;
using Xunit;

namespace ImprovedBots.Tests.Common;

public class BotIdCsvTests
{
    [Fact]
    public void FormatIds_NullOrEmpty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, BotIdCsv.FormatIds(null));
        Assert.Equal(string.Empty, BotIdCsv.FormatIds(System.Array.Empty<ushort>()));
    }

    [Fact]
    public void FormatIds_DeduplicatesFiltersZeroAndSorts()
    {
        string csv = BotIdCsv.FormatIds(new ushort[] { 42, 0, 7, 42, 100 });
        Assert.Equal("7,42,100", csv);
    }

    [Fact]
    public void ParseIds_HandlesWhitespaceInvalidAndZero()
    {
        var ids = BotIdCsv.ParseIds(" 42, , 0, abc, 7, 99999, 12 ");
        Assert.Equal(new List<ushort> { 42, 7, 12 }, ids);
        Assert.Empty(BotIdCsv.ParseIds(null));
        Assert.Empty(BotIdCsv.ParseIds("   "));
    }

    [Fact]
    public void FormatStates_EncodesReturningSuffix()
    {
        Assert.Equal(string.Empty, BotIdCsv.FormatStates(null));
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

        Assert.Equal(new HashSet<ushort> { 5, 12, 18 }, active);
        Assert.Equal(new HashSet<ushort> { 12 }, returning);

        BotIdCsv.ParseStates(string.Empty, active, returning);
        Assert.Empty(active);
        Assert.Empty(returning);
    }
}
