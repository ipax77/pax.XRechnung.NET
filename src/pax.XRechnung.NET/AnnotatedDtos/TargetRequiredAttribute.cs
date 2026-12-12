using System.ComponentModel.DataAnnotations;

namespace pax.XRechnung.NET.AnnotatedDtos;

/// <summary>
/// Set ValidationContext.Items[typeof(InvoiceTarget)] for profile-dependent form validation.
/// Without context the existing XRechnung requirements apply.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TargetRequiredAttribute(string term) : RequiredAttribute
{
    /// <summary>Business term used for target metadata.</summary>
    public string Term { get; } = term;

    /// <inheritdoc/>
    public override bool RequiresValidationContext => true;

    /// <inheritdoc/>
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        ArgumentNullException.ThrowIfNull(validationContext);
        if (validationContext.Items.TryGetValue(typeof(InvoiceTarget), out var item) &&
            item is InvoiceTarget target && !InvoiceMetadata.For(target).GetField(Term).IsRequired)
            return ValidationResult.Success;
        return base.IsValid(value, validationContext);
    }
}
