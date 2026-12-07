using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.TagHelpers;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DiligenceScope.Web.TagHelpers;

/// <summary>
/// Maps validation to Bootstrap and the browser in one place (CLAUDE.md section 7b, decision H15 B):
/// <list type="bullet">
/// <item>an input, select or textarea with <c>asp-for</c> gets <c>is-invalid</c> and <c>aria-invalid</c> when its field
/// has server-side errors;</item>
/// <item>it also gets the browser's own checks from the same DataAnnotations (<c>required</c>, <c>minlength</c>,
/// <c>maxlength</c>) and, for <c>[Compare]</c>, a <c>data-match</c> hook that <c>wwwroot/js/site.js</c> uses;</item>
/// <item>every <c>asp-validation-for</c> message gets <c>invalid-feedback</c>.</item>
/// </list>
/// The server stays authoritative; the browser checks only show errors before a round trip.
/// </summary>
[HtmlTargetElement("input", Attributes = ForAttribute)]
[HtmlTargetElement("select", Attributes = ForAttribute)]
[HtmlTargetElement("textarea", Attributes = ForAttribute)]
[HtmlTargetElement("span", Attributes = ValidationForAttribute)]
[HtmlTargetElement("div", Attributes = ValidationForAttribute)]
public sealed class ValidationClassTagHelper : TagHelper
{
    private const string ForAttribute = "asp-for";
    private const string ValidationForAttribute = "asp-validation-for";

    public const string InvalidClass = "is-invalid";
    public const string FeedbackClass = "invalid-feedback";

    // Inputs the browser doesn't check, or where these attributes mean nothing.
    private static readonly HashSet<string> UncheckedInputTypes =
        new(StringComparer.OrdinalIgnoreCase) { "hidden", "checkbox", "radio", "submit", "button" };

    [HtmlAttributeName(ForAttribute)]
    public ModelExpression? For { get; set; }

    [HtmlAttributeName(ValidationForAttribute)]
    public ModelExpression? ValidationFor { get; set; }

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    // Run after the built-in tag helpers, which set the element's own attributes (including type).
    public override int Order => 1000;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        if (ValidationFor is not null)
        {
            output.AddClass(FeedbackClass, HtmlEncoder.Default);
            return;
        }

        if (For is null)
        {
            return;
        }

        var fieldName = ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name);
        if (ViewContext.ViewData.ModelState.TryGetValue(fieldName, out var entry) && entry.Errors.Count > 0)
        {
            output.AddClass(InvalidClass, HtmlEncoder.Default);
            output.Attributes.SetAttribute("aria-invalid", "true");
        }

        if (output.Attributes["type"]?.Value?.ToString() is { } type && UncheckedInputTypes.Contains(type))
        {
            return;
        }

        AddBrowserChecks(output, fieldName);
    }

    private void AddBrowserChecks(TagHelperOutput output, string fieldName)
    {
        foreach (var validator in For!.Metadata.ValidatorMetadata)
        {
            switch (validator)
            {
                case RequiredAttribute:
                    SetIfMissing(output, "required", "required");
                    break;
                case StringLengthAttribute length:
                    SetIfMissing(output, "maxlength", length.MaximumLength.ToString(CultureInfo.InvariantCulture));
                    if (length.MinimumLength > 0)
                    {
                        SetIfMissing(output, "minlength", length.MinimumLength.ToString(CultureInfo.InvariantCulture));
                    }

                    break;
                case CompareAttribute compare:
                    // The other field's id, as Razor generates it: "Input.Password" -> "Input_Password".
                    var lastDot = fieldName.LastIndexOf('.');
                    var otherName = lastDot < 0 ? compare.OtherProperty : fieldName[..(lastDot + 1)] + compare.OtherProperty;
                    SetIfMissing(output, "data-match", TagBuilder.CreateSanitizedId(otherName, "_"));
                    SetIfMissing(output, "data-match-message", compare.FormatErrorMessage(For.Metadata.GetDisplayName()));
                    break;
            }
        }
    }

    private static void SetIfMissing(TagHelperOutput output, string name, string value)
    {
        if (!output.Attributes.ContainsName(name))
        {
            output.Attributes.SetAttribute(name, value);
        }
    }
}
