using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

/// <summary>
/// Invoice Party Mapper
/// </summary>
public abstract class InvoiceBuyerPartyMapperBase<T> where T : IPartyBaseDto, new()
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
    public virtual XmlParty ToXml(IPartyBaseDto partyBaseDto)
    {
        ArgumentNullException.ThrowIfNull(partyBaseDto);
        return PartyMapper.ToXml(partyBaseDto, seller: false);
    }
}
