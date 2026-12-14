using System.Linq.Expressions;
using Moq;
using ShoppingCart.DataAccess.Repositories;
using ShoppingCart.DataAccess.ViewModels;
using ShoppingCart.Models;
using ShoppingCart.Utility;
using ShoppingCart.Web.Areas.Admin.Controllers;
using Xunit;

namespace ShoppingCart.Tests;

// The Stripe client is a process-wide setting, so the tests that replace it run alone.
[CollectionDefinition("Orders", DisableParallelization = true)]
public class OrderCollection { }

[Collection("Orders")]
public class OrderControllerTests
{
    private readonly Mock<IOrderHeaderRepository> _headers = new();
    private readonly Mock<IOrderDetailRepository> _details = new();
    private readonly Mock<IUnitOfWork> _unit = new();
    private readonly OrderController _controller;

    public OrderControllerTests()
    {
        _unit.SetupGet(u => u.OrderHeader).Returns(_headers.Object);
        _unit.SetupGet(u => u.OrderDetail).Returns(_details.Object);
        _controller = new OrderController(_unit.Object);
    }

    [Fact]
    public void OrderDetails_MixedOrders_ReturnsOnlyRequestedItems()
    {
        var header = new OrderHeader { Id = 42, OrderTotal = 280 };
        GivenOrders(new OrderHeader { Id = 12 }, header);
        GivenItems(
            new OrderDetail { Id = 1, OrderHeaderId = 42, Count = 2, Price = 90 },
            new OrderDetail { Id = 2, OrderHeaderId = 12, Count = 1, Price = 50 },
            new OrderDetail { Id = 3, OrderHeaderId = 42, Count = 1, Price = 100 });

        var result = _controller.OrderDetails(42);

        Assert.Same(header, result.OrderHeader);
        Assert.Equal(new[] { 1, 3 }, result.OrderDetails.Select(row => row.Id));
        _headers.Verify(r => r.GetT(It.IsAny<Expression<Func<OrderHeader, bool>>>(),
            "ApplicationUser"), Times.Once);
        _details.Verify(r => r.GetAll("Product"), Times.Once);
        _unit.Verify(u => u.Save(), Times.Never);
    }

    [Fact]
    public void OrderDetails_NoMatchingItems_KeepsHeader()
    {
        var header = new OrderHeader { Id = 42 };
        GivenOrders(header);
        GivenItems(new OrderDetail { Id = 2, OrderHeaderId = 12 });

        var result = _controller.OrderDetails(42);

        Assert.Same(header, result.OrderHeader);
        Assert.Empty(result.OrderDetails);
    }

    [Fact]
    public void OrderDetails_UnknownId_ReturnsNoOrder()
    {
        GivenOrders(new OrderHeader { Id = 12 });
        GivenItems(new OrderDetail { Id = 2, OrderHeaderId = 12 });

        var result = _controller.OrderDetails(99);

        Assert.Null(result.OrderHeader);
        Assert.Empty(result.OrderDetails);
        _unit.Verify(u => u.Save(), Times.Never);
    }

    [Fact]
    public void SetToInProcess_ExistingOrder_ChangesOnlyOrderStatus()
    {
        _controller.SetToInProcess(Model(42));

        _headers.Verify(r => r.UpdateStatus(42, OrderStatus.StatusInProcess, null), Times.Once);
        _headers.VerifyNoOtherCalls();
        _unit.Verify(u => u.Save(), Times.Once);
    }

    [Fact]
    public void SetToShipped_ExistingOrder_UpdatesStoredHeader()
    {
        var header = new OrderHeader
        {
            Id = 42, OrderTotal = 280, PaymentStatus = PaymentStatus.StatusApproved,
            OrderStatus = OrderStatus.StatusInProcess
        };
        GivenOrders(new OrderHeader { Id = 12 }, header);
        var model = Model(42);
        model.OrderHeader.Carrier = "Nova Poshta";
        model.OrderHeader.TrackingNumber = "TTN-4207";

        var before = DateTime.Now;
        _controller.SetToShipped(model);
        var after = DateTime.Now;

        Assert.Equal("Nova Poshta", header.Carrier);
        Assert.Equal("TTN-4207", header.TrackingNumber);
        Assert.Equal(OrderStatus.StatusShipped, header.OrderStatus);
        Assert.InRange(header.DateOfShipping, before, after);
        Assert.Equal(280, header.OrderTotal);
        Assert.Equal(PaymentStatus.StatusApproved, header.PaymentStatus);
        _headers.Verify(r => r.Update(header), Times.Once);
        _unit.Verify(u => u.Save(), Times.Once);
    }

