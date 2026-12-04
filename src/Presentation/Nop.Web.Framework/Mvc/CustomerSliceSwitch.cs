using Nop.Core.Domain.Customers;

namespace Nop.Web.Framework.Mvc;

/// <summary>
/// Resolves which controller currently serves a customer-account slice.
/// Reads CustomerStranglerSettings so a setting change takes effect without recycling RouteProvider.
/// </summary>
public static class CustomerSliceSwitch
{
    /// <summary>
    /// Controller name of the legacy CustomerController
    /// </summary>
    public const string LegacyControllerName = "Customer";

    /// <summary>
    /// Gets the MVC controller name that currently serves <paramref name="slice"/>.
    /// </summary>
    public static string GetControllerName(CustomerSlice slice, CustomerStranglerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return slice switch
        {
            CustomerSlice.Addresses when settings.UseNewAddressesController => "CustomerAddress",
            CustomerSlice.DownloadableProducts when settings.UseNewDownloadableProductsController => "CustomerDownload",
            CustomerSlice.ChangePassword when settings.UseNewChangePasswordController => "CustomerPassword",
            CustomerSlice.Avatar when settings.UseNewAvatarController => "CustomerAvatar",
            CustomerSlice.GiftCard when settings.UseNewGiftCardController => "CustomerGiftCard",
            CustomerSlice.PasswordRecovery when settings.UseNewPasswordRecoveryController => "CustomerPasswordRecovery",
            CustomerSlice.Gdpr when settings.UseNewGdprController => "CustomerGdpr",
            CustomerSlice.MultiFactor when settings.UseNewMultiFactorController => "CustomerMultiFactor",
            CustomerSlice.Register when settings.UseNewRegisterController => "CustomerRegister",
            _ => LegacyControllerName
        };
    }

    /// <summary>
    /// Gets a value indicating whether <paramref name="slice"/> is served by its destination controller.
    /// </summary>
    public static bool IsNewController(CustomerSlice slice, CustomerStranglerSettings settings)
        => !string.Equals(GetControllerName(slice, settings), LegacyControllerName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets a value indicating whether this is the live ChangePassword page.
    /// Used by ValidatePasswordAttribute so expired-password users are not redirected in a loop.
    /// </summary>
    public static bool IsLiveChangePasswordAction(string controllerName, string actionName, CustomerStranglerSettings settings)
    {
        if (string.IsNullOrEmpty(controllerName) || string.IsNullOrEmpty(actionName))
            return false;

        return actionName.Equals("ChangePassword", StringComparison.InvariantCultureIgnoreCase)
               && controllerName.Equals(GetControllerName(CustomerSlice.ChangePassword, settings), StringComparison.InvariantCultureIgnoreCase);
    }

    /// <summary>
    /// Gets a value indicating whether this is the live MultiFactorAuthentication settings page.
    /// Used by ForceMultiFactorAuthenticationAttribute so forced-MFA users can reach the settings page.
    /// </summary>
    public static bool IsLiveMultiFactorSettingsAction(string controllerName, string actionName, CustomerStranglerSettings settings)
    {
        if (string.IsNullOrEmpty(controllerName) || string.IsNullOrEmpty(actionName))
            return false;

        return actionName.Equals("MultiFactorAuthentication", StringComparison.InvariantCultureIgnoreCase)
               && controllerName.Equals(GetControllerName(CustomerSlice.MultiFactor, settings), StringComparison.InvariantCultureIgnoreCase);
    }
}
