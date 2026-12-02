using SGE.Domain.Entities.Purchasing;
using SGE.Application.Interfaces.Repositories.Base;

namespace SGE.Application.Interfaces.Repositories.Purchasing;

public interface IQuotationRepository : IGenericRepository<Quotation>
{
    Task<IEnumerable<Quotation>> GetAllWithApprovalsAsync();

    Task<Quotation?> GetByIdWithApprovalsAsync(Guid id);

    Task<bool> ExistsByNumberAsync(string number);

    Task<bool> ExistsForPurchaseRequestAsync(Guid purchaseRequestId);

    Task AddAttachmentAsync(QuotationAttachment attachment);

    Task<T> WithAttachmentLockAsync<T>(Guid quotationId, Func<Task<T>> operation);

    Task AddSupplierOfferAsync(QuotationSupplierOffer supplierOffer);

    void RemoveAttachment(QuotationAttachment attachment);
}
