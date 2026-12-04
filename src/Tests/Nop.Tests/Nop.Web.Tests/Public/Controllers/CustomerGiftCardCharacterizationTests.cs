using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nop.Core;
using Nop.Core.Domain.Customers;
using Nop.Core.Domain.Orders;
using Nop.Core.Http;
using Nop.Services.Customers;
using Nop.Services.Orders;
using Nop.Web.Controllers;
using Nop.Web.Models.Customer;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Public.Controllers;

/// <summary>
/// Characterization of CheckGiftCardBalance. Guests are allowed. Asserts remaining amount, not only HTTP 200.
/// </summary>
public abstract class CustomerGiftCardCharacterizationTests : WebTest
{
    protected abstract object CreateGiftCardController(IServiceProvider services);

    [Test]
    public async Task CheckGiftCardBalanceGet_Disabled_RedirectsToInfo()
    {
        using var fixture = CreateFixture();
        fixture.Settings().AllowCustomersToCheckGiftCardBalance = false;

        var result = await fixture.Actions.CheckGiftCardBalance();

        result.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.General.CUSTOMER_INFO);
    }

    [Test]
    public async Task CheckGiftCardBalanceGet_Enabled_ReturnsView()
    {
        using var fixture = CreateFixture();
        fixture.Settings().AllowCustomersToCheckGiftCardBalance = true;

        var result = await fixture.Actions.CheckGiftCardBalance();

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<CheckGiftCardBalanceModel>();
    }

    [Test]
    public async Task CheckGiftCardBalanceGet_Guest_IsNotChallenge()
    {
        using var fixture = CreateFixture();
        fixture.Settings().AllowCustomersToCheckGiftCardBalance = true;
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.CheckGiftCardBalance();

        result.Should().NotBeOfType<ChallengeResult>();
        result.Should().BeOfType<ViewResult>();
    }

    [Test]
    public async Task CheckBalance_InvalidCode_SetsMessage()
    {
        using var fixture = CreateFixture();
        fixture.Settings().AllowCustomersToCheckGiftCardBalance = true;

        var result = await fixture.Actions.CheckBalance(new CheckGiftCardBalanceModel { GiftCardCode = "NO-SUCH-CARD" }, captchaValid: true);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model.Should().BeOfType<CheckGiftCardBalanceModel>().Subject;
        model.Result.Should().BeNullOrEmpty();
        model.Message.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task CheckBalance_ValidCode_SetsFormattedRemainingAmount()
    {
        using var fixture = CreateFixture();
        fixture.Settings().AllowCustomersToCheckGiftCardBalance = true;
        var code = $"W3-{Guid.NewGuid():N}"[..20];
        await fixture.InsertActivatedGiftCardAsync(code, 100m);

        var result = await fixture.Actions.CheckBalance(new CheckGiftCardBalanceModel { GiftCardCode = code }, captchaValid: true);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model.Should().BeOfType<CheckGiftCardBalanceModel>().Subject;
        model.Message.Should().BeNullOrEmpty();
        model.Result.Should().NotBeNullOrEmpty();
        model.Result.Should().Contain("100");
    }

    [Test]
    public async Task CheckBalance_InactiveCard_SetsInvalidMessage()
    {
        using var fixture = CreateFixture();
        fixture.Settings().AllowCustomersToCheckGiftCardBalance = true;
        var code = $"W3I-{Guid.NewGuid():N}"[..20];
        await fixture.InsertActivatedGiftCardAsync(code, 50m, activated: false);

        var result = await fixture.Actions.CheckBalance(new CheckGiftCardBalanceModel { GiftCardCode = code }, captchaValid: true);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model.Should().BeOfType<CheckGiftCardBalanceModel>().Subject;
        model.Result.Should().BeNullOrEmpty();
        model.Message.Should().NotBeNullOrEmpty();
    }

    #region Utilities

    protected Fixture CreateFixture()
    {
        var scope = ServiceProvider.CreateScope();
        var services = scope.ServiceProvider;
        var controller = (Controller)CreateGiftCardController(services);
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
                ActionName = "CheckGiftCardBalance"
            }
        };
        controller.Url = new NopTestUrlHelper(controller.ControllerContext);
        return new Fixture(scope, controller, Wrap(controller));
    }

    protected abstract ICustomerGiftCardActions Wrap(Controller controller);

    protected sealed class Fixture : IDisposable
    {
        private readonly IServiceScope _scope;

        public Fixture(IServiceScope scope, Controller controller, ICustomerGiftCardActions actions)
        {
            _scope = scope;
            Controller = controller;
            Actions = actions;
            WorkContext = scope.ServiceProvider.GetRequiredService<IWorkContext>();
            CustomerService = scope.ServiceProvider.GetRequiredService<ICustomerService>();
            GiftCardService = scope.ServiceProvider.GetRequiredService<IGiftCardService>();
        }

        public Controller Controller { get; }
        public ICustomerGiftCardActions Actions { get; }
        public IWorkContext WorkContext { get; }
        public ICustomerService CustomerService { get; }
        public IGiftCardService GiftCardService { get; }

        public CustomerSettings Settings()
        {
            var field = Controller.GetType().GetField("_customerSettings",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return (CustomerSettings)field.GetValue(Controller);
        }

        public async Task SetGuestAsync()
        {
            var guest = await CustomerService.InsertGuestCustomerAsync();
            await WorkContext.SetCurrentCustomerAsync(guest);
        }

        public async Task InsertActivatedGiftCardAsync(string code, decimal amount, bool activated = true)
        {
            await GiftCardService.InsertGiftCardAsync(new GiftCard
            {
                GiftCardCouponCode = code,
                Amount = amount,
                IsGiftCardActivated = activated,
                CreatedOnUtc = DateTime.UtcNow
            });
        }

        public void Dispose() => _scope.Dispose();
    }

    public interface ICustomerGiftCardActions
    {
        Task<IActionResult> CheckGiftCardBalance();
        Task<IActionResult> CheckBalance(CheckGiftCardBalanceModel model, bool captchaValid);
    }

    #endregion
}

