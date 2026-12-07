using System.Diagnostics;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Ticketing.Api.ErrorHandling;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;
using Ticketing.Domain.Holds;

namespace Ticketing.IntegrationTests.ErrorHandling;

public sealed class ProblemDetailsMapperTests
{
    /// <summary>Every code any layer declares, so a new one cannot ship without an HTTP status.</summary>
    public static TheoryData<string> DeclaredErrorCodes() =>
    [
        .. new[] { typeof(ErrorCodes), typeof(ApplicationErrorCodes), typeof(ApiErrorCodes) }
            .SelectMany(static type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(static field => field is { IsLiteral: true } && field.FieldType == typeof(string))
            .Select(static field => (string)field.GetRawConstantValue()!),
    ];

    [Theory]
    [MemberData(nameof(DeclaredErrorCodes))]
    public void Every_declared_error_code_has_a_client_error_status(string code) =>
        ProblemDetailsMapper.StatusCodeFor(code).ShouldBeInRange(400, 499);

    [Fact]
    public void An_unmapped_code_is_a_programming_error() =>
        Should.Throw<UnreachableException>(static () => ProblemDetailsMapper.StatusCodeFor("no_such_code"));

    [Fact]
    public void Each_default_code_maps_back_to_its_status() =>
        Enumerable.Range(400, 200)
            .Select(static status => (status, code: ProblemDetailsMapper.DefaultCodeFor(status)))
            .Where(static pair => pair.code is not null)
            .ShouldAllBe(static pair => ProblemDetailsMapper.StatusCodeFor(pair.code!) == pair.status);

    [Fact]
    public void A_conflict_has_no_default_code_because_it_has_several_causes() =>
        ProblemDetailsMapper.DefaultCodeFor(StatusCodes.Status409Conflict).ShouldBeNull();

    [Fact]
    public void A_domain_error_becomes_a_problem_with_its_status_code_and_message()
    {
        var problem = HoldErrors.EventNotOnSale(Guid.Empty).ToProblem();

        problem.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        problem.ProblemDetails.ShouldSatisfyAllConditions(
            static details => details.Detail.ShouldBe($"Event {Guid.Empty} is not on sale."),
            static details => details.Extensions[ProblemDetailsMapper.CodeKey].ShouldBe(ErrorCodes.EventNotOnSale),
            static details => details.Extensions.ShouldNotContainKey(ProblemDetailsMapper.UnavailableSeatIdsKey));
    }

    [Fact]
    public void Seats_unavailable_lists_exactly_the_lost_seats()
    {
        Guid[] lost = [Guid.CreateVersion7(), Guid.CreateVersion7()];

        var problem = new SeatsUnavailableError(lost).ToProblem();

        problem.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        problem.ProblemDetails.Extensions[ProblemDetailsMapper.CodeKey].ShouldBe(ErrorCodes.SeatsUnavailable);
        problem.ProblemDetails.Extensions[ProblemDetailsMapper.UnavailableSeatIdsKey].ShouldBe(lost);
    }

    [Fact]
    public void A_successful_result_takes_the_success_mapping() =>
        Result.Success(42).ToHttpResult(TypedResults.Ok).Result
            .ShouldBeOfType<Ok<int>>().Value.ShouldBe(42);

    [Fact]
    public void A_failed_result_becomes_its_problem() =>
        Result.Failure<int>(ApplicationErrors.NotFound).ToHttpResult(TypedResults.Ok).Result
            .ShouldBeOfType<ProblemHttpResult>().StatusCode.ShouldBe(StatusCodes.Status404NotFound);
}
