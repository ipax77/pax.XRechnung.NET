using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

/// <summary>
/// InvoiceLineMapperBase
/// </summary>
public abstract class InvoiceLineMapperBase<T> where T : IInvoiceLineBaseDto, new()
{
    /// <summary>
    /// Map XmlInvoiceLine to IInvoiceLineBaseDto
    /// </summary>
    public virtual IInvoiceLineBaseDto FromXml(XmlInvoiceLine xmlLine)
    {
        ArgumentNullException.ThrowIfNull(xmlLine);
        var dto = new T
        {
            Id = xmlLine.Id.Content,
            Note = InvoiceMapperUtils.GetNullableString(xmlLine.Note),
            Quantity = xmlLine.InvoicedQuantity.Value,
            QuantityCode = xmlLine.InvoicedQuantity.UnitCode ?? string.Empty,
            UnitPrice = xmlLine.PriceDetails.PriceAmount.Value,
            StartDate = xmlLine.InvoicePeriod?.StartDate is null ? null
                : InvoiceMapperUtils.GetDateTime(xmlLine.InvoicePeriod.StartDate?.Value,
                    xmlLine.InvoicePeriod.StartTime?.Value),
            EndDate = xmlLine.InvoicePeriod?.EndDate is null ? null
                : InvoiceMapperUtils.GetDateTime(xmlLine.InvoicePeriod.EndDate?.Value,
                    xmlLine.InvoicePeriod.EndTime?.Value),
            Description = InvoiceMapperUtils.GetNullableString(xmlLine.Item.Description),
            Name = xmlLine.Item.Name,
        };
        if (dto is InvoiceLineDetails details)
        {
            details.LineExtensionAmount = xmlLine.LineExtensionAmount.Value;
            details.PriceBaseQuantity = xmlLine.PriceDetails.PriceBaseQuantity;
            details.PriceDiscount = xmlLine.PriceDetails.AllowanceCharge;
            details.GrossPrice = xmlLine.PriceDetails.GrossPrice;
            details.Allowances = xmlLine.Allowances;
            details.BuyerAccountingReference = xmlLine.BuyerAccountingReference;
            details.OrderLineReference = xmlLine.OrderLineReference;
            details.DocumentReference = xmlLine.DocumentReference;
            details.ClassifiedTaxCategory = xmlLine.Item.ClassifiedTaxCategory;
            details.SellersIdentifier = xmlLine.Item.SellersIdentifier;
            details.BuyersIdentifier = xmlLine.Item.BuyersIdentifier;
            details.StandardIdentifier = xmlLine.Item.StandardIdentifier;
            details.CountryOfOrigin = xmlLine.Item.CountryOfOrigin;
            details.CommodityClassifications = xmlLine.Item.CommodityClassifications;
            details.Attributes = xmlLine.Item.Attributes;
        }
        return dto;
    }

    /// <summary>
    /// Map IInvoiceLineBaseDto to XmlInvoiceLine
    /// </summary>
    public virtual XmlInvoiceLine ToXml(
        IInvoiceLineBaseDto dtoLine,
        string currencyId,
        string taxCategory,
        string taxScheme,
        decimal tax)
    {
        ArgumentNullException.ThrowIfNull(dtoLine);
        var details = dtoLine as InvoiceLineDetails;
        var quantity = dtoLine.Quantity;
        var price = dtoLine.UnitPrice;
        var lineTotal = details?.NetAmount ?? InvoiceMapperUtils.RoundAmount(quantity * price);

        return new XmlInvoiceLine
        {
            Id = new() { Content = dtoLine.Id },
            Note = InvoiceMapperUtils.GetNullableString(dtoLine.Note),
            InvoicedQuantity = new() { Value = quantity, UnitCode = dtoLine.QuantityCode },
            LineExtensionAmount = new() { Value = lineTotal, CurrencyID = currencyId },
            PriceDetails = new()
            {
                PriceAmount = new() { Value = price, CurrencyID = currencyId },
                PriceBaseQuantity = details?.PriceBaseQuantity,
                AllowanceCharge = details?.PriceDiscount,
                GrossPrice = details?.GrossPrice
            },
            InvoicePeriod = InvoiceMapperUtils.GetXmlPeriod(dtoLine.StartDate, dtoLine.EndDate),
            Allowances = details?.Allowances ?? [],
            BuyerAccountingReference = details?.BuyerAccountingReference,
            OrderLineReference = details?.OrderLineReference,
            DocumentReference = details?.DocumentReference,
            Item = new()
            {
                Description = InvoiceMapperUtils.GetNullableString(dtoLine.Description),
                Name = dtoLine.Name,
                SellersIdentifier = details?.SellersIdentifier,
                BuyersIdentifier = details?.BuyersIdentifier,
                StandardIdentifier = details?.StandardIdentifier,
                CountryOfOrigin = details?.CountryOfOrigin,
                CommodityClassifications = details?.CommodityClassifications ?? [],
                Attributes = details?.Attributes ?? [],
                ClassifiedTaxCategory = details?.ClassifiedTaxCategory ?? new()
                {
                    Id = new() { Content = taxCategory },
                    Percent = taxCategory == "O" ? null : tax,
                    TaxScheme = new() { Id = new() { Content = taxScheme } }
                }
            }
        };
    }
}
