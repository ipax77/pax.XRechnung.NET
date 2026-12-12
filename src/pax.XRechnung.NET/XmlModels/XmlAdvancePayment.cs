namespace pax.XRechnung.NET.XmlModels;

/// <summary>Extended CII advance payment. Its declared taxes are independent of current invoice VAT.</summary>
public sealed class XmlAdvancePayment
{
    /// <summary>Amount already paid.</summary>
    public Amount PaidAmount { get; set; } = new();

    /// <summary>Receipt date.</summary>
    public XmlDate? ReceivedDate { get; set; }

    /// <summary>Tax declarations associated with this payment.</summary>
    public List<XmlAdvanceTax> Taxes { get; set; } = [];

    /// <summary>Original advance invoice.</summary>
    public XmlInvoiceDocumentReference? Invoice { get; set; }
}

/// <summary>Tax included in a declared advance payment.</summary>
public sealed class XmlAdvanceTax
{
    /// <summary>Declared amount.</summary>
    public Amount Amount { get; set; } = new();

    /// <summary>VAT category and rate.</summary>
    public XmlTaxCategory Category { get; set; } = new();
}
