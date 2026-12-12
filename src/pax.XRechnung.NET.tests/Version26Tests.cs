using System.Security.Cryptography;
using System.Xml.Linq;

namespace pax.XRechnung.NET.tests;

[TestClass]
public sealed class Version26Tests
{
    internal static string Fixture(string name)
    {
        using var stream = typeof(Version26Tests).Assembly.GetManifestResourceStream("v26/" + name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [TestMethod]
    public void Manifest()
    {
        var lines = Fixture("rules.sha256").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(18, lines);
        foreach (var line in lines)
        {
            using var stream = typeof(InvoiceTarget).Assembly.GetManifestResourceStream(
                "pax.XRechnung.NET.Resources.Zugferd.2.6." + line[66..].TrimEnd())!;
            Assert.AreEqual(line[..64], Convert.ToHexStringLower(SHA256.HashData(stream)), line);
        }
    }

    public static IEnumerable<object[]> Examples()
    {
        foreach (var line in Fixture("manifest.sha256").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            yield return [Path.GetFileName(line[66..].TrimEnd()), line[..64]];
    }

    [TestMethod]
    [DataRow("BASIC_Einfach.xml")]
    [DataRow("E05_01_Einfach.xml")]
    [DataRow("X10_01_Kleinunternehmer_ohneUStId.xml")]
    public void EmptyDeliveryIsAcceptedAndOmittedOnReexport(string name)
    {
        var target = Target(name);
        var xml = XElement.Parse(Fixture(name));
        var delivery = xml.GetNamespaceOfPrefix("ram")! + "ApplicableHeaderTradeDelivery";
        xml.Descendants(delivery).Single().RemoveNodes();
        var read = InvoiceReader.ReadModel(xml.ToString(), target);
        Assert.IsNotNull(read.Model, string.Join("\n", read.Diagnostics));
        Assert.IsNull(read.Model.Delivery);
        if (target == InvoiceTargets.Zugferd.V26.En16931)
            Assert.IsTrue(read.Diagnostics.Any(d => d.RuleId == "PEPPOL-EN16931-R008" && d.Severity == "warning"));

        var result = InvoiceWriter.Export(read.Model, target);
        Assert.IsNotNull(result.Xml, string.Join("\n", result.Diagnostics));
        Assert.IsEmpty(XElement.Parse(result.Xml).Descendants(delivery));
        Assert.AreEqual(read.Model, InvoiceReader.ReadModel(result.Xml, target).Model);
    }

    private static InvoiceTarget Target(string name) => name[0] switch
    {
        'B' => InvoiceTargets.Zugferd.V26.Basic,
        'E' => InvoiceTargets.Zugferd.V26.En16931,
        _ => InvoiceTargets.Zugferd.V26.Extended
    };

    [TestMethod]
    [DynamicData(nameof(Examples))]
    public void OfficialExamples(string name, string hash)
    {
        using var stream = typeof(Version26Tests).Assembly.GetManifestResourceStream("v26/" + name)!;
        Assert.AreEqual(hash, Convert.ToHexStringLower(SHA256.HashData(stream)), name);
        var target = Target(name);
        var read = InvoiceReader.ReadModel(Fixture(name), target);
        Assert.IsTrue(read.Validation?.IsValid, string.Join("\n", read.Diagnostics));
        if (name[0] == 'X' && name[..6] is not ("X10_01" or "X13_01"))
        {
            Assert.IsNull(read.Model);
            var expected = name[..6] switch
            {
                "X02_01" or "X17_01" or "X20_01" => "/AssociatedDocumentLineDocument/ParentLineID",
                "X03_01" => "Missing IncludedSupplyChainTradeLineItem/SpecifiedLineTradeAgreement.",
                "X18_01" => "Missing SpecifiedLineTradeSettlement/ApplicableTradeTax.",
                "X05_01" or "X05_02" or "X05_03" => "/ApplicableTradePaymentDiscountTerms/BasisAmount",
                "X09_01" => "/BuyerOrderReferencedDocument/IssuerAssignedID",
                "X11_01" or "X14_01" or "X19_01" => "/TestIndicator/Indicator",
                _ => "/ExchangedDocument/Name"
            };
            Assert.IsTrue(read.Diagnostics.Any(d => d.Path.EndsWith(expected, StringComparison.Ordinal) ||
                d.Message == expected), name);
            return;
        }

        Assert.IsNotNull(read.Model, name);
        var write = InvoiceWriter.Export(read.Model, target);
        Assert.IsNotNull(write.Xml, string.Join("\n", write.Diagnostics));
        var again = InvoiceReader.ReadModel(write.Xml, target);
        Assert.AreEqual(read.Model, again.Model, name);
    }
}
