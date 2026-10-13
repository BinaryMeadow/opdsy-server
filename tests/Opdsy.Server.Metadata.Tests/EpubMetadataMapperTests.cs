using Opdsy.Server.Metadata.Epub;

namespace Opdsy.Server.Metadata.Tests;

public sealed class EpubMetadataMapperTests
{
    [Theory]
    [InlineData("2020-02-03", 2020, 2, 3)]
    [InlineData("2020-02", 2020, 2, 1)]
    [InlineData("2020", 2020, 1, 1)]
    [InlineData("2020-02-03T10:00:00Z", 2020, 2, 3)]
    public void Dates_are_parsed_leniently(string value, int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), EpubMetadataMapper.ParseDate(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    public void Unparseable_dates_are_null(string? value) =>
        Assert.Null(EpubMetadataMapper.ParseDate(value));
}
