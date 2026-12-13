using System.Xml.Linq;
using static pax.XRechnung.NET.CiiNames;

namespace pax.XRechnung.NET;

/// <summary>Namespace-aware CII document groups. Keep the original nodes for unmapped-field diagnostics.</summary>
internal sealed class CiiInvoiceXml
{
    internal XElement Root { get; }
    internal XElement Context { get; }
    internal XElement Header { get; }
    internal XElement Transaction { get; }
    internal XElement Agreement { get; }
    internal XElement? Delivery { get; }
    internal XElement Settlement { get; }

    internal CiiInvoiceXml(XElement root, bool v26)
    {
        Root = root;
        Context = Required(root, Rsm + "ExchangedDocumentContext");
        Header = Required(root, Rsm + "ExchangedDocument");
        Transaction = Required(root, Rsm + "SupplyChainTradeTransaction");
        Agreement = Required(Transaction, Ram + "ApplicableHeaderTradeAgreement");
        var delivery = Ram + "ApplicableHeaderTradeDelivery";
        Delivery = v26 ? Transaction.Element(delivery) : Required(Transaction, delivery);
        Settlement = Required(Transaction, Ram + "ApplicableHeaderTradeSettlement");
    }

    private static XElement Required(XElement parent, XName name) =>
        parent.Element(name) ?? throw new FormatException($"Missing {parent.Name.LocalName}/{name.LocalName}.");
}
