using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Nop.Core;
using Nop.Core.Domain.Customers;
using Nop.Core.Http;
using Nop.Services.Common;
using Nop.Services.Customers;
using Nop.Web.Controllers;
using Nop.Web.Models.Customer;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Public.Controllers;

/// <summary>
/// Characterization of Avatar GET/upload/remove, including jpeg/gif-only and size cap.
/// </summary>
public abstract class CustomerAvatarCharacterizationTests : WebTest
{
    // 1x1 jpeg
    private static readonly byte[] JpegBytes =
    [
        0xFF, 0xD8, 0xFF, 0xDB, 0x00, 0x43, 0x00, 0x08, 0x06, 0x06, 0x07, 0x06, 0x05, 0x08, 0x07, 0x07,
        0x07, 0x09, 0x09, 0x08, 0x0A, 0x0C, 0x14, 0x0D, 0x0C, 0x0B, 0x0B, 0x0C, 0x19, 0x12, 0x13, 0x0F,
        0x14, 0x1D, 0x1A, 0x1F, 0x1E, 0x1D, 0x1A, 0x1C, 0x1C, 0x20, 0x24, 0x2E, 0x27, 0x20, 0x22, 0x2C,
        0x23, 0x1C, 0x1C, 0x28, 0x37, 0x29, 0x2C, 0x30, 0x31, 0x34, 0x34, 0x34, 0x1F, 0x27, 0x39, 0x3D,
        0x38, 0x32, 0x3C, 0x2E, 0x33, 0x34, 0x32, 0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x01, 0x00, 0x01,
        0x01, 0x01, 0x11, 0x00, 0xFF, 0xC4, 0x00, 0x14, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0xFF, 0xC4, 0x00, 0x14, 0x10, 0x01,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00, 0x37, 0xFF, 0xD9
    ];

    protected abstract object CreateAvatarController(IServiceProvider services);

