using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace Ticketing.Infrastructure.Configuration;

/// <summary>
/// An inclusive range for a <see cref="TimeSpan"/> option. Use it instead of
/// <c>[Range(typeof(TimeSpan), ...)]</c>: that attribute converts its bounds lazily, on first use, and is not
/// thread-safe while doing so. DataAnnotations shares attribute instances, so hosts validating options in
/// parallel (integration tests) fail at random with an InvalidCastException. This one parses up front.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TimeSpanRangeAttribute(string minimum, string maximum) : ValidationAttribute
{
    public TimeSpan Minimum { get; } = TimeSpan.Parse(minimum, CultureInfo.InvariantCulture);

    public TimeSpan Maximum { get; } = TimeSpan.Parse(maximum, CultureInfo.InvariantCulture);

    // Null is left to [Required], as RangeAttribute does.
    public override bool IsValid(object? value) => value switch
    {
        null => true,
        TimeSpan span => span >= Minimum && span <= Maximum,
        _ => false,
    };

    public override string FormatErrorMessage(string name) =>
        string.Create(CultureInfo.InvariantCulture, $"{name} must be between {Minimum} and {Maximum}.");
}
