using NetArchTest.Rules;
using RuleResult = NetArchTest.Rules.TestResult;

namespace Ticketing.ArchitectureTests;

internal static class RuleAssertions
{
    /// <summary>
    /// Guards a rule over a narrowed set of types against passing because the set came up empty, as it
    /// would after a namespace or naming convention changed under it.
    /// </summary>
    public static PredicateList ThatExist(this PredicateList types)
    {
        types.GetTypes().ShouldNotBeEmpty("The rule selects no types, so it would pass without checking anything.");
        return types;
    }

    /// <summary>Fails with every offending type listed, not only the first.</summary>
    public static void ShouldPass(this ConditionList rule, string because) =>
        rule.GetResult().ShouldPass(because);

    public static void ShouldPass(this RuleResult result, string because) =>
        result.IsSuccessful.ShouldBeTrue(
            $"{because}{Environment.NewLine}Offending types:{Environment.NewLine}  " +
            string.Join($"{Environment.NewLine}  ", result.FailingTypeNames ?? []));
}
