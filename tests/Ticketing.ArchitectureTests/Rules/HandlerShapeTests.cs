using Ticketing.ArchitectureTests.Offenders.Handlers.Misfiled;
using Ticketing.ArchitectureTests.Offenders.Handlers.NoToken;
using Ticketing.ArchitectureTests.Offenders.Handlers.Throws;
using Ticketing.ArchitectureTests.Offenders.Handlers.TwoDoors;
using Ticketing.ArchitectureTests.Offenders.Handlers.WellShaped;

namespace Ticketing.ArchitectureTests.Rules;

/// <summary>Each handler rule finds its deliberate offender in <c>Offenders/Handlers</c> and passes the rest.</summary>
public sealed class HandlerShapeTests
{
    [Fact]
    public void A_well_shaped_handler_breaks_no_rule() =>
        HandlerShape.BrokenBy(typeof(WellShapedHandler)).ShouldBeEmpty();

    [Fact]
    public void A_handler_named_after_another_folder_is_found() =>
        HandlerShape.BrokenBy(typeof(SomewhereElseHandler)).ShouldBe([HandlerShape.NamedAfterItsFolder]);

    [Fact]
    public void A_second_public_method_is_found() =>
        HandlerShape.BrokenBy(typeof(TwoDoorsHandler)).ShouldBe([HandlerShape.HasOnlyHandle]);

    [Fact]
    public void A_Handle_without_a_cancellation_token_is_found() =>
        HandlerShape.BrokenBy(typeof(NoTokenHandler)).ShouldBe([HandlerShape.TakesItsRequestAndAToken]);

    [Fact]
    public void A_Handle_that_returns_no_Result_is_found() =>
        HandlerShape.BrokenBy(typeof(ThrowsHandler)).ShouldBe([HandlerShape.ReturnsAResult]);
}
