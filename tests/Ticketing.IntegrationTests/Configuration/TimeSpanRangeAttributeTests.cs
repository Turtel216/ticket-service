using Ticketing.Infrastructure.Configuration;

namespace Ticketing.IntegrationTests.Configuration;

public sealed class TimeSpanRangeAttributeTests
{
    [Theory]
    [InlineData("00:00:59", false)]
    [InlineData("00:01:00", true)]
    [InlineData("1.00:00:00", true)]
    [InlineData("1.00:00:01", false)]
    public void Bounds_are_inclusive(string value, bool valid) =>
        new TimeSpanRangeAttribute("00:01:00", "1.00:00:00").IsValid(TimeSpan.Parse(value, null)).ShouldBe(valid);

    [Fact]
    public void The_error_names_the_option_and_its_bounds() =>
        new TimeSpanRangeAttribute("00:01:00", "01:00:00").FormatErrorMessage("Lifetime")
            .ShouldBe("Lifetime must be between 00:01:00 and 01:00:00.");

    // RangeAttribute(typeof(TimeSpan), ...) can throw InvalidCastException here (about once in 200 rounds).
    [Fact]
    public async Task A_shared_instance_validates_from_many_threads_on_first_use()
    {
        for (var round = 0; round < 200; round++)
        {
            var range = new TimeSpanRangeAttribute("00:01:00", "1.00:00:00");
            using var start = new ManualResetEventSlim();
            var checks = Enumerable.Range(0, 8)
                .Select(_ => Task.Run(() =>
                {
                    start.Wait();
                    return range.IsValid(TimeSpan.FromMinutes(60));
                }))
                .ToArray();

            start.Set();

            (await Task.WhenAll(checks)).ShouldAllBe(static valid => valid);
        }
    }
}
