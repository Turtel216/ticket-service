using System.Diagnostics;

namespace Ticketing.Domain.Common;

/// <summary>
/// The outcome of an operation that can fail in an expected way: either a
/// <see cref="Success"/> holding a value or a <see cref="Failure"/> holding a <see cref="DomainError"/>.
/// A closed union: the private constructor allows no cases besides the two nested ones.
/// </summary>
/// <remarks>
/// Both a value and an error convert implicitly, so a method returning <c>Result&lt;Hold&gt;</c>
/// can simply <c>return hold;</c> or <c>return error;</c>.
/// </remarks>
public abstract record Result<T>
{
    private Result()
    {
    }

    public sealed record Success(T Value) : Result<T>;

    public sealed record Failure(DomainError Error) : Result<T>;
    public bool IsSuccess => this is Success;

    public static implicit operator Result<T>(T value) => new Success(value);

    public static implicit operator Result<T>(DomainError error) => new Failure(error);

    public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<DomainError, TOut> onFailure) => this switch
    {
        Success(var value) => onSuccess(value),
        Failure(var error) => onFailure(error),
        _ => throw new UnreachableException(),
    };

    public Result<TOut> Map<TOut>(Func<T, TOut> map) =>
        Match(value => Result.Success(map(value)), Result.Failure<TOut>);

    public Result<TOut> Bind<TOut>(Func<T, Result<TOut>> bind) =>
        Match(bind, Result.Failure<TOut>);
}

/// <summary>Factory methods for <see cref="Result{T}"/>, for when an implicit conversion cannot apply.</summary>
public static class Result
{
    public static Result<Unit> Ok() => new Result<Unit>.Success(Unit.Value);

    public static Result<T> Success<T>(T value) => new Result<T>.Success(value);

    public static Result<T> Failure<T>(DomainError error) => new Result<T>.Failure(error);

    /// <summary>
    /// <see cref="Result{T}.Bind{TOut}"/> into an asynchronous step, such as one that reads or writes the
    /// database, a failure passes through without running it.
    /// </summary>
    public static Task<Result<TOut>> BindAsync<T, TOut>(this Result<T> result, Func<T, Task<Result<TOut>>> bind) =>
        result.Match(bind, static error => Task.FromResult(Failure<TOut>(error)));

    /// <summary>
    /// Applies <paramref name="f"/> to each item in order and collects the values, or returns the
    /// first failure without mapping the items after it.
    /// </summary>
    public static Result<IReadOnlyList<TOut>> Traverse<T, TOut>(this IEnumerable<T> source, Func<T, Result<TOut>> f)
    {
        var values = new List<TOut>();

        foreach (var item in source)
        {
            switch (f(item))
            {
                case Result<TOut>.Success(var value):
                    values.Add(value);
                    break;
                case Result<TOut>.Failure(var error):
                    return error;
            }
        }

        return Success<IReadOnlyList<TOut>>(values);
    }
}
