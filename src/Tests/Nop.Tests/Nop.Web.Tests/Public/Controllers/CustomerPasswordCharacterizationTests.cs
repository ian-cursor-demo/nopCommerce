using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nop.Core;
using Nop.Core.Domain.Customers;
using Nop.Core.Http;
using Nop.Services.Customers;
using Nop.Web.Controllers;
using Nop.Web.Models.Customer;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Public.Controllers;

/// <summary>
/// Characterization of ChangePassword GET/POST, including the local returnUrl check.
/// </summary>
public abstract class CustomerPasswordCharacterizationTests : WebTest
{
    protected abstract object CreatePasswordController(IServiceProvider services);

    [Test]
    public async Task ChangePasswordGet_RegisteredCustomer_ReturnsView()
    {
        using var fixture = CreateFixture();
        var result = await fixture.Actions.ChangePassword();

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<ChangePasswordModel>();
    }

    [Test]
    public async Task ChangePasswordGet_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.ChangePassword();

        result.Should().BeOfType<ChallengeResult>();
    }

    [Test]
    public async Task ChangePasswordPost_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.ChangePassword(ValidModel("old", "new"), "/customer/info");

        result.Should().BeOfType<ChallengeResult>();
    }

    [Test]
    public async Task ChangePasswordPost_WrongOldPassword_RedisplaysForm()
    {
        using var fixture = CreateFixture();
        await fixture.UseCustomerWithPasswordAsync("correct-old");

        var result = await fixture.Actions.ChangePassword(ValidModel("wrong-old", "Wave2New!x"), null);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<ChangePasswordModel>();
        fixture.Controller.ModelState.IsValid.Should().BeFalse();
    }

    [Test]
    public async Task ChangePasswordPost_Success_EmptyReturnUrl_ReturnsView()
    {
        using var fixture = CreateFixture();
        await fixture.UseCustomerWithPasswordAsync("Wave2Old!");

        var result = await fixture.Actions.ChangePassword(ValidModel("Wave2Old!", "Wave2New!x"), null);

        result.Should().BeOfType<ViewResult>();
    }

    [Test]
    public async Task ChangePasswordPost_Success_LocalReturnUrl_RedirectsThere()
    {
        using var fixture = CreateFixture();
        await fixture.UseCustomerWithPasswordAsync("Wave2Old!");

        var result = await fixture.Actions.ChangePassword(ValidModel("Wave2Old!", "Wave2New!x"), "/customer/info");

        var redirect = result.Should().BeOfType<RedirectResult>().Subject;
        redirect.Url.Should().Be("/customer/info");
    }

    [Test]
    public async Task ChangePasswordPost_Success_NonLocalReturnUrl_DoesNotRedirectOffSite()
    {
        using var fixture = CreateFixture();
        await fixture.UseCustomerWithPasswordAsync("Wave2Old!");

        var result = await fixture.Actions.ChangePassword(ValidModel("Wave2Old!", "Wave2New!x"), "https://evil.example/phish");

        var redirect = result.Should().BeOfType<RedirectResult>().Subject;
        redirect.Url.Should().NotContain("evil.example");
    }

    #region Utilities

    protected Fixture CreateFixture()
    {
        var scope = ServiceProvider.CreateScope();
        var services = scope.ServiceProvider;
        var controller = (Controller)CreatePasswordController(services);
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
                ActionName = "ChangePassword"
            }
        };
        controller.Url = new HomepageUrlHelper(controller.ControllerContext);

        return new Fixture(scope, controller, Wrap(controller));
    }

    protected abstract ICustomerPasswordActions Wrap(Controller controller);

    private sealed class HomepageUrlHelper : NopTestUrlHelper
    {
        public HomepageUrlHelper(ActionContext actionContext) : base(actionContext)
        {
        }

        public override string RouteUrl(UrlRouteContext routeContext) => "/";
    }

    protected static ChangePasswordModel ValidModel(string oldPassword, string newPassword)
        => new()
        {
            OldPassword = oldPassword,
            NewPassword = newPassword,
            ConfirmNewPassword = newPassword
        };

    protected sealed class Fixture : IDisposable
    {
        private readonly IServiceScope _scope;

        public Fixture(IServiceScope scope, Controller controller, ICustomerPasswordActions actions)
        {
            _scope = scope;
            Controller = controller;
            Actions = actions;
            WorkContext = scope.ServiceProvider.GetRequiredService<IWorkContext>();
            CustomerService = scope.ServiceProvider.GetRequiredService<ICustomerService>();
        }

        public Controller Controller { get; }
        public ICustomerPasswordActions Actions { get; }
        public IWorkContext WorkContext { get; }
        public ICustomerService CustomerService { get; }

        public async Task SetGuestAsync()
        {
            var guest = await CustomerService.InsertGuestCustomerAsync();
            await WorkContext.SetCurrentCustomerAsync(guest);
        }

        public async Task UseCustomerWithPasswordAsync(string password)
        {
            var email = $"w2-pw-{Guid.NewGuid():N}@example.com";
            var customer = new Customer
            {
                Username = email,
                Email = email,
                Active = true
            };
            await CustomerService.InsertCustomerAsync(customer);
            await CustomerService.InsertCustomerPasswordAsync(new CustomerPassword
            {
                CustomerId = customer.Id,
                PasswordFormat = PasswordFormat.Clear,
                Password = password,
                CreatedOnUtc = DateTime.UtcNow
            });
            var registeredRole = await CustomerService.GetCustomerRoleBySystemNameAsync(NopCustomerDefaults.RegisteredRoleName);
            await CustomerService.AddCustomerRoleMappingAsync(new CustomerCustomerRoleMapping
            {
                CustomerId = customer.Id,
                CustomerRoleId = registeredRole.Id
            });
            await WorkContext.SetCurrentCustomerAsync(customer);
        }

        public void Dispose() => _scope.Dispose();
    }

    public interface ICustomerPasswordActions
    {
        Task<IActionResult> ChangePassword();
        Task<IActionResult> ChangePassword(ChangePasswordModel model, string returnUrl);
    }

    #endregion
}

[TestFixture]
public class CustomerControllerPasswordCharacterizationTests : CustomerPasswordCharacterizationTests
{
    protected override object CreatePasswordController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerController>(services);

    protected override ICustomerPasswordActions Wrap(Controller controller)
        => new CustomerControllerActions((CustomerController)controller);

    private sealed class CustomerControllerActions : ICustomerPasswordActions
    {
        private readonly CustomerController _controller;
        public CustomerControllerActions(CustomerController controller) => _controller = controller;
        public Task<IActionResult> ChangePassword() => _controller.ChangePassword();
        public Task<IActionResult> ChangePassword(ChangePasswordModel model, string returnUrl)
            => _controller.ChangePassword(model, returnUrl);
    }
}

[TestFixture]
public class CustomerPasswordControllerCharacterizationTests : CustomerPasswordCharacterizationTests
{
    protected override object CreatePasswordController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerPasswordController>(services);

    protected override ICustomerPasswordActions Wrap(Controller controller)
        => new CustomerPasswordControllerActions((CustomerPasswordController)controller);

    private sealed class CustomerPasswordControllerActions : ICustomerPasswordActions
    {
        private readonly CustomerPasswordController _controller;
        public CustomerPasswordControllerActions(CustomerPasswordController controller) => _controller = controller;
        public Task<IActionResult> ChangePassword() => _controller.ChangePassword();
        public Task<IActionResult> ChangePassword(ChangePasswordModel model, string returnUrl)
            => _controller.ChangePassword(model, returnUrl);
    }
}
