using System.Runtime.CompilerServices;
using Mono.Cecil;
using NetArchTest.Rules;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>
/// Passes a type that no outside code can change except through its methods: no public setter other than
/// <c>init</c>, and no public field that is not <c>readonly</c> or <c>const</c>.
/// </summary>
internal sealed class ExposesNoMutableState : ICustomRule
{
    public bool MeetsRule(TypeDefinition type) =>
        !type.Properties.Any(static property => property.SetMethod is { IsPublic: true } setter && !IsInit(setter)) &&
        !type.Fields.Any(static field => field is { IsPublic: true, IsInitOnly: false, IsLiteral: false, IsRuntimeSpecialName: false });

    // An init accessor returns void marked with the IsExternalInit modifier.
    private static bool IsInit(MethodDefinition setter) =>
        setter.ReturnType is RequiredModifierType { ModifierType.FullName: var modifier } &&
        modifier == typeof(IsExternalInit).FullName;
}
