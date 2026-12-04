using Microsoft.AspNetCore.Mvc;
using Nop.Core;
using Nop.Core.Domain.Customers;
using Nop.Core.Http;
using Nop.Services.Catalog;
using Nop.Services.Customers;
using Nop.Services.Orders;
using Nop.Web.Factories;
using Nop.Web.Framework.Mvc;
using Nop.Web.Framework.Mvc.Filters;

namespace Nop.Web.Controllers;

/// <summary>
/// Storefront downloadable products and user agreement. Selected by
/// CustomerStranglerSettings.UseNewDownloadableProductsController; default is still CustomerController.
/// </summary>
[AutoValidateAntiforgeryToken]
public partial class CustomerDownloadController : CustomerAccountControllerBase
{
    #region Fields

    protected readonly CustomerSettings _customerSettings;
    protected readonly ICustomerModelFactory _customerModelFactory;
    protected readonly IOrderService _orderService;
    protected readonly IProductService _productService;

    #endregion

    #region Ctor

    public CustomerDownloadController(CustomerSettings customerSettings,
        ICustomerModelFactory customerModelFactory,
        ICustomerService customerService,
        IOrderService orderService,
        IProductService productService,
        IWorkContext workContext) : base(customerService, workContext)
    {
        _customerSettings = customerSettings;
        _customerModelFactory = customerModelFactory;
        _orderService = orderService;
        _productService = productService;
    }

    #endregion

    #region Methods

    [CustomerSliceConstraint(CustomerSlice.DownloadableProducts, useNewController: true)]
    public virtual async Task<IActionResult> DownloadableProducts()
    {
        if (await RequireRegisteredCustomerAsync() is { } challenge)
            return challenge;

        if (_customerSettings.HideDownloadableProductsTab)
            return RedirectToRoute(NopRouteNames.General.CUSTOMER_INFO);

        var model = await _customerModelFactory.PrepareCustomerDownloadableProductsModelAsync();

        return View(model);
    }

    //ignore SEO friendly URLs checks
    [CheckLanguageSeoCode(ignore: true)]
    [CustomerSliceConstraint(CustomerSlice.DownloadableProducts, useNewController: true)]
    public virtual async Task<IActionResult> UserAgreement(Guid orderItemId)
    {
        var orderItem = await _orderService.GetOrderItemByGuidAsync(orderItemId);
        if (orderItem == null)
            return RedirectToRoute(NopRouteNames.General.HOMEPAGE);

        var product = await _productService.GetProductByIdAsync(orderItem.ProductId);

        if (product == null || !product.HasUserAgreement)
            return RedirectToRoute(NopRouteNames.General.HOMEPAGE);

        var model = await _customerModelFactory.PrepareUserAgreementModelAsync(orderItem, product);

        return View(model);
    }

    #endregion
}
