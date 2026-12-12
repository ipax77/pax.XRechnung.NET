using System.Security.Cryptography;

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
    [DynamicData(nameof(Examples))]
    public void OfficialExamples(string name, string hash)
    {
        using var stream = typeof(Version26Tests).Assembly.GetManifestResourceStream("v26/" + name)!;
        Assert.AreEqual(hash, Convert.ToHexStringLower(SHA256.HashData(stream)), name);
        var target = name[0] switch
        {
            'B' => InvoiceTargets.Zugferd.V26.Basic,
            'E' => InvoiceTargets.Zugferd.V26.En16931,
            _ => InvoiceTargets.Zugferd.V26.Extended
        };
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
