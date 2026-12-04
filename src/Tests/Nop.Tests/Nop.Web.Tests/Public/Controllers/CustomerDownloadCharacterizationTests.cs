using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nop.Core;
using Nop.Core.Domain.Catalog;
using Nop.Core.Domain.Customers;
using Nop.Core.Domain.Orders;
using Nop.Core.Http;
using Nop.Services.Catalog;
using Nop.Services.Customers;
using Nop.Services.Orders;
using Nop.Web.Controllers;
using Nop.Web.Models.Customer;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Public.Controllers;

/// <summary>
/// Characterization of DownloadableProducts + UserAgreement. UserAgreement is guest-reachable.
/// </summary>
public abstract class CustomerDownloadCharacterizationTests : WebTest
{
    protected abstract object CreateDownloadController(IServiceProvider services);

    [Test]
    public async Task DownloadableProducts_RegisteredCustomer_ReturnsView()
    {
        using var fixture = CreateFixture();
        var result = await fixture.Actions.DownloadableProducts();

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<CustomerDownloadableProductsModel>();
    }

    [Test]
    public async Task DownloadableProducts_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.DownloadableProducts();

        result.Should().BeOfType<ChallengeResult>();
    }

    [Test]
    public async Task DownloadableProducts_HiddenTab_RedirectsToInfo()
    {
        using var fixture = CreateFixture();
        var settings = fixture.ControllerSettings();
        var original = settings.HideDownloadableProductsTab;
        settings.HideDownloadableProductsTab = true;
        try
        {
            var result = await fixture.Actions.DownloadableProducts();
            result.Should().BeOfType<RedirectToRouteResult>()
                .Which.RouteName.Should().Be(NopRouteNames.General.CUSTOMER_INFO);
        }
        finally
        {
            settings.HideDownloadableProductsTab = original;
        }
    }

    [Test]
    public async Task UserAgreement_MissingOrderItem_RedirectsHome()
    {
        using var fixture = CreateFixture();
        var result = await fixture.Actions.UserAgreement(Guid.NewGuid());

        result.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.General.HOMEPAGE);
    }

    [Test]
    public async Task UserAgreement_Guest_IsNotChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.UserAgreement(Guid.NewGuid());

        result.Should().NotBeOfType<ChallengeResult>();
        result.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.General.HOMEPAGE);
    }

    [Test]
    public async Task UserAgreement_ProductWithoutAgreement_RedirectsHome()
    {
        using var fixture = CreateFixture();
        var item = await fixture.InsertOrderItemAsync(hasUserAgreement: false);

        var result = await fixture.Actions.UserAgreement(item.OrderItemGuid);

        result.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.General.HOMEPAGE);
    }

    [Test]
    public async Task UserAgreement_ProductWithAgreement_ReturnsView()
    {
        using var fixture = CreateFixture();
        var item = await fixture.InsertOrderItemAsync(hasUserAgreement: true);

        var result = await fixture.Actions.UserAgreement(item.OrderItemGuid);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model.Should().BeOfType<UserAgreementModel>().Subject;
        model.OrderItemGuid.Should().Be(item.OrderItemGuid);
        model.UserAgreementText.Should().Be("Wave 2 user agreement");
    }

    #region Utilities

    protected Fixture CreateFixture()
    {
        var scope = ServiceProvider.CreateScope();
        var services = scope.ServiceProvider;
        var controller = (Controller)CreateDownloadController(services);
        var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext
                          ?? new DefaultHttpContext();
        httpContext.RequestServices = services;
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext,
            RouteData = new RouteData(),
            ActionDescriptor = new ControllerActionDescriptor
            {
                ControllerName = controller.GetType().Name.Replace("Controller", string.Empty),
                ActionName = "DownloadableProducts"
            }
        };
        controller.Url = new NopTestUrlHelper(controller.ControllerContext);

        return new Fixture(scope, controller, Wrap(controller));
    }

    protected abstract ICustomerDownloadActions Wrap(Controller controller);

    protected sealed class Fixture : IDisposable
    {
        private readonly IServiceScope _scope;

        public Fixture(IServiceScope scope, Controller controller, ICustomerDownloadActions actions)
        {
            _scope = scope;
            Controller = controller;
            Actions = actions;
            WorkContext = scope.ServiceProvider.GetRequiredService<IWorkContext>();
            CustomerService = scope.ServiceProvider.GetRequiredService<ICustomerService>();
            CustomerSettings = scope.ServiceProvider.GetRequiredService<CustomerSettings>();
            OrderService = scope.ServiceProvider.GetRequiredService<IOrderService>();
            ProductService = scope.ServiceProvider.GetRequiredService<IProductService>();
        }

        public Controller Controller { get; }
        public ICustomerDownloadActions Actions { get; }
        public IWorkContext WorkContext { get; }
        public ICustomerService CustomerService { get; }
        public CustomerSettings CustomerSettings { get; }
        public IOrderService OrderService { get; }
        public IProductService ProductService { get; }

        public CustomerSettings ControllerSettings()
        {
            var field = Controller.GetType().GetField("_customerSettings",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            field.Should().NotBeNull();
            return (CustomerSettings)field.GetValue(Controller);
        }

        public async Task SetGuestAsync()
        {
            var guest = await CustomerService.InsertGuestCustomerAsync();
            await WorkContext.SetCurrentCustomerAsync(guest);
        }

        public async Task<OrderItem> InsertOrderItemAsync(bool hasUserAgreement)
        {
            var product = new Product
            {
                Name = $"Wave2 download {Guid.NewGuid():N}",
                ShortDescription = "short",
                FullDescription = "full",
                ProductType = ProductType.SimpleProduct,
                VisibleIndividually = true,
                Published = true,
                HasUserAgreement = hasUserAgreement,
                UserAgreementText = hasUserAgreement ? "Wave 2 user agreement" : null,
                CreatedOnUtc = DateTime.UtcNow,
                UpdatedOnUtc = DateTime.UtcNow
            };
            await ProductService.InsertProductAsync(product);

            var customer = await WorkContext.GetCurrentCustomerAsync();
            var order = new Order
            {
                OrderGuid = Guid.NewGuid(),
                CustomOrderNumber = string.Empty,
                CustomerId = customer.Id,
                BillingAddressId = 1,
                CreatedOnUtc = DateTime.UtcNow
            };
            await OrderService.InsertOrderAsync(order);

            var item = new OrderItem
            {
                OrderItemGuid = Guid.NewGuid(),
                OrderId = order.Id,
                ProductId = product.Id,
                Quantity = 1
            };
            await OrderService.InsertOrderItemAsync(item);
            return item;
        }

        public void Dispose() => _scope.Dispose();
    }

    public interface ICustomerDownloadActions
    {
        Task<IActionResult> DownloadableProducts();
        Task<IActionResult> UserAgreement(Guid orderItemId);
    }

    #endregion
}

