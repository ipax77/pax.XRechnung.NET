using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

/// <summary>
/// Invoice Party Mapper
/// </summary>
public abstract class InvoiceSellerPartyMapperBase<T> where T : IPartyBaseDto, new()
{
    /// <summary>
    /// Map XmlParty to IPartyBaseDto
    /// </summary>
    public virtual IPartyBaseDto FromXml(XmlParty xmlParty)
    {
        ArgumentNullException.ThrowIfNull(xmlParty);
        return PartyMapper.FromXml<T>(xmlParty);
    }

    /// <summary>
    /// Map IPartyBaseDto to XmlParty
    /// </summary>
    public virtual XmlParty ToXml(IPartyBaseDto partyBaseDto, IInvoiceBaseDto invoiceBaseDto)
    {
        ArgumentNullException.ThrowIfNull(partyBaseDto);
        ArgumentNullException.ThrowIfNull(invoiceBaseDto);
        return PartyMapper.ToXml(partyBaseDto, seller: true);
    }
}
