using Microsoft.AspNetCore.Mvc;
using Nop.Core;
using Nop.Core.Domain.Customers;
using Nop.Core.Domain.Media;
using Nop.Core.Http;
using Nop.Services.Common;
using Nop.Services.Customers;
using Nop.Services.Localization;
using Nop.Services.Media;
using Nop.Web.Factories;
using Nop.Web.Framework.Controllers;
using Nop.Web.Framework.Mvc;
using Nop.Web.Framework.Mvc.Filters;
using Nop.Web.Models.Customer;

namespace Nop.Web.Controllers;

/// <summary>
/// Storefront customer avatar. Selected by CustomerStranglerSettings.UseNewAvatarController;
/// default is still CustomerController.
/// </summary>
[AutoValidateAntiforgeryToken]
public partial class CustomerAvatarController : CustomerAccountControllerBase
{
    #region Fields

    protected readonly CustomerSettings _customerSettings;
    protected readonly ICustomerModelFactory _customerModelFactory;
    protected readonly IDownloadService _downloadService;
    protected readonly IGenericAttributeService _genericAttributeService;
    protected readonly ILocalizationService _localizationService;
    protected readonly IPictureService _pictureService;
    protected readonly MediaSettings _mediaSettings;

    #endregion

    #region Ctor

    public CustomerAvatarController(CustomerSettings customerSettings,
        ICustomerModelFactory customerModelFactory,
        ICustomerService customerService,
        IDownloadService downloadService,
        IGenericAttributeService genericAttributeService,
        ILocalizationService localizationService,
        IPictureService pictureService,
        IWorkContext workContext,
        MediaSettings mediaSettings) : base(customerService, workContext)
    {
        _customerSettings = customerSettings;
        _customerModelFactory = customerModelFactory;
        _downloadService = downloadService;
        _genericAttributeService = genericAttributeService;
        _localizationService = localizationService;
        _pictureService = pictureService;
        _mediaSettings = mediaSettings;
    }

    #endregion

    #region Methods

    [CustomerSliceConstraint(CustomerSlice.Avatar, useNewController: true)]
    public virtual async Task<IActionResult> Avatar()
    {
        if (await RequireRegisteredCustomerAsync() is { } challenge)
            return challenge;

        if (!_customerSettings.AllowCustomersToUploadAvatars)
            return RedirectToRoute(NopRouteNames.General.CUSTOMER_INFO);

        var model = new CustomerAvatarModel();
        model = await _customerModelFactory.PrepareCustomerAvatarModelAsync(model);

        return View(model);
    }

    [HttpPost, ActionName("Avatar")]
    [FormValueRequired("upload-avatar")]
    [CustomerSliceConstraint(CustomerSlice.Avatar, useNewController: true)]
    public virtual async Task<IActionResult> UploadAvatar(CustomerAvatarModel model, IFormFile uploadedFile)
    {
        var customer = await _workContext.GetCurrentCustomerAsync();
        if (await RequireRegisteredCustomerAsync(customer) is { } challenge)
            return challenge;

        if (!_customerSettings.AllowCustomersToUploadAvatars)
            return RedirectToRoute(NopRouteNames.General.CUSTOMER_INFO);

        var contentType = uploadedFile?.ContentType.ToLowerInvariant();

        if (contentType != null && !contentType.Equals("image/jpeg") && !contentType.Equals("image/gif"))
            ModelState.AddModelError("", await _localizationService.GetResourceAsync("Account.Avatar.UploadRules"));

        if (ModelState.IsValid)
        {
            try
            {
                var customerAvatar = await _pictureService.GetPictureByIdAsync(await _genericAttributeService.GetAttributeAsync<int>(customer, NopCustomerDefaults.AvatarPictureIdAttribute));
                if (uploadedFile != null && !string.IsNullOrEmpty(uploadedFile.FileName))
                {
                    var avatarMaxSize = _customerSettings.AvatarMaximumSizeBytes;
                    if (uploadedFile.Length > avatarMaxSize)
                        throw new NopException(string.Format(await _localizationService.GetResourceAsync("Account.Avatar.MaximumUploadedFileSize"), avatarMaxSize));

                    var customerPictureBinary = await _downloadService.GetDownloadBitsAsync(uploadedFile);
                    if (customerAvatar != null)
                        customerAvatar = await _pictureService.UpdatePictureAsync(customerAvatar.Id, customerPictureBinary, contentType, null);
                    else
                        customerAvatar = await _pictureService.InsertPictureAsync(customerPictureBinary, contentType, null);
                }

                var customerAvatarId = 0;
                if (customerAvatar != null)
                    customerAvatarId = customerAvatar.Id;

                await _genericAttributeService.SaveAttributeAsync(customer, NopCustomerDefaults.AvatarPictureIdAttribute, customerAvatarId);

                model.AvatarUrl = await _pictureService.GetPictureUrlAsync(
                    await _genericAttributeService.GetAttributeAsync<int>(customer, NopCustomerDefaults.AvatarPictureIdAttribute),
                    _mediaSettings.AvatarPictureSize,
                    false);

                return View(model);
            }
            catch (Exception exc)
            {
                ModelState.AddModelError("", exc.Message);
            }
        }

        //If we got this far, something failed, redisplay form
        model = await _customerModelFactory.PrepareCustomerAvatarModelAsync(model);
        return View(model);
    }

    [HttpPost, ActionName("Avatar")]
    [FormValueRequired("remove-avatar")]
    [CustomerSliceConstraint(CustomerSlice.Avatar, useNewController: true)]
    public virtual async Task<IActionResult> RemoveAvatar(CustomerAvatarModel model)
    {
        var customer = await _workContext.GetCurrentCustomerAsync();
        if (await RequireRegisteredCustomerAsync(customer) is { } challenge)
            return challenge;

        if (!_customerSettings.AllowCustomersToUploadAvatars)
            return RedirectToRoute(NopRouteNames.General.CUSTOMER_INFO);

        var customerAvatar = await _pictureService.GetPictureByIdAsync(await _genericAttributeService.GetAttributeAsync<int>(customer, NopCustomerDefaults.AvatarPictureIdAttribute));
        if (customerAvatar != null)
            await _pictureService.DeletePictureAsync(customerAvatar);
        await _genericAttributeService.SaveAttributeAsync(customer, NopCustomerDefaults.AvatarPictureIdAttribute, 0);

        return RedirectToRoute(NopRouteNames.Standard.CUSTOMER_AVATAR);
    }

    #endregion
}
