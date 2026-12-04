using Microsoft.AspNetCore.Mvc.ModelBinding;
using Nop.Core.Domain.Gdpr;

namespace Nop.Web.Helpers;

/// <summary>
/// Shared customer form helpers used by Register and Info (extracted from CustomerController).
/// </summary>
public partial interface ICustomerFormHelper
{
    /// <summary>
    /// Adds a model error for each required consent that is not checked
    /// </summary>
    /// <param name="modelState">Model state to add errors to</param>
    /// <param name="consents">Required consents to validate</param>
    /// <param name="form">Posted form</param>
    void ValidateRequiredConsents(ModelStateDictionary modelState, IList<GdprConsent> consents, IFormCollection form);

    /// <summary>
    /// Parses custom customer attributes from the posted form into XML
    /// </summary>
    /// <param name="form">Posted form</param>
    /// <returns>
    /// A task that represents the asynchronous operation.
    /// The task result contains the attributes XML.
    /// </returns>
    Task<string> ParseCustomCustomerAttributesAsync(IFormCollection form);
}
