using Nop.Core.Configuration;

namespace Nop.Core.Domain.Customers;

/// <summary>
/// Per-slice switch for the storefront CustomerController strangler. Each flag
/// selects the new controller for that named route; the default is legacy
/// (CustomerController). Settings are distributed through ISettingService cache,
/// so flipping a flag does not require restarting RouteProvider or the process.
/// </summary>
public partial class CustomerStranglerSettings : ISettings
{
    /// <summary>
    /// Gets or sets a value indicating whether Addresses named routes are served by CustomerAddressController
    /// </summary>
    public bool UseNewAddressesController { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether downloadable-product named routes are served by CustomerDownloadController
    /// </summary>
    public bool UseNewDownloadableProductsController { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether ChangePassword named routes are served by CustomerPasswordController
    /// </summary>
    public bool UseNewChangePasswordController { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether Avatar named routes are served by CustomerAvatarController
    /// </summary>
    public bool UseNewAvatarController { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether gift-card balance named routes are served by CustomerGiftCardController
    /// </summary>
    public bool UseNewGiftCardController { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether password-recovery named routes are served by CustomerPasswordRecoveryController
    /// </summary>
    public bool UseNewPasswordRecoveryController { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether GDPR named routes are served by CustomerGdprController
    /// </summary>
    public bool UseNewGdprController { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether MFA settings named routes are served by CustomerMultiFactorController
    /// </summary>
    public bool UseNewMultiFactorController { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether Register named routes are served by CustomerRegisterController
    /// </summary>
    public bool UseNewRegisterController { get; set; }
}
