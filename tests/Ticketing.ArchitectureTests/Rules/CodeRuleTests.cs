using NetArchTest.Rules;
using Ticketing.ArchitectureTests.Offenders.AsyncVoid;
using Ticketing.ArchitectureTests.Offenders.Blocking;
using Ticketing.ArchitectureTests.Offenders.MutableState;
using Ticketing.ArchitectureTests.Offenders.Records;
using Ticketing.ArchitectureTests.Offenders.Sealing;
using Ticketing.ArchitectureTests.Offenders.WallClock;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>Each IL rule finds every deliberate offender in <c>Offenders</c> and nothing else.</summary>
public sealed class CodeRuleTests
{
    [Fact]
    public void Wall_clock_rule_finds_every_way_of_reading_the_clock() =>
        FailingTypes(CodeRules.NoWallClock).ShouldBe(
            Names(
                typeof(ReadsDateTimeUtcNow),
                typeof(ReadsDateTimeOffsetNow),
                typeof(TimesWithAStopwatch),
                typeof(ReadsTheClockInALambda),
                typeof(ReadsTheClockAfterAwait)),
            ignoreOrder: true);

    [Fact]
    public void Blocking_wait_rule_finds_Result_and_Wait_but_not_await() =>
        FailingTypes(CodeRules.NoBlockingWaits).ShouldBe(
            Names(
                typeof(ReadsTaskResult),
                typeof(ReadsValueTaskResult),
                typeof(WaitsOnATask),
                typeof(WaitsOnAllTasks),
                typeof(BlocksInsideAnAsyncMethod)),
            ignoreOrder: true);

    [Fact]
    public void Async_void_rule_finds_methods_and_lambdas() =>
        FailingTypes(CodeRules.NoAsyncVoid).ShouldBe(
            Names(typeof(HasAnAsyncVoidMethod), typeof(HasAnAsyncVoidLambda)),
            ignoreOrder: true);

    [Fact]
    public void Sealing_rule_finds_unsealed_classes_and_records_that_nothing_derives_from() =>
        FailingTypes(CodeRules.SealedByDefault).ShouldBe(
            Names(typeof(LeftUnsealed), typeof(RecordLeftUnsealed)),
            ignoreOrder: true);

    [Fact]
    public void Mutation_rule_finds_public_setters_and_fields_but_allows_init() =>
        FailingTypes(CodeRules.NoOutsideMutation).ShouldBe(
            Names(typeof(HasAPublicSetter), typeof(HasAPublicField)),
            ignoreOrder: true);

    [Fact]
    public void Record_rule_finds_classes_but_passes_records() =>
        Types.InAssembly(typeof(CodeRuleTests).Assembly)
            .That().ResideInNamespace("Ticketing.ArchitectureTests.Offenders.Records")
            .Should().MeetCustomRule(CodeRules.Record)
            .GetResult().FailingTypeNames.ShouldBe(Names(typeof(ClassCommand)));

    private static IEnumerable<string> FailingTypes(ICustomRule rule) =>
        Types.InAssembly(typeof(CodeRuleTests).Assembly)
            .That().ResideInNamespace("Ticketing.ArchitectureTests.Offenders")
            .Should().MeetCustomRule(rule)
            .GetResult().FailingTypeNames ?? [];

    private static IEnumerable<string> Names(params Type[] types) => types.Select(static type => type.FullName!);
}
