using Ticketing.ArchitectureTests.Rules;

namespace Ticketing.ArchitectureTests;

public sealed class MustTests
{
    [Fact]
    public void Domain_state_changes_only_through_domain_methods() =>
        Layers.TypesOf(Layers.Domain).Should()
            .MeetCustomRule(CodeRules.NoOutsideMutation)
            .ShouldPass("Domain types expose no public setter (init aside) and no mutable public field (Must 2).");

    [Fact]
    public void Handlers_take_a_cancellation_token_and_return_a_Result()
    {
        var handlers = Layers.TypesOf(Layers.Application).And().HaveNameEndingWith("Handler").GetTypes().ToList();

        handlers.ShouldNotBeEmpty();
        handlers
            .SelectMany(static handler => HandlerShape.BrokenBy(handler).Select(rule => $"{handler.FullName}: {rule.Description}"))
            .ShouldBeEmpty("Handlers follow: <UseCase>Handler with one public Handle method.");
    }
}