[TestFixture]
public class CustomerControllerDownloadCharacterizationTests : CustomerDownloadCharacterizationTests
{
    protected override object CreateDownloadController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerController>(services);

    protected override ICustomerDownloadActions Wrap(Controller controller)
        => new CustomerControllerActions((CustomerController)controller);

    private sealed class CustomerControllerActions : ICustomerDownloadActions
    {
        private readonly CustomerController _controller;
        public CustomerControllerActions(CustomerController controller) => _controller = controller;
        public Task<IActionResult> DownloadableProducts() => _controller.DownloadableProducts();
        public Task<IActionResult> UserAgreement(Guid orderItemId) => _controller.UserAgreement(orderItemId);
    }
}

[TestFixture]
public class CustomerDownloadControllerCharacterizationTests : CustomerDownloadCharacterizationTests
{
    protected override object CreateDownloadController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerDownloadController>(services);

    protected override ICustomerDownloadActions Wrap(Controller controller)
        => new CustomerDownloadControllerActions((CustomerDownloadController)controller);

    private sealed class CustomerDownloadControllerActions : ICustomerDownloadActions
    {
        private readonly CustomerDownloadController _controller;
        public CustomerDownloadControllerActions(CustomerDownloadController controller) => _controller = controller;
        public Task<IActionResult> DownloadableProducts() => _controller.DownloadableProducts();
        public Task<IActionResult> UserAgreement(Guid orderItemId) => _controller.UserAgreement(orderItemId);
    }
}
