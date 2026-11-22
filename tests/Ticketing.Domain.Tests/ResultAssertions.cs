using Ticketing.Domain.Common;

namespace Ticketing.Domain.Tests;

internal static class ResultAssertions
{
    public static T ShouldBeSuccess<T>(this Result<T> result) =>
        result.Match(
            static value => value,
            static error => throw new ShouldAssertException(
                $"Expected a success but got {error.Code}: {error.Message}"));

    public static DomainError ShouldBeFailure<T>(this Result<T> result, string expectedCode)
    {
        var error = result.Match(
            static value => throw new ShouldAssertException($"Expected a failure but got {value}"),
            static error => error);
        error.Code.ShouldBe(expectedCode);
        return error;
    }
}
