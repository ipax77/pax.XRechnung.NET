using pax.XRechnung.NET.XmlModels;

namespace pax.XRechnung.NET.BaseDtos;

/// <summary>
/// Base class for mapping AdditionalDocumentReference
/// </summary>
public abstract class DocumentReferenceMapperBase<T> where T : IDocumentReferenceBaseDto, new()
{
    /// <summary>
    /// Map From XML
    /// </summary>
    /// <param name="xmlDoc"></param>
    /// <returns></returns>
    public virtual IDocumentReferenceBaseDto FromXml(XmlAdditionalDocumentReference xmlDoc)
    {
        ArgumentNullException.ThrowIfNull(xmlDoc);
        var dto = new T
        {
            Id = xmlDoc.Id.Content,
            DocumentDescription = xmlDoc.DocumentDescription ?? string.Empty,
            MimeCode = xmlDoc.Attachment?.EmbeddedDocumentBinaryObject?.MimeCode ?? string.Empty,
            FileName = xmlDoc.Attachment?.EmbeddedDocumentBinaryObject?.FileName ?? string.Empty,
            Content = xmlDoc.Attachment?.EmbeddedDocumentBinaryObject?.Content ?? string.Empty,
        };
        if (dto is DocumentReferenceDetails details)
        {
            details.DocumentTypeCode = xmlDoc.DocumentTypeCode;
            details.SchemeIdentifier = xmlDoc.Id.SchemeIdentifier;
            details.ExternalReference = xmlDoc.Attachment?.ExternalReference;
        }
        return dto;
    }

    /// <summary>
    /// Map To XML
    /// </summary>
    /// <param name="docDto"></param>
    /// <returns></returns>
    public virtual XmlAdditionalDocumentReference ToXml(IDocumentReferenceBaseDto docDto)
    {
        ArgumentNullException.ThrowIfNull(docDto);
        var details = docDto as DocumentReferenceDetails;
        bool embedded = !string.IsNullOrEmpty(docDto.Content) || !string.IsNullOrEmpty(docDto.FileName)
            || !string.IsNullOrEmpty(docDto.MimeCode);
        return new()
        {
            Id = new() { Content = docDto.Id, SchemeIdentifier = details?.SchemeIdentifier },
            DocumentTypeCode = details?.DocumentTypeCode,
            DocumentDescription = string.IsNullOrEmpty(docDto.DocumentDescription) ? null : docDto.DocumentDescription,
            Attachment = !embedded && details?.ExternalReference is null ? null : new()
            {
                ExternalReference = details?.ExternalReference,
                EmbeddedDocumentBinaryObject = !embedded ? null : new()
                {
                    MimeCode = docDto.MimeCode,
                    FileName = docDto.FileName,
                    Content = docDto.Content
                }
            }
        };
    }
}
