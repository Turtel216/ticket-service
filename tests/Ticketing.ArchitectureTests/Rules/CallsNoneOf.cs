using Mono.Cecil;
using NetArchTest.Rules;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>A member production code must not call; without a member name, the whole type is off limits.</summary>
internal sealed record ForbiddenCall(string Type, string? Member = null)
{
    /// <remarks><c>GetElementType</c> turns <c>Task`1&lt;int&gt;</c> back into <c>Task`1</c>.</remarks>
    public bool Matches(MethodReference called) =>
        called.DeclaringType.GetElementType().FullName == Type && (Member is null || called.Name == Member);
}

/// <summary>Passes a type whose methods, lambdas and async state machines call none of the forbidden members.</summary>
internal sealed class CallsNoneOf(params IReadOnlyList<ForbiddenCall> forbidden) : ICustomRule
{
    public bool MeetsRule(TypeDefinition type) =>
        !type.MethodsWithNested()
            .SelectMany(static method => method.CalledMethods())
            .Any(called => forbidden.Any(call => call.Matches(called)));
}
