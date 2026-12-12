using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

internal static class PartyMapper
{
    internal static T FromXml<T>(XmlParty xmlParty) where T : IPartyBaseDto, new()
    {
        var dto = new T
        {
            Website = xmlParty.Website,
            LogoReferenceId = xmlParty.LogoReferenceId,
            Name = xmlParty.PartyName.Name,
            StreetName = xmlParty.PostalAddress.StreetName,
            City = xmlParty.PostalAddress.City ?? string.Empty,
            PostCode = xmlParty.PostalAddress.PostCode ?? string.Empty,
            CountryCode = xmlParty.PostalAddress.Country.IdentificationCode,
            RegistrationName = xmlParty.PartyLegalEntity.RegistrationName,
            Telefone = xmlParty.Contact?.Telephone ?? string.Empty,
            Email = xmlParty.Contact?.Email ?? string.Empty,
            CompanyId = xmlParty.PartyLegalEntity.CompanyId,
        };
        if (dto is PartyDetails details)
        {
            details.EndpointId = Copy(xmlParty.EndpointId);
            details.Identifiers = xmlParty.Identifiers;
            details.ContactName = xmlParty.Contact?.Name;
            details.AdditionalStreetName = xmlParty.PostalAddress.AdditionalStreetName;
            details.AddressLine = xmlParty.PostalAddress.AddressLine?.Line;
            details.CountrySubentity = xmlParty.PostalAddress.CountrySubentity;
            details.CompanyIdScheme = xmlParty.PartyLegalEntity.CompanyIdentifier?.SchemeIdentifier;
            details.CompanyLegalForm = xmlParty.PartyLegalEntity.CompanyLegalForm;
            details.PartyTaxSchemes = xmlParty.PartyTaxSchemes.Select(Copy).ToList();
        }
        else
            dto.TaxId = xmlParty.PartyTaxScheme?.CompanyId ?? string.Empty;

        return dto;
    }

    internal static XmlParty ToXml(IPartyBaseDto dto, bool seller)
    {
        var details = dto as PartyDetails;
        var contact = details?.ContactName ?? (seller ? dto.Name : null);
        var registrations = details?.PartyTaxSchemes.Select(Copy).ToList() ?? [];
        if (details is null && !string.IsNullOrEmpty(dto.TaxId))
            registrations.Add(new() { CompanyId = dto.TaxId, TaxScheme = new() { Id = new() { Content = "VAT" } } });

        return new()
        {
            Website = InvoiceMapperUtils.GetNullableString(dto.Website),
            LogoReferenceId = InvoiceMapperUtils.GetNullableString(dto.LogoReferenceId),
            EndpointId = details?.EndpointId is { } endpoint ? Copy(endpoint) : new() { SchemeId = "EM", Content = dto.Email },
            Identifiers = details?.Identifiers ?? [],
            PartyName = new() { Name = dto.Name },
            PostalAddress = new()
            {
                StreetName = InvoiceMapperUtils.GetNullableString(dto.StreetName),
                AdditionalStreetName = details?.AdditionalStreetName,
                BlockName = details?.AddressLine,
                City = dto.City,
                PostCode = dto.PostCode,
                CountrySubentity = details?.CountrySubentity,
                Country = new() { IdentificationCode = dto.CountryCode },
            },
            PartyLegalEntity = new()
            {
                RegistrationName = dto.RegistrationName,
                CompanyIdentifier = string.IsNullOrEmpty(dto.CompanyId) ? null
                    : new() { Content = dto.CompanyId, SchemeIdentifier = details?.CompanyIdScheme },
                CompanyLegalForm = details?.CompanyLegalForm
            },
            PartyTaxSchemes = registrations,
            Contact = string.IsNullOrWhiteSpace(contact) && string.IsNullOrWhiteSpace(dto.Email)
                && string.IsNullOrWhiteSpace(dto.Telefone) ? null : new()
            {
                Name = InvoiceMapperUtils.GetNullableString(contact),
                Email = InvoiceMapperUtils.GetNullableString(dto.Email),
                Telephone = InvoiceMapperUtils.GetNullableString(dto.Telefone)
            }
        };
    }

    private static XmlEndpointId Copy(XmlEndpointId endpoint) => new() { Content = endpoint.Content, SchemeId = endpoint.SchemeId };

    private static XmlPartyTaxScheme Copy(XmlPartyTaxScheme registration) => new()
    {
        CompanyIdentifier = Copy(registration.CompanyIdentifier),
        RegistrationName = registration.RegistrationName,
        TaxScheme = new() { Id = Copy(registration.TaxScheme.Id) }
    };

    private static Identifier Copy(Identifier id) => new() { Content = id.Content, SchemeIdentifier = id.SchemeIdentifier };
}
