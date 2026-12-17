using System.Diagnostics;
using Microsoft.AspNetCore.Http.HttpResults;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;
using Ticketing.Domain.Holds;

namespace Ticketing.Api.ErrorHandling;

/// <summary>
/// The one place that turns error codes into HTTP. Every error body is an
/// RFC 9457 problem with a machine-readable <c>code</c> and the <c>traceId</c> of its log lines.
/// </summary>
internal static class ProblemDetailsMapper
{
    public const string CodeKey = "code";
    public const string TraceIdKey = "traceId";
    public const string UnavailableSeatIdsKey = "unavailableSeatIds";

    /// <summary>Endpoints end with this: the success mapping, or the error as a problem.</summary>
    public static Results<TOk, ProblemHttpResult> ToHttpResult<T, TOk>(this Result<T> result, Func<T, TOk> onSuccess)
        where TOk : IResult =>
        result.Match<Results<TOk, ProblemHttpResult>>(value => onSuccess(value), static error => error.ToProblem());

    public static ProblemHttpResult ToProblem(this DomainError error) =>
        TypedResults.Problem(
            detail: error.Message,
            statusCode: StatusCodeFor(error.Code),
            extensions: ExtensionsFor(error));

    public static int StatusCodeFor(string code) => code switch
    {
        ErrorCodes.ValidationFailed => StatusCodes.Status400BadRequest,
        ApiErrorCodes.Unauthenticated or ApplicationErrorCodes.InvalidCredentials => StatusCodes.Status401Unauthorized,
        ApiErrorCodes.Forbidden => StatusCodes.Status403Forbidden,
        ApplicationErrorCodes.NotFound => StatusCodes.Status404NotFound,
        ErrorCodes.SeatsUnavailable or ErrorCodes.HoldNotActive or ErrorCodes.EventNotOnSale
            or ErrorCodes.OpenHoldExists or ApplicationErrorCodes.EmailTaken => StatusCodes.Status409Conflict,
        ApiErrorCodes.RateLimited => StatusCodes.Status429TooManyRequests,
        _ => throw new UnreachableException($"Error code '{code}' has no HTTP status in {nameof(ProblemDetailsMapper)}."),
    };

    /// <summary>
    /// Runs for every problem the app writes, including those from the framework (unmatched routes,
    /// failed binding or validation, unhandled exceptions), so all of them carry the same fields.
    /// </summary>
    public static void Customize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;

        // The bare W3C trace ID, as Serilog records it (@tr), instead of the framework's full traceparent.
        problem.Extensions[TraceIdKey] = Activity.Current?.TraceId.ToHexString() ?? context.HttpContext.TraceIdentifier;

        if (!problem.Extensions.ContainsKey(CodeKey)
            && DefaultCodeFor(problem.Status ?? context.HttpContext.Response.StatusCode) is { } code)
        {
            problem.Extensions[CodeKey] = code;
        }
    }

    /// <summary>
    /// The code for statuses that have only one meaning when the framework writes them, null for the rest
    /// (409 has several). A 401 from the framework is always a token problem, only login answers invalid_credentials.
    /// </summary>
    public static string? DefaultCodeFor(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => ErrorCodes.ValidationFailed,
        StatusCodes.Status401Unauthorized => ApiErrorCodes.Unauthenticated,
        StatusCodes.Status403Forbidden => ApiErrorCodes.Forbidden,
        StatusCodes.Status404NotFound => ApplicationErrorCodes.NotFound,
        StatusCodes.Status429TooManyRequests => ApiErrorCodes.RateLimited,
        _ => null,
    };

    private static Dictionary<string, object?> ExtensionsFor(DomainError error) => error switch
    {
        // Lets a client grey out exactly the seats it lost and retry with the rest.
        SeatsUnavailableError { SeatIds: var seatIds } => new() { [CodeKey] = error.Code, [UnavailableSeatIdsKey] = seatIds },
        _ => new() { [CodeKey] = error.Code },
    };
}
