using Microsoft.AspNetCore.Mvc;
using Nop.Core;
using Nop.Core.Domain.Customers;
using Nop.Services.Customers;

namespace Nop.Web.Controllers;

/// <summary>
/// Base for storefront customer-account controllers. Holds the shared registered-customer guard.
/// </summary>
public abstract partial class CustomerAccountControllerBase : BasePublicController
{
    #region Fields

    protected readonly ICustomerService _customerService;
    protected readonly IWorkContext _workContext;

    #endregion

    #region Ctor

    protected CustomerAccountControllerBase(ICustomerService customerService,
        IWorkContext workContext)
    {
        _customerService = customerService;
        _workContext = workContext;
    }

    #endregion

    #region Utilities

    /// <summary>
    /// Returns a challenge result when the customer is not registered; otherwise null.
    /// UserAgreement is guest-reachable and must not call this guard.
    /// </summary>
    /// <param name="customer">Customer to check. When null, the current customer is loaded.</param>
    /// <returns>
    /// A task that represents the asynchronous operation.
    /// The task result contains Challenge() for guests, or null for registered customers.
    /// </returns>
    protected virtual async Task<IActionResult> RequireRegisteredCustomerAsync(Customer customer = null)
    {
        customer ??= await _workContext.GetCurrentCustomerAsync();
        if (!await _customerService.IsRegisteredAsync(customer))
            return Challenge();

        return null;
    }

    #endregion
}
