using Mono.Cecil;
using NetArchTest.Rules;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>Passes a record class: the compiler gives every one a <c>&lt;Clone&gt;$</c> method for <c>with</c>.</summary>
internal sealed class IsARecord : ICustomRule
{
    public bool MeetsRule(TypeDefinition type) => type.Methods.Any(static method => method.Name == "<Clone>$");
}
