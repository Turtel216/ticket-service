using Mono.Cecil;
using NetArchTest.Rules;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>
/// Classes are sealed by default: a concrete class passes if it is sealed, or if
/// another type in its own assembly derives from it, as <c>SeatsUnavailableError</c> does from <c>DomainError</c>.
/// Interfaces, abstract and static classes pass.
/// </summary>
internal sealed class IsSealedUnlessInherited : ICustomRule
{
    public bool MeetsRule(TypeDefinition type) =>
        !type.IsClass || type.IsAbstract || type.IsSealed || IsInheritedInItsAssembly(type);

    private static bool IsInheritedInItsAssembly(TypeDefinition type) =>
        type.Module.GetTypes().Any(other => other.BaseType?.GetElementType().FullName == type.FullName);
}
