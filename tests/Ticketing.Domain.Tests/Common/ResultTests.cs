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

    [Fact]
    public async Task BindAsync_awaits_the_next_step_of_a_success() =>
        (await Result.Success(2).BindAsync(static v => Task.FromResult(Result.Success($"#{v}"))))
            .ShouldBe(Result.Success("#2"));

    [Fact]
    public async Task BindAsync_passes_a_failure_through_without_running_the_next_step() =>
        (await Result.Failure<int>(_error)
            .BindAsync<int, string>(static _ => throw new InvalidOperationException("must not run")))
            .ShouldBe(Result.Failure<string>(_error));

    [Fact]
    public void Traverse_collects_every_value_in_order() =>
        Enumerable.Range(1, 3).Traverse(static v => Result.Success(v * 10)).ShouldBeSuccess().ShouldBe([10, 20, 30]);

    [Fact]
    public void Traverse_of_nothing_is_an_empty_success() =>
        Array.Empty<int>().Traverse(Result.Success).ShouldBeSuccess().ShouldBeEmpty();

    [Fact]
    public void Traverse_returns_the_first_failure_and_maps_nothing_after_it()
    {
        var first = DomainError.Validation("first");
        var mapped = new List<int>();

        var result = Enumerable.Range(1, 4).Traverse(v =>
        {
            mapped.Add(v);
            return v >= 2 ? Result.Failure<int>(v == 2 ? first : _error) : v;
        });

        result.ShouldBe(Result.Failure<IReadOnlyList<int>>(first));
        mapped.ShouldBe([1, 2]);
    }
}
