using SGE.Application.DTOs.Quotation;
using SGE.Application.DTOs.Approval;

namespace SGE.Application.Interfaces.Services.Purchasing;

public interface IQuotationService
{
    Task<IEnumerable<QuotationDto>> GetAllAsync();

    Task<QuotationDto?> GetByIdAsync(Guid id);

    Task<QuotationDto> CreateAsync(CreateQuotationDto dto, Guid? userId = null);

    Task<QuotationDto?> UpdateAsync(
        Guid id,
        UpdateQuotationDto dto);

    Task<QuotationDto?> SetSupplierOfferFreightAsync(
        Guid quotationId,
        Guid supplierId,
        decimal freightValue);

    Task<bool> DeleteSupplierOfferAsync(Guid quotationId, Guid supplierId);


    Task<QuotationDto?> SubmitForApprovalAsync(Guid id);

    Task<QuotationDto?> SelectSupplierAsync(Guid quotationId, Guid supplierId);

    Task<QuotationApprovalResultDto?> ApproveAsync(Guid id, ApprovalDecisionDto dto);

    Task<QuotationDto?> RejectAsync(Guid id, ApprovalDecisionDto dto);

    Task<QuotationDto?> AddAttachmentAsync(Guid quotationId, Guid supplierId, string originalFileName, string filePath, string contentType, long fileSizeBytes, Guid uploadedByUserId, Guid? replaceAttachmentId = null);
    Task<(string FilePath, string FileName, string ContentType)?> GetAttachmentAsync(Guid quotationId, Guid attachmentId);
    Task<bool> DeleteAttachmentAsync(Guid quotationId, Guid attachmentId, Guid userId);
}