[TestFixture]
public class CustomerControllerGiftCardCharacterizationTests : CustomerGiftCardCharacterizationTests
{
    protected override object CreateGiftCardController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerController>(services);

    protected override ICustomerGiftCardActions Wrap(Controller controller)
        => new CustomerControllerActions((CustomerController)controller);

    private sealed class CustomerControllerActions : ICustomerGiftCardActions
    {
        private readonly CustomerController _controller;
        public CustomerControllerActions(CustomerController controller) => _controller = controller;
        public Task<IActionResult> CheckGiftCardBalance() => _controller.CheckGiftCardBalance();
        public Task<IActionResult> CheckBalance(CheckGiftCardBalanceModel model, bool captchaValid)
            => _controller.CheckBalance(model, captchaValid);
    }
}

[TestFixture]
public class CustomerGiftCardControllerCharacterizationTests : CustomerGiftCardCharacterizationTests
{
    protected override object CreateGiftCardController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerGiftCardController>(services);

    protected override ICustomerGiftCardActions Wrap(Controller controller)
        => new CustomerGiftCardControllerActions((CustomerGiftCardController)controller);

    private sealed class CustomerGiftCardControllerActions : ICustomerGiftCardActions
    {
        private readonly CustomerGiftCardController _controller;
        public CustomerGiftCardControllerActions(CustomerGiftCardController controller) => _controller = controller;
        public Task<IActionResult> CheckGiftCardBalance() => _controller.CheckGiftCardBalance();
        public Task<IActionResult> CheckBalance(CheckGiftCardBalanceModel model, bool captchaValid)
            => _controller.CheckBalance(model, captchaValid);
    }
}
