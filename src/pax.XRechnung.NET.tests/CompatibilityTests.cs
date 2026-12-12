using pax.XRechnung.NET.Invoicing;
using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace pax.XRechnung.NET.tests;

[TestClass]
public sealed class CompatibilityTests
{
    private static Stream Resource(string name) =>
        typeof(CompatibilityTests).Assembly.GetManifestResourceStream(name == "EN16931_Einfach.xml" ? "zugferd-invoice.xml" : name)
        ?? throw new FileNotFoundException(name);

    private static IEnumerable<object[]> Examples(string profile)
    {
        using var manifest = new StreamReader(Resource("examples.sha256"));
        while (manifest.ReadLine() is { } line)
        {
            var name = Path.GetFileName(line[66..]);
            if (name.StartsWith(profile + "_", StringComparison.Ordinal))
                yield return [name, line[..64]];
        }
    }

    private static string Original(string name, string hash)
    {
        using var stream = Resource(name);
        Assert.AreEqual(hash, Convert.ToHexStringLower(SHA256.HashData(stream)), name);
        stream.Position = 0;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static IEnumerable<object[]> Comfort => Examples("EN16931");

    [TestMethod]
    [DynamicData(nameof(Comfort))]
    public void ComfortExample(string name, string hash)
    {
        var xml = Original(name, hash);
        var read = ZugferdXmlReader.Read(xml);
        var semantic = InvoiceReader.ReadModel(xml, InvoiceTargets.Zugferd.V233.En16931);
        Assert.AreEqual(read.IsSuccess, semantic.IsSuccess);
        Valid(read.Validation, "original");
        string[] blocked = name switch
        {
            "EN16931_1_Teilrechnung.xml" => ["4"],
            "EN16931_Kraftfahrversicherung_Bruttopreise.xml" => ["1", "2"],
            "EN16931_Sachversicherung_berechneter_Steuersatz.xml" => ["1"],
            _ => []
        };
        if (blocked.Length > 0)
        {
            Assert.IsNull(read.Invoice);
            CollectionAssert.AreEqual(blocked.Select(id => $"BG-25[{id}]").ToArray(), read.Diagnostics.Select(d => d.Path).ToArray());
            foreach (var diagnostic in read.Diagnostics) Assert.Contains("BT-131", diagnostic.Message);
            return;
        }
        Assert.IsTrue(read.IsSuccess, "mapping " + string.Join(", ", read.Diagnostics));
        var output = ZugferdXmlWriter.Serialize(read.Invoice!);
        Assert.AreEqual(output, InvoiceWriter.Export(semantic.Model!, InvoiceTargets.Zugferd.V233.En16931).Xml);
        Valid(ZugferdXmlValidator.Validate(output), "output");
        var again = ZugferdXmlReader.Read(output);
        Assert.IsTrue(again.IsSuccess, "re-import " + string.Join(", ", again.Diagnostics));
        CompareTerms(xml, output);
        CompareTerms(output, ZugferdXmlWriter.Serialize(again.Invoice!));
    }

    public static IEnumerable<object[]> Basic => Examples("BASIC");
    public static IEnumerable<object[]> Extended => Examples("EXTENDED");
    public static IEnumerable<object[]> OlderXRechnung => Examples("XRECHNUNG");
    public static IEnumerable<object[]> Kosit
    {
        get
        {
            using var manifest = new StreamReader(Resource("kosit.sha256"));
            while (manifest.ReadLine() is { } line)
                yield return [Path.GetFileName(line[66..]), line[..64]];
        }
    }

    [TestMethod]
    [DataRow("cii.sha256", "pax.XRechnung.NET.Resources.Schematrons.XRechnung-2026-08-31.", 6)]
    [DataRow("profiles.sha256", "pax.XRechnung.NET.Resources.Zugferd.2.3.3.", 12)]
    public void EmbeddedProfileResources(string manifestName, string prefix, int count)
    {
        using var manifest = new StreamReader(Resource(manifestName));
        var assembly = typeof(InvoiceReader).Assembly;
        int verified = 0;
        while (manifest.ReadLine() is { } line)
        {
            var name = manifestName == "cii.sha256" ? Path.GetFileName(line[66..]) : line[66..];
            using var stream = assembly.GetManifestResourceStream(prefix + name);
            Assert.IsNotNull(stream, name);
            Assert.AreEqual(line[..64], Convert.ToHexStringLower(SHA256.HashData(stream)), name);
            verified++;
        }
        Assert.AreEqual(count, verified);
        Assert.IsFalse(assembly.GetManifestResourceNames().Any(n => n.Contains("Examples/", StringComparison.Ordinal)
            || n.EndsWith("-INVOICE_uncefact.xml", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void FixtureCounts()
    {
        Assert.AreEqual(22, Comfort.Count());
        Assert.AreEqual(3, Basic.Count());
        Assert.AreEqual(6, Extended.Count());
        Assert.AreEqual(5, Kosit.Count());
        Assert.AreEqual(3, OlderXRechnung.Count());
        Assert.AreEqual(32, Ubl.Count());
    }

    [TestMethod]
    [DynamicData(nameof(Basic))]
    public void BasicExample(string name, string hash) => ProfileRoundTrip(Original(name, hash), InvoiceFormat.ZugferdBasic);

    [TestMethod]
    [DynamicData(nameof(Extended))]
    public void ExtendedExample(string name, string hash)
    {
        var xml = Original(name, hash);
        if (name == "EXTENDED_Projektabschlussrechnung.xml")
        {
            var model = ProfileRoundTrip(xml, InvoiceFormat.ZugferdExtended);
            Assert.HasCount(4, model.AdvancePayments);
            foreach (var target in new[] { InvoiceFormat.ZugferdEn16931, InvoiceFormat.XRechnungUbl })
                Assert.Throws<NotSupportedException>(() => InvoiceWriter.Serialize(model, target));
            return;
        }
        var result = InvoiceReader.Read(xml);
        Valid(result.Validation, "original");
        Assert.AreEqual(InvoiceFormat.ZugferdExtended, result.Format);
        Assert.IsNull(result.Invoice);
        var field = name switch
        {
            "EXTENDED_Fremdwaehrung.xml" => "TaxApplicableTradeCurrencyExchange/ConversionRate",
            "EXTENDED_InnergemeinschLieferungMehrereBestellungen.xml" => "BuyerOrderReferencedDocument/IssuerAssignedID",
            "EXTENDED_Kostenrechnung.xml" => "InvoiceeTradeParty/GlobalID",
            "EXTENDED_Rechnungskorrektur.xml" or "EXTENDED_Warenrechnung.xml" => "SpecifiedLineTradeDelivery/PackageQuantity",
            _ => throw new AssertFailedException(name)
        };
        Assert.IsTrue(result.Diagnostics.Any(d => d.Path.EndsWith(field, StringComparison.Ordinal) &&
            d.Message.Contains("cannot be represented", StringComparison.Ordinal)), field);
    }

    [TestMethod]
    [DynamicData(nameof(OlderXRechnung))]
    public void KositRejectsMultipleContactNames(string name, string hash)
    {
        var result = InvoiceReader.Read(Original(name, hash));
        Assert.AreEqual(InvoiceFormat.XRechnungCii, result.Format);
        Assert.IsNull(result.Invoice);
        Assert.IsTrue(result.Validation.Validations.Any(f => f.Code == "CII-SR-465" && f.RuleSeverity == "error"));
    }

    [TestMethod]
    [DynamicData(nameof(Kosit))]
    public void XRechnungExample(string name, string hash)
    {
        var xml = Original(name, hash);
        if (name.StartsWith("03.04a", StringComparison.Ordinal))
        {
            var result = InvoiceReader.Read(xml);
            Valid(result.Validation, "original");
            Assert.IsNull(result.Invoice);
            CollectionAssert.AreEqual(new[] { "BG-25[2]", "BG-25[3]" }, result.Diagnostics.Select(d => d.Path).ToArray());
            Assert.IsTrue(result.Diagnostics.All(d => d.Message.Contains("BT-131", StringComparison.Ordinal)));
            return;
        }
        ProfileRoundTrip(xml, InvoiceFormat.XRechnungCii);
    }

    private static XmlModels.XmlInvoice ProfileRoundTrip(string xml, InvoiceFormat format)
    {
        var read = InvoiceReader.Read(xml);
        Assert.AreEqual(format, read.Format);
        Valid(read.Validation, "original");
        Assert.IsTrue(read.IsSuccess, string.Join(", ", read.Diagnostics));
        var output = InvoiceWriter.Serialize(read.Invoice!, format);
        var again = InvoiceReader.Read(output);
        Assert.AreEqual(format, again.Format);
        Valid(again.Validation, "output");
        Assert.IsTrue(again.IsSuccess, string.Join(", ", again.Diagnostics));
        CompareTerms(xml, output);
        return again.Invoice!;
    }

    public static IEnumerable<object[]> Ubl => LocalValidationTests.InvoiceResources
        .Where(r => ((string)r[0]).EndsWith("-INVOICE_ubl.xml", StringComparison.Ordinal));

    [TestMethod]
    [DynamicData(nameof(Ubl))]
    public void StandardUblBothDirections(string resource)
    {
        using var source = new StreamReader(Resource(resource));
        var xml = source.ReadToEnd();
        var original = InvoiceReader.Read(xml);
        Assert.AreEqual(InvoiceFormat.XRechnungUbl, original.Format);
        Valid(original.Validation, "original");
        Assert.IsTrue(original.IsSuccess, string.Join(", ", original.Diagnostics));
        var model = original.Invoice!;
        var snapshot = InvoiceReader.ReadModel(xml).Model!;
        if (resource.Contains(".01.21a-", StringComparison.Ordinal))
        {
            var issue = ZugferdXmlWriter.CheckConversion(model).Single();
            Assert.AreEqual("BT-48", issue.Path);
            Assert.Contains("buyer VAT registration", issue.Message);
            return;
        }
        string[] blocked = resource.Split(".standard.")[1].Split('-')[0] switch
        {
            "03.01a" => ["BG-25[3.3]"],
            "03.04a" => ["BG-25[2]", "BG-25[3]"],
            "03.05a" => ["BG-25[2]"],
            _ => []
        };
        if (blocked.Length > 0)
        {
            var semanticIssues = InvoiceReader.ReadModel(xml).Diagnostics.Where(d => d.Term == "BT-131").ToArray();
            Assert.IsTrue(semanticIssues.All(d => d.Stage == InvoiceStage.Semantic && d.Severity == "warning"));
            CollectionAssert.AreEqual(blocked, semanticIssues.Select(d => d.Path).ToArray());
            var diagnostics = ZugferdXmlWriter.CheckConversion(model);
            CollectionAssert.AreEqual(blocked, diagnostics.Select(d => d.Path).ToArray());
            Assert.IsTrue(diagnostics.All(d => d.Message.Contains("BT-131", StringComparison.Ordinal)));
            Assert.Throws<NotSupportedException>(() => InvoiceWriter.Serialize(model, InvoiceFormat.ZugferdEn16931));
            return;
        }
        foreach (var target in new[] { InvoiceFormat.ZugferdEn16931, InvoiceFormat.XRechnungCii })
        {
            var cii = InvoiceWriter.Serialize(model, target);
            var selected = target == InvoiceFormat.XRechnungCii
                ? InvoiceTargets.XRechnung.V302.Cii : InvoiceTargets.Zugferd.V233.En16931;
            var semantic = InvoiceWriter.Export(snapshot, selected);
            Assert.AreEqual(cii, semantic.Xml, resource);
            var back = InvoiceReader.ReadModel(cii, selected);
            Assert.IsNotNull(back.Model);
            var ubl = InvoiceWriter.Export(back.Model, InvoiceTargets.XRechnung.V302.Ubl);
            Assert.IsNotNull(ubl.Xml, resource);
            CompareTerms(xml, ubl.Xml);
            var mapped = InvoiceReader.Read(cii);
            Assert.AreEqual(target, mapped.Format);
            Assert.IsTrue(mapped.IsSuccess, string.Join(", ", mapped.Diagnostics));
            var returned = InvoiceWriter.Serialize(mapped.Invoice!, InvoiceFormat.XRechnungUbl);
            var again = InvoiceReader.Read(returned);
            Assert.IsTrue(again.IsSuccess);
            Assert.AreEqual(model.LegalMonetaryTotal.PayableAmount.Value, again.Invoice!.LegalMonetaryTotal.PayableAmount.Value);
            CompareTerms(xml, returned);
        }
    }

    [TestMethod]
    public void ProfileBoundariesAndUntrustedXml()
    {
        using var source = new StreamReader(Resource("01.01a-INVOICE_uncefact.xml"));
        var xml = source.ReadToEnd();
        var model = InvoiceReader.Read(xml).Invoice!;
        model.BuyerReference = "";
        model.BuyerParty.Party.EndpointId.Content = "";
        var comfort = InvoiceWriter.Serialize(model, InvoiceFormat.ZugferdEn16931);
        Assert.Throws<NotSupportedException>(() => InvoiceWriter.Serialize(model, InvoiceFormat.XRechnungCii));
        Assert.Throws<NotSupportedException>(() => InvoiceWriter.Serialize(model, InvoiceFormat.ZugferdBasic));
        Assert.IsFalse(InvoiceReader.Validate(comfort, InvoiceFormat.XRechnungCii).IsValid);
        var invalid = XDocument.Parse(xml);
        XNamespace ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
        invalid.Descendants(ram + "BuyerReference").Remove();
        invalid.Descendants(ram + "URIUniversalCommunication").Remove();
        var result = InvoiceReader.Read(invalid.ToString());
        Assert.IsNull(result.Invoice);
        Assert.IsTrue(result.Validation.Validations.Any(f => f.Code == "BR-DE-15"));
        Assert.IsTrue(result.Validation.Validations.Any(f => f.Code is "PEPPOL-EN16931-R010" or "PEPPOL-EN16931-R020"));
        foreach (var unsupported in new[] { "<bad", "<!DOCTYPE x><x/>", "<Invoice/>",
            comfort.Replace("urn:cen.eu:en16931:2017", "urn:factur-x.eu:1p0:minimum", StringComparison.Ordinal),
            comfort.Replace("CrossIndustryInvoice:100", "CrossIndustryInvoice:99", StringComparison.Ordinal) })
        {
            var rejected = InvoiceReader.Read(unsupported);
            Assert.IsFalse(rejected.IsSuccess);
            Assert.IsNull(rejected.Format);
            Assert.IsNotNull(rejected.Validation.Error);
        }
    }

    private static void Valid(InvoiceValidationResult result, string stage) =>
        Assert.IsTrue(result.IsValid, stage + " " + result.Error + string.Join(", ", result.Validations.Select(f => f.Message)));

    // Compare each repeated group in context, retaining identifier spelling, attributes and order.
    private static IEnumerable<string> Terms(XElement e, string path = "")
    {
        path += "/" + e.Name.LocalName;
        if (e.HasElements)
        {
            foreach (var child in e.Elements())
                foreach (var term in Terms(child, path)) yield return term;
            yield break;
        }
        if (string.IsNullOrWhiteSpace(e.Value) && !e.HasAttributes) yield break;
        var name = e.Name.LocalName;
        var value = name.EndsWith("Amount", StringComparison.Ordinal) || name.EndsWith("Percent", StringComparison.Ordinal)
            || name is "BilledQuantity" or "BasisQuantity" or "InvoicedQuantity" or "BaseQuantity" or "MultiplierFactorNumeric" ? ((decimal)e).ToString("G29", CultureInfo.InvariantCulture) : e.Value;
        // UBL uses any non-VAT scheme marker for BT-32. The CII code for that role is FC.
        if (path.EndsWith("/PartyTaxScheme/TaxScheme/ID", StringComparison.Ordinal) && value is "???" or "ID")
            value = "FC";
        var attributes = e.Attributes().Where(a => !a.IsNamespaceDeclaration).OrderBy(a => a.Name.ToString(), StringComparer.Ordinal);
        yield return path + string.Join(",", attributes) + "=" + value;
    }

    private static void CompareTerms(string source, string output)
    {
        var expected = Terms(XElement.Parse(source)).ToArray();
        var actual = Terms(XElement.Parse(output)).ToArray();
        for (int i = 0; i < Math.Min(expected.Length, actual.Length); i++)
            Assert.AreEqual(expected[i], actual[i], $"term {i}");
        Assert.AreEqual(expected.Length, actual.Length);
    }
}
