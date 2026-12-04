using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.Extensions.DependencyInjection;
using Nop.Core.Domain.Customers;

namespace Nop.Web.Framework.Mvc.Filters;

/// <summary>
/// Action constraint that selects either the legacy CustomerController action or the destination
/// controller for a slice, based on CustomerStranglerSettings. Evaluated per request so flipping
/// the setting does not require a RouteProvider restart.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class CustomerSliceConstraintAttribute : Attribute, IActionConstraint
{
    #region Fields

    private readonly CustomerSlice _slice;
    private readonly bool _useNewController;

    #endregion

    #region Ctor

    /// <summary>
    /// Create the constraint
    /// </summary>
    /// <param name="slice">Slice this action belongs to</param>
    /// <param name="useNewController">True when this action lives on the destination controller</param>
    public CustomerSliceConstraintAttribute(CustomerSlice slice, bool useNewController)
    {
        _slice = slice;
        _useNewController = useNewController;
    }

    #endregion

    #region Properties

    /// <summary>
    /// Constraint order
    /// </summary>
    public int Order => 0;

    #endregion

    #region Methods

    /// <summary>
    /// Determines whether this action should handle the current request
    /// </summary>
    public bool Accept(ActionConstraintContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var settings = context.RouteContext.HttpContext.RequestServices.GetRequiredService<CustomerStranglerSettings>();
        return CustomerSliceSwitch.IsNewController(_slice, settings) == _useNewController;
    }

    #endregion
}
