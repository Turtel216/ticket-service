using Mono.Cecil;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>Reads compiled code, where lambdas and async methods have already moved into nested types.</summary>
internal static class Il
{
    /// <summary>
    /// A type's methods with those of its nested types, where the compiler puts lambdas, closures and
    /// async state machines, so a call inside any of them counts against the type that wrote it.
    /// </summary>
    public static IEnumerable<MethodDefinition> MethodsWithNested(this TypeDefinition type) =>
        type.Methods.Concat(type.NestedTypes.SelectMany(static nested => nested.MethodsWithNested()));

    /// <summary>Every method a body calls, constructs or takes as a delegate.</summary>
    public static IEnumerable<MethodReference> CalledMethods(this MethodDefinition method) =>
        method.HasBody ? method.Body.Instructions.Select(static i => i.Operand).OfType<MethodReference>() : [];
}
