using System.Xml.Linq;

namespace pax.XRechnung.NET;

internal static class CiiNames
{
    internal const string Guideline = "urn:cen.eu:en16931:2017";
    internal const string Basic = Guideline + "#compliant#urn:factur-x.eu:1p0:basic";
    internal const string Extended = Guideline + "#conformant#urn:factur-x.eu:1p0:extended";

    internal static string? Profile(System.Xml.XmlElement? root) =>
        root?.LocalName == "CrossIndustryInvoice" && root.NamespaceURI == Rsm.NamespaceName
            ? root["ExchangedDocumentContext", Rsm.NamespaceName]?["GuidelineSpecifiedDocumentContextParameter", Ram.NamespaceName]?
                ["ID", Ram.NamespaceName]?.InnerText
            : null;

    internal static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    internal static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    internal static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";
    internal static readonly XNamespace Qdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100";
}