    // Characterization tests record the current failure mode for a missing header.
    [Fact]
    public void SetToShipped_UnknownId_ThrowsBeforeSaving()
    {
        GivenOrders(new OrderHeader { Id = 12 });

        Assert.Throws<NullReferenceException>(() => _controller.SetToShipped(Model(99)));

        _headers.Verify(r => r.Update(It.IsAny<OrderHeader>()), Times.Never);
        _unit.Verify(u => u.Save(), Times.Never);
    }

    [Theory]
    [InlineData(PaymentStatus.StatusPending)]
    [InlineData(PaymentStatus.StatusRejected)]
    public void SetToCancelOrder_Unpaid_CancelsWithoutRefund(string payment)
    {
        GivenOrders(new OrderHeader { Id = 42, PaymentStatus = payment });
        using var stripe = new RefundClientStub();

        _controller.SetToCancelOrder(Model(42));

        stripe.Client.VerifyNoOtherCalls();
        VerifyCancellation();
    }

    [Fact]
    public void SetToCancelOrder_Approved_RefundsStoredPayment()
    {
        GivenOrders(new OrderHeader { Id = 12 }, PaidOrder());
        using var stripe = new RefundClientStub();
        stripe.Client.Setup(RefundClientStub.ExpectedRefund)
            .ReturnsAsync(new Stripe.Refund { Id = "refund_42" });
        var model = Model(42);
        model.OrderHeader.PaymentIntentId = "different_input";

        _controller.SetToCancelOrder(model);

        stripe.Client.Verify(RefundClientStub.ExpectedRefund, Times.Once);
        stripe.Client.VerifyGet(c => c.ApiBase, Times.AtLeastOnce);
        stripe.Client.VerifyNoOtherCalls();
        VerifyCancellation();
    }

    [Fact]
    public void SetToCancelOrder_RefundFails_DoesNotCancel()
    {
        GivenOrders(PaidOrder());
        using var stripe = new RefundClientStub();
        var failure = new Stripe.StripeException("Refund failed");
        stripe.Client.Setup(RefundClientStub.ExpectedRefund).ThrowsAsync(failure);

        var error = Assert.Throws<Stripe.StripeException>(
            () => _controller.SetToCancelOrder(Model(42)));

        Assert.Same(failure, error);
        stripe.Client.Verify(RefundClientStub.ExpectedRefund, Times.Once);
        VerifyNoCancellation();
    }

    [Fact]
    public void SetToCancelOrder_UnknownId_ThrowsBeforeSaving()
    {
        GivenOrders(PaidOrder());
        using var stripe = new RefundClientStub();

        Assert.Throws<NullReferenceException>(() => _controller.SetToCancelOrder(Model(99)));

        stripe.Client.VerifyNoOtherCalls();
        VerifyNoCancellation();
    }

    private static OrderVM Model(int id) => new() { OrderHeader = new OrderHeader { Id = id } };

    private static OrderHeader PaidOrder() => new()
    {
        Id = 42, PaymentStatus = PaymentStatus.StatusApproved, PaymentIntentId = "payment_42"
    };

    private void GivenOrders(params OrderHeader[] rows)
    {
        _headers.Setup(r => r.GetT(It.IsAny<Expression<Func<OrderHeader, bool>>>(), It.IsAny<string?>()))
            .Returns((Expression<Func<OrderHeader, bool>> filter, string? _) =>
                rows.FirstOrDefault(filter.Compile())!);
    }

    private void GivenItems(params OrderDetail[] rows) =>
        _details.Setup(r => r.GetAll("Product")).Returns(rows);

    private void VerifyCancellation()
    {
        _headers.Verify(r => r.UpdateStatus(42, OrderStatus.StatusCancelled, null), Times.Once);
        _headers.Verify(r => r.UpdateStatus(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Once);
        _unit.Verify(u => u.Save(), Times.Once);
    }

    private void VerifyNoCancellation()
    {
        _headers.Verify(r => r.UpdateStatus(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
        _unit.Verify(u => u.Save(), Times.Never);
    }
}
