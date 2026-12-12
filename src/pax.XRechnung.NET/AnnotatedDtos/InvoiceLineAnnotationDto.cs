using pax.XRechnung.NET.BaseDtos;
using System.ComponentModel.DataAnnotations;

namespace pax.XRechnung.NET.AnnotatedDtos;
#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member
public class InvoiceLineAnnotationDto : InvoiceLineDetails, IInvoiceLineBaseDto
{
    public string Id { get; set; } = string.Empty;
    public string? Note { get; set; } = string.Empty;
    [Required]
    public double Quantity
    {
        get => (double)ExactQuantity;
        set => ExactQuantity = (decimal)value;
    }
    [Required]
    [ValidCode(CodeListType.UN_ECE_Recommendation_N_20_3)]
    public string QuantityCode { get; set; } = "HUR";
    [Required]
    public double UnitPrice
    {
        get => (double)ExactUnitPrice;
        set => ExactUnitPrice = (decimal)value;
    }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? Description { get; set; } = string.Empty;
    [Required]
    public string Name { get; set; } = string.Empty;
    public double LineTotal => (double)NetAmount;
}

#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member
