using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

/// <summary>
/// InvoiceMapper abstraction
/// </summary>
public abstract class InvoiceMapperBase<TInvoiceDto, TDocumentReferenceDto, TSellerPartyDto, TBuyerPartyDto, TPayment, TLineDto> :
    IInvoiceMapper<TInvoiceDto, TDocumentReferenceDto, TSellerPartyDto, TBuyerPartyDto, TPayment, TLineDto>
    where TInvoiceDto : IInvoiceBaseDto, new()
    where TDocumentReferenceDto : IDocumentReferenceBaseDto, new()
    where TSellerPartyDto : IPartyBaseDto, new()
    where TBuyerPartyDto : IPartyBaseDto, new()
    where TPayment : IPaymentMeansBaseDto, new()
    where TLineDto : IInvoiceLineBaseDto, new()
{
#pragma warning disable CA1051 // Do not declare visible instance fields
    /// <summary>
    /// DocumentReferenceMapper
    /// </summary>
    protected readonly DocumentReferenceMapperBase<TDocumentReferenceDto> DocumentReferenceMapper;
    /// <summary>
    /// SellerPartyMapper
    /// </summary>
    protected readonly InvoiceSellerPartyMapperBase<TSellerPartyDto> SellerPartyMapper;
    /// <summary>
    /// BuyerPartyMapper
    /// </summary>
    protected readonly InvoiceBuyerPartyMapperBase<TBuyerPartyDto> BuyerPartyMapper;
    /// <summary>
    /// PaymentMeansMapper
    /// </summary>
    protected readonly PaymentMeansMapperBase<TPayment> PaymentMeansMapper;
    /// <summary>
    /// InvoiceLineMapper
    /// </summary>
    protected readonly InvoiceLineMapperBase<TLineDto> InvoiceLineMapper;
#pragma warning restore CA1051 // Do not declare visible instance fields


    /// <summary>
    /// InvoiceMapperBase
    /// </summary>
    /// <param name="documentReferenceMapperBase"></param>
    /// <param name="sellerPartyMapper"></param>
    /// <param name="buyerPartyMapper"></param>
    /// <param name="paymentMeansMapper"></param>
    /// <param name="invoiceLineMapper"></param>
    protected InvoiceMapperBase(
        DocumentReferenceMapperBase<TDocumentReferenceDto> documentReferenceMapperBase,
        InvoiceSellerPartyMapperBase<TSellerPartyDto> sellerPartyMapper,
        InvoiceBuyerPartyMapperBase<TBuyerPartyDto> buyerPartyMapper,
        PaymentMeansMapperBase<TPayment> paymentMeansMapper,
        InvoiceLineMapperBase<TLineDto> invoiceLineMapper)
    {
        DocumentReferenceMapper = documentReferenceMapperBase;
        SellerPartyMapper = sellerPartyMapper;
        BuyerPartyMapper = buyerPartyMapper;
        PaymentMeansMapper = paymentMeansMapper;
        InvoiceLineMapper = invoiceLineMapper;
    }

    /// <summary>
    /// DefaultPaymentMeansTypeCode
    /// </summary>
    protected const string DefaultPaymentMeansTypeCode = "30";
    /// <summary>
    /// DefaultTax
    /// </summary>
    protected const decimal DefaultTax = 19.0m;
    /// <summary>
    /// DefaultTaxScheme
    /// </summary>
    protected const string DefaultTaxScheme = "VAT";
    /// <summary>
    /// DefaultTaxCategory
    /// </summary>
    protected const string DefaultTaxCategory = "S";
    /// <summary>
    /// smallBusiness Tax Category § 19UStG
    /// </summary>
    protected const string DefaultSmallBusinessTaxCategory = "E";
    /// <summary>
    /// smallBusinessText § 19UStG
    /// </summary>
    protected const string smallBusinessText = "Kein Ausweis von Umsatzsteuer, da Kleinunternehmer gemäß § 19UStG";

    /// <summary>
    /// Map xmlInvoice to T
    /// </summary>
    /// <param name="xmlInvoice"></param>
    /// <returns></returns>
    public virtual TInvoiceDto FromXml(XmlInvoice xmlInvoice)
    {
        ArgumentNullException.ThrowIfNull(xmlInvoice);

        if (xmlInvoice.PaymentInstructions.Count == 0 && !typeof(InvoiceDetails).IsAssignableFrom(typeof(TInvoiceDto)))
            throw new InvalidOperationException("Missing payment instructions (BG-16).");

        var xmlTaxCategory = xmlInvoice.TaxTotals.FirstOrDefault(t => t.TaxAmount.CurrencyID == xmlInvoice.DocumentCurrencyCode)
            ?.TaxSubTotal.FirstOrDefault()?.TaxCategory;
        var tax = xmlTaxCategory?.Percent ?? 0m;
        var taxScheme = xmlTaxCategory?.TaxScheme.Id.Content ?? DefaultTaxScheme;
        var taxCategory = xmlTaxCategory?.Id.Content ??
            (tax == 0 ? DefaultSmallBusinessTaxCategory : DefaultTaxCategory);

        var invoice = new TInvoiceDto()
        {
            GlobalTaxCategory = taxCategory,
            GlobalTaxScheme = taxScheme,
            GlobalTax = tax,
            Id = xmlInvoice.Id.Content,
            IssueDate = InvoiceMapperUtils.GetDateTime(xmlInvoice.IssueDate),
            DueDate = xmlInvoice.DueDate == null ? null : InvoiceMapperUtils.GetDateTime(xmlInvoice.DueDate.Value),
            Note = xmlInvoice.Note,
            InvoiceTypeCode = xmlInvoice.InvoiceTypeCode,
            DocumentCurrencyCode = xmlInvoice.DocumentCurrencyCode,
            AdditionalDocumentReferences = xmlInvoice.AdditionalDocumentReferences
                .Select(s => AdditionalDocumentToDto(s)).ToList(),
            SellerParty = SellerPartyToDto(xmlInvoice.SellerParty.Party),
            BuyerParty = BuyerPartyToDto(xmlInvoice.BuyerParty.Party),
            PaymentMeans = xmlInvoice.PaymentInstructions.Count == 0 ? new TPayment() : PaymentMeansMapper.FromXml(xmlInvoice.PaymentInstructions[0]),
            PaymentTermsNote = xmlInvoice.PaymentTerms?.Note ?? string.Empty,
            PayableAmount = xmlInvoice.LegalMonetaryTotal.PayableAmount?.Value ?? 0m,
            InvoiceLines = xmlInvoice.InvoiceLines.Select(s => LineToDto(s)).ToList(),
        };
        invoice.BuyerParty.BuyerReference = xmlInvoice.BuyerReference;
        if (invoice is InvoiceDetails details)
        {
            details.AdditionalNotes = xmlInvoice.Notes.Skip(1).ToList();
            details.OmitPaymentInstructions = xmlInvoice.PaymentInstructions.Count == 0;
            details.AdditionalPaymentMeans = xmlInvoice.PaymentInstructions.Skip(1).ToList();
            details.CustomizationId = xmlInvoice.CustomizationId;
            details.ProfileId = xmlInvoice.ProfileId;
            details.TaxCurrencyCode = xmlInvoice.TaxCurrencyCode;
            details.TaxPointDate = xmlInvoice.TaxPointDate;
            details.BuyerAccountingReference = xmlInvoice.BuyerAccountingReference;
            details.InvoicePeriod = xmlInvoice.InvoicePeriod;
            details.OrderReference = xmlInvoice.OrderReference;
            details.BillingReferences = xmlInvoice.BillingReferences;
            details.DespatchDocumentReference = xmlInvoice.DespatchDocumentReference;
            details.ReceiptDocumentReference = xmlInvoice.ReceiptDocumentReference;
            details.OriginatorDocumentReference = xmlInvoice.OriginatorDocumentReference;
            details.ContractDocumentReference = xmlInvoice.ContractDocumentReference;
            details.AdvancePayments = xmlInvoice.AdvancePayments;
            details.ProjectReference = xmlInvoice.ProjectReference;
            details.PayeeParty = xmlInvoice.PayeeParty;
            details.TaxRepresentativeParty = xmlInvoice.TaxRepresentativeParty;
            details.Delivery = xmlInvoice.Delivery;
            details.AllowanceCharges = xmlInvoice.AllowanceCharges;
            details.TaxTotals = xmlInvoice.TaxTotals;
            details.LegalMonetaryTotal = xmlInvoice.LegalMonetaryTotal.Copy();
        }
        return invoice;
    }
    /// <summary>
    /// Map T to XmlInvoice
    /// </summary>
    /// <param name="dto"></param>
    /// <returns></returns>
    public virtual XmlInvoice ToXml(TInvoiceDto dto) => MapFields(dto, includeTotals: true);

    internal XmlInvoice MapFields(TInvoiceDto dto, bool includeTotals, decimal thirdPartyAmount = 0m)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var details = dto as InvoiceDetails;
        bool smallBusiness = details?.LegalMonetaryTotal is null && dto.GlobalTax == 0
            && dto.GlobalTaxCategory == DefaultTaxCategory;
        var category = smallBusiness ? DefaultSmallBusinessTaxCategory : dto.GlobalTaxCategory;

        var xml = new XmlInvoice()
        {
            Id = new() { Content = dto.Id },
            IssueDate = new DateOnly(dto.IssueDate.Year, dto.IssueDate.Month, dto.IssueDate.Day),
            DueDate = dto.DueDate == null || dto.DueDate == DateTime.MinValue ? null :
                new DateOnly(dto.DueDate.Value.Year, dto.DueDate.Value.Month, dto.DueDate.Value.Day),
            Note = InvoiceMapperUtils.GetNullableString(dto.Note),
            InvoiceTypeCode = dto.InvoiceTypeCode,
            DocumentCurrencyCode = dto.DocumentCurrencyCode,
            BuyerReference = dto.BuyerParty.BuyerReference,
            AdditionalDocumentReferences = dto.AdditionalDocumentReferences.Select(s => AdditionalDocumentToXml(s))
                .ToList(),

            SellerParty = new() { Party = SellerPartyToXml(dto.SellerParty, dto) },
            BuyerParty = new() { Party = BuyerPartyToXml(dto.BuyerParty) },
            PaymentInstructions = details?.OmitPaymentInstructions == true ? [] : [PaymentMeansMapper.ToXml(dto.PaymentMeans)],

            PaymentTerms = string.IsNullOrEmpty(dto.PaymentTermsNote) ? null : new() { Note = dto.PaymentTermsNote },
            InvoiceLines = dto.InvoiceLines.Select(line =>
                LineToXml(line, dto.DocumentCurrencyCode, category, dto.GlobalTaxScheme, dto.GlobalTax)).ToList(),
        };

        if (xml.PaymentInstructions.Count > 0 && string.IsNullOrEmpty(xml.PaymentMeans.PaymentMeansTypeCode))
            xml.PaymentMeans.PaymentMeansTypeCode = DefaultPaymentMeansTypeCode;

        if (details is not null)
        {
            xml.Notes.AddRange(details.AdditionalNotes);
            xml.PaymentInstructions.AddRange(details.AdditionalPaymentMeans);
            xml.CustomizationId = details.CustomizationId;
            xml.ProfileId = details.ProfileId;
            xml.TaxCurrencyCode = details.TaxCurrencyCode;
            xml.TaxPointDate = details.TaxPointDate;
            xml.BuyerAccountingReference = details.BuyerAccountingReference;
            xml.InvoicePeriod = details.InvoicePeriod;
            xml.OrderReference = details.OrderReference;
            xml.BillingReferences = details.BillingReferences;
            xml.DespatchDocumentReference = details.DespatchDocumentReference;
            xml.ReceiptDocumentReference = details.ReceiptDocumentReference;
            xml.OriginatorDocumentReference = details.OriginatorDocumentReference;
            xml.ContractDocumentReference = details.ContractDocumentReference;
            xml.AdvancePayments = details.AdvancePayments;
            xml.ProjectReference = details.ProjectReference;
            xml.PayeeParty = details.PayeeParty;
            xml.TaxRepresentativeParty = details.TaxRepresentativeParty;
            xml.Delivery = details.Delivery;
            xml.AllowanceCharges = details.AllowanceCharges;
        }

        if (smallBusiness)
            xml.SellerParty.Party.PartyLegalEntity.CompanyLegalForm ??= smallBusinessText;
        if (!includeTotals) return xml;

        // An imported invoice is a declaration, not a request for a new calculation.
        // In particular, do not infer exemption from a zero rate or overwrite a paid balance.
        if (details?.LegalMonetaryTotal is { } declared)
        {
            if (declared.PayableAmount.CurrencyID != xml.DocumentCurrencyCode ||
                declared.LineExtensionAmount.Value != xml.InvoiceLines.Sum(line => line.LineExtensionAmount.Value) ||
                declared.PayableAmount.Value != declared.TaxInclusiveAmount.Value - (declared.PrepaidAmount?.Value ?? 0m)
                    + thirdPartyAmount + (declared.PayableRoundingAmount?.Value ?? 0m))
            {
                throw new InvalidOperationException(
                    "Declared totals disagree with the currency, net lines or balance. Update the monetary and VAT totals before export.");
            }
            xml.LegalMonetaryTotal = declared.Copy();
            xml.TaxTotals = details.TaxTotals;
        }
        else
        {
            if (details?.TaxTotals.Count > 0)
                throw new InvalidOperationException("Supply LegalMonetaryTotal with declared TaxTotals.");
            CalculateTotals(xml, smallBusiness ? smallBusinessText : details?.ExemptionReason);
        }
        return xml;
    }

    private static void CalculateTotals(XmlInvoice xml, string? exemptionReason)
    {
        Amount Money(decimal value) => new() { Value = value, CurrencyID = xml.DocumentCurrencyCode };

        var lines = xml.InvoiceLines.Select(line =>
            (Category: line.Item.ClassifiedTaxCategory, Net: line.LineExtensionAmount.Value));
        var adjustments = xml.AllowanceCharges.Select(adjustment =>
            (Category: adjustment.TaxCategory ?? throw new InvalidOperationException("Document adjustments require a VAT category."),
             Net: adjustment.ChargeIndicator ? adjustment.AllowanceAmount.Value : -adjustment.AllowanceAmount.Value));
        var breakdown = new XmlVatBreakdown();
        foreach (var group in lines.Concat(adjustments).GroupBy(entry =>
            (Id: entry.Category.Id.Content, entry.Category.Percent, Scheme: entry.Category.TaxScheme.Id.Content)))
        {
            var basis = group.Sum(entry => entry.Net);
            var rate = group.Key.Percent ?? 0m;
            breakdown.TaxSubTotal.Add(new()
            {
                TaxableAmount = Money(basis),
                TaxAmount = Money(InvoiceMapperUtils.RoundAmount(basis * rate / 100m)),
                TaxCategory = new()
                {
                    Id = new() { Content = group.Key.Id },
                    Percent = rate,
                    TaxScheme = new() { Id = new() { Content = group.Key.Scheme } },
                    ExemptionReason = group.Key.Id == "E" ? exemptionReason : null
                }
            });
        }


        var lineTotal = xml.InvoiceLines.Sum(line => line.LineExtensionAmount.Value);
        var allowances = xml.AllowanceCharges.Where(a => !a.ChargeIndicator).Sum(a => a.AllowanceAmount.Value);
        var charges = xml.AllowanceCharges.Where(a => a.ChargeIndicator).Sum(a => a.AllowanceAmount.Value);
        var net = lineTotal - allowances + charges;
        breakdown.TaxAmount = Money(breakdown.TaxSubTotal.Sum(t => t.TaxAmount.Value));
        xml.TaxTotal = breakdown;
        var gross = net + breakdown.TaxAmount.Value;
        xml.LegalMonetaryTotal = new()
        {
            LineExtensionAmount = Money(lineTotal),
            SumOfAllowancesOnDocumentLevel = allowances == 0 ? null : Money(allowances),
            ChargeTotalAmount = charges == 0 ? null : Money(charges),
            TaxExclusiveAmount = Money(net),
            TaxInclusiveAmount = Money(gross),
            PayableAmount = Money(gross)
        };
    }

    /// <summary>
    /// Map SellerParty to Dto
    /// </summary>
    /// <param name="xmlParty"></param>
    /// <returns></returns>
    protected virtual IPartyBaseDto SellerPartyToDto(XmlParty xmlParty) => SellerPartyMapper.FromXml(xmlParty);

    /// <summary>
    /// Map SellerParty to Dto
    /// </summary>
    /// <param name="xmlParty"></param>
    /// <returns></returns>
    protected virtual IPartyBaseDto BuyerPartyToDto(XmlParty xmlParty) => BuyerPartyMapper.FromXml(xmlParty);

    /// <summary>
    /// Map SellerPartyToXml
    /// </summary>
    /// <param name="partyBaseDto"></param>
    /// <param name="invoiceBaseDto"></param>
    /// <returns></returns>
    protected virtual XmlParty SellerPartyToXml(IPartyBaseDto partyBaseDto, IInvoiceBaseDto invoiceBaseDto)
        => SellerPartyMapper.ToXml(partyBaseDto, invoiceBaseDto);

    /// <summary>
    /// Map BuyerPartyToXml
    /// </summary>
    /// <param name="partyBaseDto"></param>
    /// <returns></returns>
    protected virtual XmlParty BuyerPartyToXml(IPartyBaseDto partyBaseDto) => BuyerPartyMapper.ToXml(partyBaseDto);

    /// <summary>
    /// Map LineToDto
    /// </summary>
    /// <param name="xmlLine"></param>
    /// <returns></returns>
    protected virtual IInvoiceLineBaseDto LineToDto(XmlInvoiceLine xmlLine) => InvoiceLineMapper.FromXml(xmlLine);

    /// <summary>
    /// Map LineToXml
    /// </summary>
    /// <param name="dtoLine"></param>
    /// <param name="currencyId"></param>
    /// <param name="taxCategory"></param>
    /// <param name="taxScheme"></param>
    /// <param name="tax"></param>
    /// <returns></returns>
    protected virtual XmlInvoiceLine LineToXml(IInvoiceLineBaseDto dtoLine,
                                            string currencyId,
                                            string taxCategory,
                                            string taxScheme,
                                            decimal tax)
        => InvoiceLineMapper.ToXml(dtoLine, currencyId, taxCategory, taxScheme, tax);

    /// <summary>
    /// Map AdditionalDocumentReference to DTO
    /// </summary>
    /// <param name="xmlDoc"></param>
    /// <returns></returns>
    protected virtual IDocumentReferenceBaseDto AdditionalDocumentToDto(XmlAdditionalDocumentReference xmlDoc)
        => DocumentReferenceMapper.FromXml(xmlDoc);

    /// <summary>
    /// Map AdditionalDocumentReference to Xml
    /// </summary>
    /// <param name="docDto"></param>
    /// <returns></returns>
    protected virtual XmlAdditionalDocumentReference AdditionalDocumentToXml(IDocumentReferenceBaseDto docDto)
        => DocumentReferenceMapper.ToXml(docDto);

}
