using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Primitives;
using Nop.Core.Domain.Gdpr;
using Nop.Web.Helpers;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Public.Helpers;

[TestFixture]
public class CustomerFormHelperTests : BaseNopTest
{
    [Test]
    public void ValidateRequiredConsents_AddsErrorWhenUnchecked()
    {
        var helper = GetService<ICustomerFormHelper>();
        var modelState = new ModelStateDictionary();
        var consents = new List<GdprConsent>
        {
            new() { Id = 42, RequiredMessage = "Please accept" }
        };

        helper.ValidateRequiredConsents(modelState, consents, new FormCollection(new Dictionary<string, StringValues>()));

        modelState.IsValid.Should().BeFalse();
        modelState[""].Errors.Select(e => e.ErrorMessage).Should().Contain("Please accept");
    }

    [Test]
    public void ValidateRequiredConsents_PassesWhenCheckedOn()
    {
        var helper = GetService<ICustomerFormHelper>();
        var modelState = new ModelStateDictionary();
        var consents = new List<GdprConsent>
        {
            new() { Id = 42, RequiredMessage = "Please accept" }
        };
        var form = new FormCollection(new Dictionary<string, StringValues>
        {
            ["consent42"] = "on"
        });

        helper.ValidateRequiredConsents(modelState, consents, form);

        modelState.IsValid.Should().BeTrue();
    }

    [Test]
    public async Task ParseCustomCustomerAttributes_EmptyForm_ReturnsEmptyXml()
    {
        var helper = GetService<ICustomerFormHelper>();

        var xml = await helper.ParseCustomCustomerAttributesAsync(new FormCollection(new Dictionary<string, StringValues>()));

        xml.Should().BeEmpty();
    }
}
