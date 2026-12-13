using pax.XRechnung.NET.BaseDtos;
using System.ComponentModel.DataAnnotations;

namespace pax.XRechnung.NET.AnnotatedDtos;
#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member
public class BuyerAnnotationDto : PartyDetails, IPartyBaseDto
{
    public string? Website { get; set; }
    public string? LogoReferenceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? StreetName { get; set; }
    [Required]
    public string City { get; set; } = string.Empty;
    [Required]
    public string PostCode { get; set; } = string.Empty;
    [Required]
    [ValidCode(CodeListType.Country_Codes_8)]
    public string CountryCode { get; set; } = string.Empty;
    public string Telefone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    [Required]
    public string RegistrationName { get; set; } = string.Empty;
    public string? CompanyId { get; set; }
    [TargetRequired(InvoiceFields.BuyerReferences)]
    public string BuyerReference { get; set; } = string.Empty;
}

#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member
