using System.Reflection;
using Ticketing.Domain.Common;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>
/// What a use-case handler looks like: <c>&lt;UseCase&gt;Handler</c> in the
/// <c>&lt;Feature&gt;/&lt;UseCase&gt;/</c> folder, with one public <c>Handle</c> method.
/// </summary>
internal static class HandlerShape
{
    internal sealed record Rule(string Description, Func<Type, bool> Holds);

    public static Rule NamedAfterItsFolder { get; } = new(
        "must be named <UseCase>Handler after the use-case folder it lives in",
        static handler => handler.Name == $"{UseCase(handler)}Handler");

    public static Rule HasOnlyHandle { get; } = new(
        "must have one public method, Handle",
        static handler => PublicMethods(handler) is [{ Name: "Handle" }]);

    public static Rule TakesItsRequestAndAToken { get; } = new(
        "Handle must take a <UseCase>Command or <UseCase>Query, then a CancellationToken (Must 4)",
        static handler => Handle(handler)?.GetParameters() is [var request, var token] &&
            request.ParameterType.Name is var name &&
            (name == $"{UseCase(handler)}Command" || name == $"{UseCase(handler)}Query") &&
            token.ParameterType == typeof(CancellationToken));

    public static Rule ReturnsAResult { get; } = new(
        "Handle must return Task<Result<T>>, so expected failures are values (Must 5)",
        static handler => Handle(handler)?.ReturnType is { IsGenericType: true } task &&
            task.GetGenericTypeDefinition() == typeof(Task<>) &&
            task.GetGenericArguments() is [{ IsGenericType: true } result] &&
            result.GetGenericTypeDefinition() == typeof(Result<>));

    public static IReadOnlyList<Rule> All { get; } =
        [NamedAfterItsFolder, HasOnlyHandle, TakesItsRequestAndAToken, ReturnsAResult];

    public static IEnumerable<Rule> BrokenBy(Type handler) => All.Where(rule => !rule.Holds(handler));

    private static string UseCase(Type handler) => handler.Namespace?.Split('.')[^1] ?? "";

    private static MethodInfo[] PublicMethods(Type handler) =>
        handler.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);

    private static MethodInfo? Handle(Type handler) =>
        PublicMethods(handler).FirstOrDefault(static method => method.Name == "Handle");
}
