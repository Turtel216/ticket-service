using Ticketing.Domain.Bookings;
using static Ticketing.Domain.Tests.TestData;

namespace Ticketing.Domain.Tests.Bookings;

/// <summary>Payment guards that Booking never lets a caller reach.</summary>
public sealed class PaymentTests
{
    [Fact]
    public void Refunding_a_payment_that_never_succeeded_throws()
    {
        var payment = Payment.Start(Guid.CreateVersion7(Now), Eur(4500), Now);

        Should.Throw<InvalidOperationException>(() => payment.Refund(Now));
        payment.Status.ShouldBe(PaymentStatus.Pending);
    }
}
