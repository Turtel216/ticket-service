using Ticketing.Domain.Common;

namespace Ticketing.Domain.Tests.Common;

public sealed class ResultTests
{
    private static readonly DomainError _error = DomainError.Validation("bad input");

    [Fact]
    public void Value_converts_implicitly_to_success()
    {
        Result<int> result = 42;

        result.IsSuccess.ShouldBeTrue();
        result.ShouldBe(new Result<int>.Success(42));
    }

    [Fact]
    public void Error_converts_implicitly_to_failure()
    {
        Result<int> result = _error;

        result.IsSuccess.ShouldBeFalse();
        result.ShouldBe(new Result<int>.Failure(_error));
    }

    [Fact]
    public void Ok_is_a_success_holding_unit() =>
        Result.Ok().ShouldBe(Result.Success(Unit.Value));

    [Fact]
    public void Match_picks_the_branch_of_the_case() =>
        (Result.Success(2).Match(v => $"value {v}", e => e.Code),
         Result.Failure<int>(_error).Match(v => $"value {v}", e => e.Code))
        .ShouldBe(("value 2", ErrorCodes.ValidationFailed));

    [Fact]
    public void Map_transforms_a_success() =>
        Result.Success(2).Map(static v => v * 10).ShouldBe(Result.Success(20));

    [Fact]
    public void Map_passes_a_failure_through_without_calling_the_function() =>
        Result.Failure<int>(_error)
            .Map<int>(static _ => throw new InvalidOperationException("must not run"))
            .ShouldBe(Result.Failure<int>(_error));

    [Fact]
    public void Bind_chains_into_the_next_result() =>
        Result.Success(2).Bind(static v => Result.Success($"#{v}")).ShouldBe(Result.Success("#2"));

    [Fact]
    public void Bind_returns_the_failure_of_the_next_step() =>
        Result.Success(2).Bind(static _ => Result.Failure<string>(_error)).ShouldBe(Result.Failure<string>(_error));

    [Fact]
    public void Bind_short_circuits_on_failure() =>
        Result.Failure<int>(_error)
            .Bind<string>(static _ => throw new InvalidOperationException("must not run"))
            .ShouldBe(Result.Failure<string>(_error));
}
