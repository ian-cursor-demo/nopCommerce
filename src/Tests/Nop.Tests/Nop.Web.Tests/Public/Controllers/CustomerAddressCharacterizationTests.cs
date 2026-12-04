using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Nop.Core;
using Nop.Core.Domain.Common;
using Nop.Core.Domain.Customers;
using Nop.Core.Http;
using Nop.Services.Common;
using Nop.Services.Customers;
using Nop.Web.Controllers;
using Nop.Web.Models.Common;
using Nop.Web.Models.Customer;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Public.Controllers;

/// <summary>
/// Characterization of the public Addresses action contract (HTTP in, IActionResult out).
/// Wave 0 runs these against legacy CustomerController. Wave 1 reuses them against CustomerAddressController.
/// </summary>
public abstract class CustomerAddressCharacterizationTests : WebTest
{
    protected abstract object CreateAddressController(IServiceProvider services);

    [Test]
    public async Task Addresses_RegisteredCustomer_ReturnsAddressListView()
    {
        using var fixture = CreateFixture();
        var result = await fixture.Actions.Addresses();

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model.Should().BeOfType<CustomerAddressListModel>().Subject;
        model.Addresses.Should().NotBeNull();
    }

    [Test]
    public async Task Addresses_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.Addresses();

        result.Should().BeOfType<ChallengeResult>();
    }

    [Test]
    public async Task AddressAddGet_RegisteredCustomer_ReturnsEditView()
    {
        using var fixture = CreateFixture();
        var result = await fixture.Actions.AddressAdd();

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model.Should().BeOfType<CustomerAddressEditModel>().Subject;
        model.Address.Should().NotBeNull();
        model.Address.Id.Should().Be(0);
    }

    [Test]
    public async Task AddressAddGet_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.AddressAdd();

        result.Should().BeOfType<ChallengeResult>();
    }

    [Test]
    public async Task AddressAddPost_ValidModel_InsertsAddressAndRedirectsToList()
    {
        using var fixture = CreateFixture();
        var email = $"addr-add-{Guid.NewGuid():N}@example.com";
        var model = CreateAddressModel(email);

        var result = await fixture.Actions.AddressAdd(model, EmptyForm());

        var redirect = result.Should().BeOfType<RedirectToRouteResult>().Subject;
        redirect.RouteName.Should().Be(NopRouteNames.General.CUSTOMER_ADDRESSES);

        var customer = await fixture.WorkContext.GetCurrentCustomerAsync();
        var stored = (await fixture.CustomerService.GetAddressesByCustomerIdAsync(customer.Id))
            .FirstOrDefault(a => a.Email == email);
        stored.Should().NotBeNull();
        stored.FirstName.Should().Be("Liam");
        stored.LastName.Should().Be("Morrissy");
        stored.Address1.Should().Be("123 Main St");
    }

    [Test]
    public async Task AddressAddPost_InvalidModel_RedisplaysForm()
    {
        using var fixture = CreateFixture();
        fixture.Controller.ModelState.AddModelError("Address.FirstName", "required");
        var model = CreateAddressModel($"addr-invalid-{Guid.NewGuid():N}@example.com");

        var result = await fixture.Actions.AddressAdd(model, EmptyForm());

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<CustomerAddressEditModel>();
    }

    [Test]
    public async Task AddressAddPost_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.AddressAdd(CreateAddressModel("guest@example.com"), EmptyForm());

        result.Should().BeOfType<ChallengeResult>();
    }

    [Test]
    public async Task AddressEditGet_OwnAddress_ReturnsPopulatedView()
    {
        using var fixture = CreateFixture();
        var address = await fixture.InsertAddressForCurrentCustomerAsync("edit-get@example.com");

        var result = await fixture.Actions.AddressEdit(address.Id);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model.Should().BeOfType<CustomerAddressEditModel>().Subject;
        model.Address.Id.Should().Be(address.Id);
        model.Address.Email.Should().Be("edit-get@example.com");
    }

    [Test]
    public async Task AddressEditGet_MissingOrForeignAddress_RedirectsToList()
    {
        using var fixture = CreateFixture();
        var foreign = await fixture.InsertAddressForOtherCustomerAsync();

        var missing = await fixture.Actions.AddressEdit(int.MaxValue);
        missing.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.General.CUSTOMER_ADDRESSES);

        var other = await fixture.Actions.AddressEdit(foreign.Id);
        other.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.General.CUSTOMER_ADDRESSES);
    }

    [Test]
    public async Task AddressEditGet_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.AddressEdit(1);

        result.Should().BeOfType<ChallengeResult>();
    }

    [Test]
    public async Task AddressEditPost_OwnAddress_UpdatesAndRedirectsToList()
    {
        using var fixture = CreateFixture();
        var address = await fixture.InsertAddressForCurrentCustomerAsync("edit-before@example.com");
        var model = CreateAddressModel("edit-after@example.com");
        model.Address.Id = address.Id;
        model.Address.FirstName = "Avery";

        var result = await fixture.Actions.AddressEdit(model, EmptyForm());

        var redirect = result.Should().BeOfType<RedirectToRouteResult>().Subject;
        redirect.RouteName.Should().Be(NopRouteNames.General.CUSTOMER_ADDRESSES);

        var customer = await fixture.WorkContext.GetCurrentCustomerAsync();
        var stored = await fixture.CustomerService.GetCustomerAddressAsync(customer.Id, address.Id);
        stored.Should().NotBeNull();
        stored.Email.Should().Be("edit-after@example.com");
        stored.FirstName.Should().Be("Avery");
    }

    [Test]
    public async Task AddressEditPost_MissingAddress_RedirectsToListWithoutUpdate()
    {
        using var fixture = CreateFixture();
        var model = CreateAddressModel("missing@example.com");
        model.Address.Id = int.MaxValue;

        var result = await fixture.Actions.AddressEdit(model, EmptyForm());

        result.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.General.CUSTOMER_ADDRESSES);
    }

    [Test]
    public async Task AddressDelete_OwnAddress_DeletesAndReturnsJsonRedirect()
    {
        using var fixture = CreateFixture();
        var address = await fixture.InsertAddressForCurrentCustomerAsync("delete-me@example.com");
        var customer = await fixture.WorkContext.GetCurrentCustomerAsync();

        var result = await fixture.Actions.AddressDelete(address.Id);

        var redirect = GetJsonRedirect(result);
        redirect.Should().NotBeNull("AddressDelete must return JSON { redirect } for the AJAX list page");

        var stored = await fixture.CustomerService.GetCustomerAddressAsync(customer.Id, address.Id);
        stored.Should().BeNull();
    }

    [Test]
    public async Task AddressDelete_MissingAddress_StillReturnsJsonRedirect()
    {
        using var fixture = CreateFixture();

        var result = await fixture.Actions.AddressDelete(int.MaxValue);

        GetJsonRedirect(result).Should().NotBeNull();
    }

    [Test]
    public async Task AddressDelete_ForeignAddress_DoesNotDeleteAndReturnsJsonRedirect()
    {
        using var fixture = CreateFixture();
        var foreign = await fixture.InsertAddressForOtherCustomerAsync();

        var result = await fixture.Actions.AddressDelete(foreign.Id);

        GetJsonRedirect(result).Should().NotBeNull();
        (await fixture.AddressService.GetAddressByIdAsync(foreign.Id)).Should().NotBeNull();
    }

    [Test]
    public async Task AddressDelete_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.AddressDelete(1);

        result.Should().BeOfType<ChallengeResult>();
    }

    #region Utilities

    protected Fixture CreateFixture()
    {
        var scope = ServiceProvider.CreateScope();
        var services = scope.ServiceProvider;
        var controller = (Controller)CreateAddressController(services);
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
                ActionName = "Addresses"
            }
        };

        return new Fixture(scope, controller, Wrap(controller));
    }

    protected abstract ICustomerAddressActions Wrap(Controller controller);

    protected static CustomerAddressEditModel CreateAddressModel(string email)
    {
        return new CustomerAddressEditModel
        {
            Address = new AddressModel
            {
                FirstName = "Liam",
                LastName = "Morrissy",
                Email = email,
                CountryId = 1,
                City = "New York",
                Address1 = "123 Main St",
                ZipPostalCode = "10001",
                PhoneNumber = "5551234567"
            }
        };
    }

    protected static FormCollection EmptyForm()
        => new(new Dictionary<string, StringValues>());

    protected static string GetJsonRedirect(IActionResult result)
    {
        var json = result.Should().BeOfType<JsonResult>().Subject;
        json.Value.Should().NotBeNull();
        var redirect = json.Value.GetType().GetProperty("redirect")?.GetValue(json.Value);
        redirect.Should().NotBeNull("AddressDelete JSON contract is { redirect }");
        return redirect as string;
    }

    protected sealed class Fixture : IDisposable
    {
        private readonly IServiceScope _scope;

        public Fixture(IServiceScope scope, Controller controller, ICustomerAddressActions actions)
        {
            _scope = scope;
            Controller = controller;
            Actions = actions;
            WorkContext = scope.ServiceProvider.GetRequiredService<IWorkContext>();
            CustomerService = scope.ServiceProvider.GetRequiredService<ICustomerService>();
            AddressService = scope.ServiceProvider.GetRequiredService<IAddressService>();
        }

        public Controller Controller { get; }
        public ICustomerAddressActions Actions { get; }
        public IWorkContext WorkContext { get; }
        public ICustomerService CustomerService { get; }
        public IAddressService AddressService { get; }

        public async Task SetGuestAsync()
        {
            var guest = await CustomerService.InsertGuestCustomerAsync();
            await WorkContext.SetCurrentCustomerAsync(guest);
        }

        public async Task<Address> InsertAddressForCurrentCustomerAsync(string email)
        {
            var customer = await WorkContext.GetCurrentCustomerAsync();
            var address = new Address
            {
                FirstName = "Liam",
                LastName = "Morrissy",
                Email = email,
                Address1 = "1 Characterization Way",
                City = "New York",
                ZipPostalCode = "10001",
                PhoneNumber = "5550001111",
                CreatedOnUtc = DateTime.UtcNow
            };
            await AddressService.InsertAddressAsync(address);
            await CustomerService.InsertCustomerAddressAsync(customer, address);
            return address;
        }

        public async Task<Address> InsertAddressForOtherCustomerAsync()
        {
            var other = await CustomerService.InsertGuestCustomerAsync();
            var address = new Address
            {
                FirstName = "Other",
                LastName = "Person",
                Email = $"other-{Guid.NewGuid():N}@example.com",
                CreatedOnUtc = DateTime.UtcNow
            };
            await AddressService.InsertAddressAsync(address);
            await CustomerService.InsertCustomerAddressAsync(other, address);
            return address;
        }

        public void Dispose() => _scope.Dispose();
    }

    public interface ICustomerAddressActions
    {
        Task<IActionResult> Addresses();
        Task<IActionResult> AddressDelete(int addressId);
        Task<IActionResult> AddressAdd();
        Task<IActionResult> AddressAdd(CustomerAddressEditModel model, IFormCollection form);
        Task<IActionResult> AddressEdit(int addressId);
        Task<IActionResult> AddressEdit(CustomerAddressEditModel model, IFormCollection form);
    }

    #endregion
}

