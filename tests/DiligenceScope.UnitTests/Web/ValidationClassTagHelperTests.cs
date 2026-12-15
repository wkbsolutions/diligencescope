using System.ComponentModel.DataAnnotations;
using System.Text.Encodings.Web;
using DiligenceScope.Web.TagHelpers;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;

namespace DiligenceScope.UnitTests.Web;

public class ValidationClassTagHelperTests
{
    // The same metadata provider MVC uses, so DataAnnotations show up as validator metadata.
    private static readonly IModelMetadataProvider MetadataProvider = new ServiceCollection()
        .AddLogging()
        .AddMvcCore()
        .AddDataAnnotations()
        .Services
        .BuildServiceProvider()
        .GetRequiredService<IModelMetadataProvider>();

    [Fact]
    public void MarksAFieldWithErrorsInvalid()
    {
        var viewContext = NewViewContext();
        viewContext.ViewData.ModelState.AddModelError("Input.Email", "Required");

        var output = Run(new ValidationClassTagHelper { For = Expression(nameof(Form.Email)), ViewContext = viewContext });

        Assert.Equal("form-control is-invalid", Classes(output));
        Assert.Equal("true", Attribute(output, "aria-invalid"));
    }

    [Fact]
    public void LeavesAValidFieldAlone()
    {
        var viewContext = NewViewContext();
        viewContext.ViewData.ModelState.AddModelError("Input.Password", "Required"); // a different field

        var output = Run(new ValidationClassTagHelper { For = Expression(nameof(Form.Email)), ViewContext = viewContext });

        Assert.Equal("form-control", Classes(output));
        Assert.Null(Attribute(output, "aria-invalid"));
    }

    [Fact]
    public void UsesTheFullFieldNameWithAPrefix()
    {
        var viewContext = NewViewContext();
        viewContext.ViewData.TemplateInfo.HtmlFieldPrefix = "Outer";
        viewContext.ViewData.ModelState.AddModelError("Input.Email", "Required"); // without the prefix: not this field

        var unprefixed = Run(new ValidationClassTagHelper { For = Expression(nameof(Form.Email)), ViewContext = viewContext });
        viewContext.ViewData.ModelState.AddModelError("Outer.Input.Email", "Required");
        var prefixed = Run(new ValidationClassTagHelper { For = Expression(nameof(Form.Email)), ViewContext = viewContext });

        Assert.Equal("form-control", Classes(unprefixed));
        Assert.Equal("form-control is-invalid", Classes(prefixed));
    }

    [Fact]
    public void GivesEveryValidationMessageTheFeedbackClass()
    {
        var output = Run(new ValidationClassTagHelper
        {
            ValidationFor = Expression(nameof(Form.Email)),
            ViewContext = NewViewContext(),
        });

        Assert.Equal("form-control invalid-feedback", Classes(output));
    }

    [Fact]
    public void WritesTheBrowserChecksFromTheDataAnnotations()
    {
        var output = Run(new ValidationClassTagHelper { For = Expression(nameof(Form.Password)), ViewContext = NewViewContext() });

        Assert.Equal("required", Attribute(output, "required"));
        Assert.Equal("12", Attribute(output, "minlength"));
        Assert.Equal("100", Attribute(output, "maxlength"));
    }

    [Fact]
    public void LeavesOutChecksTheFieldDoesNotHave()
    {
        var output = Run(new ValidationClassTagHelper { For = Expression(nameof(Form.Nickname)), ViewContext = NewViewContext() });

        Assert.Null(Attribute(output, "required"));
        Assert.Null(Attribute(output, "minlength")); // StringLength with no minimum
        Assert.Equal("50", Attribute(output, "maxlength"));
        Assert.Null(Attribute(output, "data-match"));
    }

    [Fact]
    public void WritesTheMatchCheckForCompare()
    {
        var output = Run(new ValidationClassTagHelper { For = Expression(nameof(Form.ConfirmPassword)), ViewContext = NewViewContext() });

        Assert.Equal("Input_Password", Attribute(output, "data-match"));
        Assert.Equal("The passwords don't match.", Attribute(output, "data-match-message"));
    }

    [Fact]
    public void KeepsValuesWrittenInTheMarkup()
    {
        var output = Run(
            new ValidationClassTagHelper { For = Expression(nameof(Form.Password)), ViewContext = NewViewContext() },
            new TagHelperAttribute("maxlength", "64"));

        Assert.Equal("64", Attribute(output, "maxlength"));
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("checkbox")]
    public void AddsNoChecksToInputsTheBrowserDoesNotCheck(string type)
    {
        var output = Run(
            new ValidationClassTagHelper { For = Expression(nameof(Form.Password)), ViewContext = NewViewContext() },
            new TagHelperAttribute("type", type));

        Assert.Null(Attribute(output, "required"));
        Assert.Null(Attribute(output, "maxlength"));
    }

    public sealed class Form
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        [StringLength(100, MinimumLength = 12)]
        public string Password { get; set; } = string.Empty;

        [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
        public string ConfirmPassword { get; set; } = string.Empty;

        [StringLength(50)]
        public string? Nickname { get; set; }
    }

    private static ViewContext NewViewContext() => new()
    {
        ViewData = new ViewDataDictionary(MetadataProvider, new ModelStateDictionary()),
    };

    // Fields are named as on the pages: "Input.<Property>".
    private static ModelExpression Expression(string property) =>
        new(
            "Input." + property,
            MetadataProvider.GetModelExplorerForType(typeof(Form), new Form()).GetExplorerForProperty(property));

    private static TagHelperOutput Run(ValidationClassTagHelper helper, params TagHelperAttribute[] attributes)
    {
        var context = new TagHelperContext([], new Dictionary<object, object>(), "id");
        var output = new TagHelperOutput(
            "input",
            [new TagHelperAttribute("class", "form-control"), .. attributes],
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        helper.Process(context, output);
        return output;
    }

    private static string? Attribute(TagHelperOutput output, string name) =>
        output.Attributes[name]?.Value?.ToString();

    private static string? Classes(TagHelperOutput output) =>
        output.Attributes["class"]?.Value switch
        {
            null => null,
            IHtmlContent html => Render(html),
            var value => value.ToString(),
        };

    private static string Render(IHtmlContent html)
    {
        using var writer = new StringWriter();
        html.WriteTo(writer, HtmlEncoder.Default);
        return writer.ToString();
    }
}
