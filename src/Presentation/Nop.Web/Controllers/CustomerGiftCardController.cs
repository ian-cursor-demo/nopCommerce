using Microsoft.AspNetCore.Mvc;
using Nop.Core;
using Nop.Core.Domain.Customers;
using Nop.Core.Domain.Security;
using Nop.Core.Http;
using Nop.Services.Catalog;
using Nop.Services.Customers;
using Nop.Services.Directory;
using Nop.Services.Localization;
using Nop.Services.Orders;
using Nop.Web.Factories;
using Nop.Web.Framework.Controllers;
using Nop.Web.Framework.Mvc;
using Nop.Web.Framework.Mvc.Filters;
using Nop.Web.Models.Customer;

namespace Nop.Web.Controllers;

/// <summary>
/// Storefront gift-card balance. Selected by CustomerStranglerSettings.UseNewGiftCardController;
/// default is still CustomerController. Guests are allowed.
/// </summary>
[AutoValidateAntiforgeryToken]
public partial class CustomerGiftCardController : CustomerAccountControllerBase
{
    #region Fields

    protected readonly CaptchaSettings _captchaSettings;
    protected readonly CustomerSettings _customerSettings;
    protected readonly ICurrencyService _currencyService;
    protected readonly ICustomerModelFactory _customerModelFactory;
    protected readonly IGiftCardService _giftCardService;
    protected readonly ILocalizationService _localizationService;
    protected readonly IPriceFormatter _priceFormatter;

    #endregion

    #region Ctor

    public CustomerGiftCardController(CaptchaSettings captchaSettings,
        CustomerSettings customerSettings,
        ICurrencyService currencyService,
        ICustomerModelFactory customerModelFactory,
        ICustomerService customerService,
        IGiftCardService giftCardService,
        ILocalizationService localizationService,
        IPriceFormatter priceFormatter,
        IWorkContext workContext) : base(customerService, workContext)
    {
        _captchaSettings = captchaSettings;
        _customerSettings = customerSettings;
        _currencyService = currencyService;
        _customerModelFactory = customerModelFactory;
        _giftCardService = giftCardService;
        _localizationService = localizationService;
        _priceFormatter = priceFormatter;
    }

    #endregion

    #region Methods

    //available even when a store is closed
    [CheckAccessClosedStore(ignore: true)]
    [CustomerSliceConstraint(CustomerSlice.GiftCard, useNewController: true)]
    public virtual async Task<IActionResult> CheckGiftCardBalance()
    {
        if (!_customerSettings.AllowCustomersToCheckGiftCardBalance)
            return RedirectToRoute(NopRouteNames.General.CUSTOMER_INFO);

        var model = await _customerModelFactory.PrepareCheckGiftCardBalanceModelAsync();

        return View(model);
    }

    [HttpPost, ActionName("CheckGiftCardBalance")]
    [FormValueRequired("checkbalancegiftcard")]
    [ValidateCaptcha]
    [CustomerSliceConstraint(CustomerSlice.GiftCard, useNewController: true)]
    public virtual async Task<IActionResult> CheckBalance(CheckGiftCardBalanceModel model, bool captchaValid)
    {
        if (!_customerSettings.AllowCustomersToCheckGiftCardBalance)
            return RedirectToRoute(NopRouteNames.General.CUSTOMER_INFO);

        //validate CAPTCHA
        if (_captchaSettings.Enabled && _captchaSettings.ShowOnCheckGiftCardBalance && !captchaValid)
            ModelState.AddModelError("", await _localizationService.GetResourceAsync("Common.WrongCaptchaMessage"));

        if (ModelState.IsValid)
        {
            var giftCard = (await _giftCardService.GetAllGiftCardsAsync(giftCardCouponCode: model.GiftCardCode)).FirstOrDefault();
            if (giftCard != null && await _giftCardService.IsGiftCardValidAsync(giftCard))
            {
                var remainingAmount = await _currencyService.ConvertFromPrimaryStoreCurrencyAsync(await _giftCardService.GetGiftCardRemainingAmountAsync(giftCard), await _workContext.GetWorkingCurrencyAsync());
                model.Result = await _priceFormatter.FormatPriceAsync(remainingAmount, true, false);
            }
            else
                model.Message = await _localizationService.GetResourceAsync("CheckGiftCardBalance.GiftCardCouponCode.Invalid");
        }

        return View(model);
    }

    #endregion
}