[TestFixture]
public class CustomerControllerAddressCharacterizationTests : CustomerAddressCharacterizationTests
{
    protected override object CreateAddressController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerController>(services);

    protected override ICustomerAddressActions Wrap(Controller controller)
        => new CustomerControllerActions((CustomerController)controller);

    private sealed class CustomerControllerActions : ICustomerAddressActions
    {
        private readonly CustomerController _controller;

        public CustomerControllerActions(CustomerController controller)
        {
            _controller = controller;
        }

        public Task<IActionResult> Addresses() => _controller.Addresses();
        public Task<IActionResult> AddressDelete(int addressId) => _controller.AddressDelete(addressId);
        public Task<IActionResult> AddressAdd() => _controller.AddressAdd();
        public Task<IActionResult> AddressAdd(CustomerAddressEditModel model, IFormCollection form) => _controller.AddressAdd(model, form);
        public Task<IActionResult> AddressEdit(int addressId) => _controller.AddressEdit(addressId);
        public Task<IActionResult> AddressEdit(CustomerAddressEditModel model, IFormCollection form) => _controller.AddressEdit(model, form);
    }
}

[TestFixture]
public class CustomerAddressControllerCharacterizationTests : CustomerAddressCharacterizationTests
{
    protected override object CreateAddressController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerAddressController>(services);

    protected override ICustomerAddressActions Wrap(Controller controller)
        => new CustomerAddressControllerActions((CustomerAddressController)controller);

    private sealed class CustomerAddressControllerActions : ICustomerAddressActions
    {
        private readonly CustomerAddressController _controller;

        public CustomerAddressControllerActions(CustomerAddressController controller)
        {
            _controller = controller;
        }

        public Task<IActionResult> Addresses() => _controller.Addresses();
        public Task<IActionResult> AddressDelete(int addressId) => _controller.AddressDelete(addressId);
        public Task<IActionResult> AddressAdd() => _controller.AddressAdd();
        public Task<IActionResult> AddressAdd(CustomerAddressEditModel model, IFormCollection form) => _controller.AddressAdd(model, form);
        public Task<IActionResult> AddressEdit(int addressId) => _controller.AddressEdit(addressId);
        public Task<IActionResult> AddressEdit(CustomerAddressEditModel model, IFormCollection form) => _controller.AddressEdit(model, form);
    }
}
