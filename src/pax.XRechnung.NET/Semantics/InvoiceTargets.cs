namespace pax.XRechnung.NET;

#pragma warning disable CS1591

/// <summary>One supported combination of specification, profile, syntax and local rules.</summary>
public sealed class InvoiceTarget
{
    internal InvoiceTarget(InvoiceFormat format, string version, string specification, string binding, string? bundle)
    {
        Format = format;
        Version = version;
        SpecificationId = specification;
        SyntaxBinding = binding;
        ValidationBundleId = bundle;
    }

    public InvoiceFormat Format { get; }
    public string Version { get; }
    public string SpecificationId { get; }
    public string SyntaxBinding { get; }
    public string? ValidationBundleId { get; }
    public bool IsPreview => ValidationBundleId is null;
    public bool IsXRechnung => Format is InvoiceFormat.XRechnungUbl or InvoiceFormat.XRechnungCii;
    public bool IsUbl => Format == InvoiceFormat.XRechnungUbl;
    internal bool Is26 => !IsXRechnung && Version == "2.6";
    public override string ToString() => $"{Format} {Version}";
}

// Nested names keep the version and binding visible at the call site.
#pragma warning disable CA1034, CA1724
public static class InvoiceTargets
{
    public static class XRechnung
    {
        public static class V302
        {
            private const string Bundle = "KoSIT-2026-08-31";
            public static InvoiceTarget Ubl { get; } = new(InvoiceFormat.XRechnungUbl, "3.0.2",
                InvoiceLocalValidator.CustomizationId, "UBL 2.1", Bundle);
            public static InvoiceTarget Cii { get; } = new(InvoiceFormat.XRechnungCii, "3.0.2",
                InvoiceLocalValidator.CustomizationId, "CII D16B", Bundle);
        }

        /// <summary>Field metadata only. No production XML until the final artifacts are pinned.</summary>
        public static class V400Preview
        {
            private const string Id = "urn:cen.eu:en16931:2026#compliant#urn:xeinkauf.de:kosit:xrechnung_4.0";
            public static InvoiceTarget Ubl { get; } = new(InvoiceFormat.XRechnungUbl, "4.0-preview", Id, "UBL preview", null);
            public static InvoiceTarget Cii { get; } = new(InvoiceFormat.XRechnungCii, "4.0-preview", Id, "CII preview", null);
        }
    }

    public static class Zugferd
    {
        public static class V233
        {
            private static InvoiceTarget Target(InvoiceFormat format, string id) =>
                new(format, "2.3.3", id, "CII D22B", "Factur-X 1.07.3");
            public static InvoiceTarget Basic { get; } = Target(InvoiceFormat.ZugferdBasic, CiiNames.Basic);
            public static InvoiceTarget En16931 { get; } = Target(InvoiceFormat.ZugferdEn16931, CiiNames.Guideline);
            public static InvoiceTarget Extended { get; } = Target(InvoiceFormat.ZugferdExtended, CiiNames.Extended);
        }

        public static class V26
        {
            private static InvoiceTarget Target(InvoiceFormat format, string id) =>
                new(format, "2.6", id, "CII D25A-1", "Factur-X 1.10.0");
            public static InvoiceTarget Basic { get; } = Target(InvoiceFormat.ZugferdBasic, CiiNames.Basic);
            public static InvoiceTarget En16931 { get; } = Target(InvoiceFormat.ZugferdEn16931, CiiNames.Guideline);
            public static InvoiceTarget Extended { get; } = Target(InvoiceFormat.ZugferdExtended, CiiNames.Extended);
        }
    }

    internal static readonly InvoiceTarget[] Known =
    [
        XRechnung.V302.Ubl, XRechnung.V302.Cii, XRechnung.V400Preview.Ubl, XRechnung.V400Preview.Cii,
        Zugferd.V233.Basic, Zugferd.V233.En16931, Zugferd.V233.Extended,
        Zugferd.V26.Basic, Zugferd.V26.En16931, Zugferd.V26.Extended
    ];
}
