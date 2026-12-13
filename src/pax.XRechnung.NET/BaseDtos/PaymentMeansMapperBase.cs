using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

/// <summary>
/// PaymentMeans Mapper
/// </summary>
public abstract class PaymentMeansMapperBase<T> where T : IPaymentMeansBaseDto, new()
{
    /// <summary>
    /// Read payment instructions.
    /// </summary>
    public virtual T FromXml(XmlPaymentMeans xmlPayment)
    {
        ArgumentNullException.ThrowIfNull(xmlPayment);
        var dto = new T
        {
            PaymentMeansTypeCode = xmlPayment.PaymentMeansTypeCode,
            Iban = xmlPayment.PayeeFinancialAccount?.Id.Content ?? string.Empty,
            Bic = xmlPayment.PayeeFinancialAccount?.FinancialInstitutionBranch?.Id?.Content ?? string.Empty,
            Name = xmlPayment.PayeeFinancialAccount?.Name ?? string.Empty,
        };
        if (dto is PaymentDetails details)
        {
            details.IsProprietary = xmlPayment.PayeeFinancialAccount?.IsProprietary == true;
            details.PaymentMeansText = xmlPayment.PaymentMeansText;
            details.PaymentId = xmlPayment.PaymentId;
            details.PaymentCardInformation = xmlPayment.PaymentCardInformation;
            details.PaymentMandate = xmlPayment.PaymentMandate;
        }
        return dto;
    }

    /// <summary>
    /// Write payment instructions.
    /// </summary>
    public virtual XmlPaymentMeans ToXml(IPaymentMeansBaseDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var details = dto as PaymentDetails;
        return new()
        {
            PaymentMeansTypeCode = dto.PaymentMeansTypeCode,
            PaymentMeansText = details?.PaymentMeansText,
            PaymentId = details?.PaymentId,
            PaymentCardInformation = details?.PaymentCardInformation,
            PaymentMandate = details?.PaymentMandate,
            PayeeFinancialAccount = string.IsNullOrWhiteSpace(dto.Iban) ? null : new()
            {
                IsProprietary = details?.IsProprietary == true,
                Id = new() { Content = dto.Iban },
                Name = InvoiceMapperUtils.GetNullableString(dto.Name),
                FinancialInstitutionBranch = string.IsNullOrEmpty(dto.Bic) ? null : new()
                {
                    Id = new() { Content = dto.Bic }
                }
            },
        };
    }
}