    [Test]
    public async Task AvatarGet_Disabled_RedirectsToInfo()
    {
        using var fixture = CreateFixture();
        fixture.Settings().AllowCustomersToUploadAvatars = false;

        var result = await fixture.Actions.Avatar();

        result.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.General.CUSTOMER_INFO);
    }

    [Test]
    public async Task AvatarGet_Enabled_ReturnsView()
    {
        using var fixture = CreateFixture();
        fixture.EnableAvatars();

        var result = await fixture.Actions.Avatar();

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<CustomerAvatarModel>();
    }

    [Test]
    public async Task AvatarGet_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        fixture.EnableAvatars();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.Avatar();

        result.Should().BeOfType<ChallengeResult>();
    }

    [Test]
    public async Task UploadAvatar_RejectsNonJpegGif()
    {
        using var fixture = CreateFixture();
        fixture.EnableAvatars();
        var png = FormFile("x.png", "image/png", [0x89, 0x50, 0x4E, 0x47]);

        var result = await fixture.Actions.UploadAvatar(new CustomerAvatarModel(), png);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<CustomerAvatarModel>();
        fixture.Controller.ModelState.IsValid.Should().BeFalse();
        var customer = await fixture.WorkContext.GetCurrentCustomerAsync();
        (await fixture.GenericAttributes.GetAttributeAsync<int>(customer, NopCustomerDefaults.AvatarPictureIdAttribute))
            .Should().Be(0);
    }

    [Test]
    public async Task UploadAvatar_RejectsOversizeFile()
    {
        using var fixture = CreateFixture();
        fixture.EnableAvatars();
        fixture.Settings().AvatarMaximumSizeBytes = 4;
        var jpeg = FormFile("big.jpg", "image/jpeg", JpegBytes);

        var result = await fixture.Actions.UploadAvatar(new CustomerAvatarModel(), jpeg);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.Model.Should().BeOfType<CustomerAvatarModel>();
        fixture.Controller.ModelState.IsValid.Should().BeFalse();
    }

    [Test]
    public async Task UploadAvatar_Jpeg_SetsAvatarUrl()
    {
        using var fixture = CreateFixture();
        fixture.EnableAvatars();
        var jpeg = FormFile("ok.jpg", "image/jpeg", JpegBytes);

        var result = await fixture.Actions.UploadAvatar(new CustomerAvatarModel(), jpeg);

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model.Should().BeOfType<CustomerAvatarModel>().Subject;
        model.AvatarUrl.Should().NotBeNullOrEmpty();
        var customer = await fixture.WorkContext.GetCurrentCustomerAsync();
        (await fixture.GenericAttributes.GetAttributeAsync<int>(customer, NopCustomerDefaults.AvatarPictureIdAttribute))
            .Should().BeGreaterThan(0);
    }

    [Test]
    public async Task RemoveAvatar_ClearsPictureAndRedirects()
    {
        using var fixture = CreateFixture();
        fixture.EnableAvatars();
        await fixture.Actions.UploadAvatar(new CustomerAvatarModel(), FormFile("ok.jpg", "image/jpeg", JpegBytes));

        var result = await fixture.Actions.RemoveAvatar(new CustomerAvatarModel());

        result.Should().BeOfType<RedirectToRouteResult>()
            .Which.RouteName.Should().Be(NopRouteNames.Standard.CUSTOMER_AVATAR);
        var customer = await fixture.WorkContext.GetCurrentCustomerAsync();
        (await fixture.GenericAttributes.GetAttributeAsync<int>(customer, NopCustomerDefaults.AvatarPictureIdAttribute))
            .Should().Be(0);
    }

    [Test]
    public async Task UploadAvatar_Guest_ReturnsChallenge()
    {
        using var fixture = CreateFixture();
        fixture.EnableAvatars();
        await fixture.SetGuestAsync();

        var result = await fixture.Actions.UploadAvatar(new CustomerAvatarModel(), FormFile("ok.jpg", "image/jpeg", JpegBytes));

        result.Should().BeOfType<ChallengeResult>();
    }

    #region Utilities

    protected Fixture CreateFixture()
    {
        var scope = ServiceProvider.CreateScope();
        var services = scope.ServiceProvider;
        var controller = (Controller)CreateAvatarController(services);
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
                ActionName = "Avatar"
            }
        };
        controller.Url = new NopTestUrlHelper(controller.ControllerContext);
        var fixture = new Fixture(scope, controller, Wrap(controller));
        fixture.UseUniqueCustomerAsync().GetAwaiter().GetResult();
        return fixture;
    }

    protected abstract ICustomerAvatarActions Wrap(Controller controller);

    protected static IFormFile FormFile(string name, string contentType, byte[] bytes)
    {
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "uploadedFile", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    protected sealed class Fixture : IDisposable
    {
        private readonly IServiceScope _scope;

        public Fixture(IServiceScope scope, Controller controller, ICustomerAvatarActions actions)
        {
            _scope = scope;
            Controller = controller;
            Actions = actions;
            WorkContext = scope.ServiceProvider.GetRequiredService<IWorkContext>();
            CustomerService = scope.ServiceProvider.GetRequiredService<ICustomerService>();
            GenericAttributes = scope.ServiceProvider.GetRequiredService<IGenericAttributeService>();
        }

        public Controller Controller { get; }
        public ICustomerAvatarActions Actions { get; }
        public IWorkContext WorkContext { get; }
        public ICustomerService CustomerService { get; }
        public IGenericAttributeService GenericAttributes { get; }

        public CustomerSettings Settings()
        {
            var field = Controller.GetType().GetField("_customerSettings",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return (CustomerSettings)field.GetValue(Controller);
        }

        public void EnableAvatars()
        {
            var settings = Settings();
            settings.AllowCustomersToUploadAvatars = true;
            settings.AvatarMaximumSizeBytes = 20000;
        }

        public async Task UseUniqueCustomerAsync()
        {
            var email = $"w3-av-{Guid.NewGuid():N}@example.com";
            var customer = new Customer
            {
                Username = email,
                Email = email,
                Active = true
            };
            await CustomerService.InsertCustomerAsync(customer);
            var registeredRole = await CustomerService.GetCustomerRoleBySystemNameAsync(NopCustomerDefaults.RegisteredRoleName);
            await CustomerService.AddCustomerRoleMappingAsync(new CustomerCustomerRoleMapping
            {
                CustomerId = customer.Id,
                CustomerRoleId = registeredRole.Id
            });
            await WorkContext.SetCurrentCustomerAsync(customer);
        }

        public async Task SetGuestAsync()
        {
            var guest = await CustomerService.InsertGuestCustomerAsync();
            await WorkContext.SetCurrentCustomerAsync(guest);
        }

        public void Dispose() => _scope.Dispose();
    }

    public interface ICustomerAvatarActions
    {
        Task<IActionResult> Avatar();
        Task<IActionResult> UploadAvatar(CustomerAvatarModel model, IFormFile uploadedFile);
        Task<IActionResult> RemoveAvatar(CustomerAvatarModel model);
    }

    #endregion
}

[TestFixture]
public class CustomerControllerAvatarCharacterizationTests : CustomerAvatarCharacterizationTests
{
    protected override object CreateAvatarController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerController>(services);

    protected override ICustomerAvatarActions Wrap(Controller controller)
        => new CustomerControllerActions((CustomerController)controller);

    private sealed class CustomerControllerActions : ICustomerAvatarActions
    {
        private readonly CustomerController _controller;
        public CustomerControllerActions(CustomerController controller) => _controller = controller;
        public Task<IActionResult> Avatar() => _controller.Avatar();
        public Task<IActionResult> UploadAvatar(CustomerAvatarModel model, IFormFile uploadedFile)
            => _controller.UploadAvatar(model, uploadedFile);
        public Task<IActionResult> RemoveAvatar(CustomerAvatarModel model) => _controller.RemoveAvatar(model);
    }
}

[TestFixture]
public class CustomerAvatarControllerCharacterizationTests : CustomerAvatarCharacterizationTests
{
    protected override object CreateAvatarController(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<CustomerAvatarController>(services);

    protected override ICustomerAvatarActions Wrap(Controller controller)
        => new CustomerAvatarControllerActions((CustomerAvatarController)controller);

    private sealed class CustomerAvatarControllerActions : ICustomerAvatarActions
    {
        private readonly CustomerAvatarController _controller;
        public CustomerAvatarControllerActions(CustomerAvatarController controller) => _controller = controller;
        public Task<IActionResult> Avatar() => _controller.Avatar();
        public Task<IActionResult> UploadAvatar(CustomerAvatarModel model, IFormFile uploadedFile)
            => _controller.UploadAvatar(model, uploadedFile);
        public Task<IActionResult> RemoveAvatar(CustomerAvatarModel model) => _controller.RemoveAvatar(model);
    }
}
