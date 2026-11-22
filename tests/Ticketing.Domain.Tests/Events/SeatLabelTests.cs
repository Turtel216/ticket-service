using Ticketing.Domain.Common;
using Ticketing.Domain.Events;

namespace Ticketing.Domain.Tests.Events;

public sealed class SeatLabelTests
{
    [Fact]
    public void Label_keeps_trimmed_parts_and_prints_as_section_row_number()
    {
        var label = SeatLabel.Create(" A ", " 1", 7).ShouldBeSuccess();

        (label.Section, label.Row, label.Number, label.ToString()).ShouldBe(("A", "1", 7, "A-1-7"));
    }

    [Fact]
    public void Labels_with_the_same_parts_are_equal() =>
        SeatLabel.Create("A", "1", 1).ShouldBe(SeatLabel.Create("A", "1", 1));

    [Theory]
    [InlineData("", "1", 1)]
    [InlineData("A", " ", 1)]
    [InlineData("A", "1", 0)]
    [InlineData("A", "1", -3)]
    public void Incomplete_label_is_rejected(string section, string row, int number) =>
        SeatLabel.Create(section, row, number).ShouldBeFailure(ErrorCodes.ValidationFailed);
}
