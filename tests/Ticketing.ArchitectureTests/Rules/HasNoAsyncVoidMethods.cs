using System.Runtime.CompilerServices;
using Mono.Cecil;
using NetArchTest.Rules;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>
/// Passes a type with no <c>async void</c> method or lambda: the compiler marks every async method with
/// <see cref="AsyncStateMachineAttribute"/>, so one that returns <c>void</c> is <c>async void</c>.
/// </summary>
internal sealed class HasNoAsyncVoidMethods : ICustomRule
{
    public bool MeetsRule(TypeDefinition type) => !type.MethodsWithNested().Any(IsAsyncVoid);

    private static bool IsAsyncVoid(MethodDefinition method) =>
        method.ReturnType.MetadataType == MetadataType.Void &&
        method.CustomAttributes.Any(static attribute => attribute.AttributeType.FullName == typeof(AsyncStateMachineAttribute).FullName);
}
