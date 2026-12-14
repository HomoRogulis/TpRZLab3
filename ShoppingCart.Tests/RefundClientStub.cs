using System.Linq.Expressions;
using System.Net.Http;
using Moq;
using Stripe;

namespace ShoppingCart.Tests;

// RefundService reads the default client. No real credentials or network calls are used.
internal sealed class RefundClientStub : IDisposable
{
    private readonly IStripeClient _previous = StripeConfiguration.StripeClient;
    public Mock<IStripeClient> Client { get; } = new(MockBehavior.Strict);

    public RefundClientStub()
    {
        Client.SetupGet(c => c.ApiBase).Returns("https://stripe.invalid");
        StripeConfiguration.StripeClient = Client.Object;
    }

    public static Expression<Func<IStripeClient, Task<Refund>>> ExpectedRefund =>
        client => client.RequestAsync<Refund>(
            HttpMethod.Post, "/v1/refunds",
            It.Is<RefundCreateOptions>(o =>
                o.PaymentIntent == "payment_42" &&
                o.Reason == RefundReasons.RequestedByCustomer),
            It.IsAny<RequestOptions>(), It.IsAny<CancellationToken>());

    public void Dispose() => StripeConfiguration.StripeClient = _previous;
}
