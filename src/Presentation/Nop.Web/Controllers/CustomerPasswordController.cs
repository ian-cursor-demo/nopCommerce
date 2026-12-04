using Microsoft.AspNetCore.Mvc;
using Nop.Core;
using Nop.Core.Domain.Customers;
using Nop.Core.Http;
using Nop.Services.Customers;
using Nop.Services.Localization;
using Nop.Services.Logging;
using Nop.Services.Messages;
using Nop.Web.Factories;
using Nop.Web.Framework.Mvc;
using Nop.Web.Framework.Mvc.Filters;
using Nop.Web.Models.Customer;

namespace Nop.Web.Controllers;

/// <summary>
/// Storefront change-password. Selected by CustomerStranglerSettings.UseNewChangePasswordController;
/// default is still CustomerController. ValidatePasswordAttribute exempts this controller when the slice is live.
/// </summary>
[AutoValidateAntiforgeryToken]
public partial class CustomerPasswordController : CustomerAccountControllerBase
{
    #region Fields

    protected readonly CustomerSettings _customerSettings;
    protected readonly ICustomerActivityService _customerActivityService;
    protected readonly ICustomerModelFactory _customerModelFactory;
    protected readonly ICustomerRegistrationService _customerRegistrationService;
    protected readonly ILocalizationService _localizationService;
    protected readonly INotificationService _notificationService;

    #endregion

    #region Ctor

    public CustomerPasswordController(CustomerSettings customerSettings,
        ICustomerActivityService customerActivityService,
        ICustomerModelFactory customerModelFactory,
        ICustomerRegistrationService customerRegistrationService,
        ICustomerService customerService,
        ILocalizationService localizationService,
        INotificationService notificationService,
        IWorkContext workContext) : base(customerService, workContext)
    {
        _customerSettings = customerSettings;
        _customerActivityService = customerActivityService;
        _customerModelFactory = customerModelFactory;
        _customerRegistrationService = customerRegistrationService;
        _localizationService = localizationService;
        _notificationService = notificationService;
    }

    #endregion

    #region Methods

    [CustomerSliceConstraint(CustomerSlice.ChangePassword, useNewController: true)]
    public virtual async Task<IActionResult> ChangePassword()
    {
        var customer = await _workContext.GetCurrentCustomerAsync();
        if (await RequireRegisteredCustomerAsync(customer) is { } challenge)
            return challenge;

        var model = await _customerModelFactory.PrepareChangePasswordModelAsync(customer);

        return View(model);
    }

    [HttpPost]
    [CustomerSliceConstraint(CustomerSlice.ChangePassword, useNewController: true)]
    public virtual async Task<IActionResult> ChangePassword(ChangePasswordModel model, string returnUrl)
    {
        var customer = await _workContext.GetCurrentCustomerAsync();
        if (await RequireRegisteredCustomerAsync(customer) is { } challenge)
            return challenge;

        if (ModelState.IsValid)
        {
            var changePasswordRequest = new ChangePasswordRequest(customer.Email,
                true, _customerSettings.DefaultPasswordFormat, model.NewPassword, model.OldPassword);
            var changePasswordResult = await _customerRegistrationService.ChangePasswordAsync(changePasswordRequest);
            if (changePasswordResult.Success)
            {
                _notificationService.SuccessNotification(await _localizationService.GetResourceAsync("Account.ChangePassword.Success"));

                await _customerActivityService.InsertActivityAsync(customer, "PublicStore.PasswordChanged", await
                    _localizationService.GetResourceAsync("ActivityLog.PublicStore.PasswordChanged"));

                //authenticate customer after changing password
                await _customerRegistrationService.SignInCustomerAsync(customer, null, true);

                if (string.IsNullOrEmpty(returnUrl))
                    return View(model);

                //prevent open redirection attack
                if (!Url.IsLocalUrl(returnUrl))
                    returnUrl = Url.RouteUrl(NopRouteNames.General.HOMEPAGE);

                return new RedirectResult(returnUrl);
            }

            //errors
            foreach (var error in changePasswordResult.Errors)
                ModelState.AddModelError("", error);
        }

        //If we got this far, something failed, redisplay form
        model = await _customerModelFactory.PrepareChangePasswordModelAsync(customer);

        return View(model);
    }

    #endregion
}
