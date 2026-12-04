namespace Nop.Web.Framework.Mvc;

/// <summary>
/// Storefront customer-account slice that can be served by CustomerController or a destination controller.
/// </summary>
public enum CustomerSlice
{
    /// <summary>
    /// My account / Addresses
    /// </summary>
    Addresses,

    /// <summary>
    /// Downloadable products
    /// </summary>
    DownloadableProducts,

    /// <summary>
    /// Change password
    /// </summary>
    ChangePassword,

    /// <summary>
    /// Avatar
    /// </summary>
    Avatar,

    /// <summary>
    /// Check gift card balance
    /// </summary>
    GiftCard,

    /// <summary>
    /// Password recovery
    /// </summary>
    PasswordRecovery,

    /// <summary>
    /// GDPR tools
    /// </summary>
    Gdpr,

    /// <summary>
    /// Multi-factor authentication settings
    /// </summary>
    MultiFactor,

    /// <summary>
    /// Registration
    /// </summary>
    Register
}
