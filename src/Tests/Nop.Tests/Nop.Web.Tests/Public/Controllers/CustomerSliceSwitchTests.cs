using AwesomeAssertions;
using Nop.Core.Domain.Customers;
using Nop.Services.Configuration;
using Nop.Web.Framework.Mvc;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Public.Controllers;

[TestFixture]
public class CustomerSliceSwitchTests : BaseNopTest
{
    [Test]
    public void DefaultsToLegacyControllerForEverySlice()
    {
        var settings = new CustomerStranglerSettings();

        foreach (var slice in Enum.GetValues<CustomerSlice>())
        {
            CustomerSliceSwitch.GetControllerName(slice, settings).Should().Be(CustomerSliceSwitch.LegacyControllerName, slice.ToString());
            CustomerSliceSwitch.IsNewController(slice, settings).Should().BeFalse(slice.ToString());
        }
    }

    [Test]
    public async Task SettingServiceLoadsAllFlagsFalseByDefault()
    {
        var loaded = await GetService<ISettingService>().LoadSettingAsync<CustomerStranglerSettings>();

        loaded.UseNewAddressesController.Should().BeFalse();
        loaded.UseNewDownloadableProductsController.Should().BeFalse();
        loaded.UseNewChangePasswordController.Should().BeFalse();
        loaded.UseNewAvatarController.Should().BeFalse();
        loaded.UseNewGiftCardController.Should().BeFalse();
        loaded.UseNewPasswordRecoveryController.Should().BeFalse();
        loaded.UseNewGdprController.Should().BeFalse();
        loaded.UseNewMultiFactorController.Should().BeFalse();
        loaded.UseNewRegisterController.Should().BeFalse();
    }

    [Test]
    public void AddressesSwitchSelectsCustomerAddressControllerWhenEnabled()
    {
        var settings = new CustomerStranglerSettings { UseNewAddressesController = true };

        CustomerSliceSwitch.GetControllerName(CustomerSlice.Addresses, settings).Should().Be("CustomerAddress");
        CustomerSliceSwitch.IsNewController(CustomerSlice.Addresses, settings).Should().BeTrue();
        CustomerSliceSwitch.GetControllerName(CustomerSlice.ChangePassword, settings).Should().Be(CustomerSliceSwitch.LegacyControllerName);
    }

    [Test]
    public void DownloadableAndPasswordSwitchesSelectDestinationControllers()
    {
        var settings = new CustomerStranglerSettings
        {
            UseNewDownloadableProductsController = true,
            UseNewChangePasswordController = true
        };

        CustomerSliceSwitch.GetControllerName(CustomerSlice.DownloadableProducts, settings).Should().Be("CustomerDownload");
        CustomerSliceSwitch.GetControllerName(CustomerSlice.ChangePassword, settings).Should().Be("CustomerPassword");
        CustomerSliceSwitch.GetControllerName(CustomerSlice.Addresses, settings).Should().Be(CustomerSliceSwitch.LegacyControllerName);
    }

    [Test]
    public void AvatarAndGiftCardSwitchesSelectDestinationControllers()
    {
        var settings = new CustomerStranglerSettings
        {
            UseNewAvatarController = true,
            UseNewGiftCardController = true
        };

        CustomerSliceSwitch.GetControllerName(CustomerSlice.Avatar, settings).Should().Be("CustomerAvatar");
        CustomerSliceSwitch.GetControllerName(CustomerSlice.GiftCard, settings).Should().Be("CustomerGiftCard");
        CustomerSliceSwitch.GetControllerName(CustomerSlice.ChangePassword, settings).Should().Be(CustomerSliceSwitch.LegacyControllerName);
    }

    [Test]
    public void ChangePasswordFilterExemptsOnlyTheLiveController()
    {
        var legacy = new CustomerStranglerSettings();
        CustomerSliceSwitch.IsLiveChangePasswordAction("Customer", "ChangePassword", legacy).Should().BeTrue();
        CustomerSliceSwitch.IsLiveChangePasswordAction("CustomerPassword", "ChangePassword", legacy).Should().BeFalse();

        var switched = new CustomerStranglerSettings { UseNewChangePasswordController = true };
        CustomerSliceSwitch.IsLiveChangePasswordAction("Customer", "ChangePassword", switched).Should().BeFalse(
            "leaving the exception on Customer after the slice moves would infinite-redirect");
        CustomerSliceSwitch.IsLiveChangePasswordAction("CustomerPassword", "ChangePassword", switched).Should().BeTrue();
        CustomerSliceSwitch.IsLiveChangePasswordAction("CustomerPassword", "Info", switched).Should().BeFalse();
    }

    [Test]
    public void MultiFactorFilterExemptsOnlyTheLiveController()
    {
        var legacy = new CustomerStranglerSettings();
        CustomerSliceSwitch.IsLiveMultiFactorSettingsAction("Customer", "MultiFactorAuthentication", legacy).Should().BeTrue();
        CustomerSliceSwitch.IsLiveMultiFactorSettingsAction("CustomerMultiFactor", "MultiFactorAuthentication", legacy).Should().BeFalse();

        var switched = new CustomerStranglerSettings { UseNewMultiFactorController = true };
        CustomerSliceSwitch.IsLiveMultiFactorSettingsAction("Customer", "MultiFactorAuthentication", switched).Should().BeFalse(
            "leaving the exception on Customer after the slice moves would infinite-redirect");
        CustomerSliceSwitch.IsLiveMultiFactorSettingsAction("CustomerMultiFactor", "MultiFactorAuthentication", switched).Should().BeTrue();
    }
}
