using SGE.Application.Interfaces.Repositories.Purchasing;
using SGE.Domain.Entities.Purchasing;
using SGE.Persistence.Contexts;
using SGE.Persistence.Repositories.Base;
using Microsoft.EntityFrameworkCore;

namespace SGE.Persistence.Repositories.Purchasing;

public class QuotationRepository
    : GenericRepository<Quotation>, IQuotationRepository
{
    public QuotationRepository(SgeDbContext context)
        : base(context)
    {
    }

    public async Task<IEnumerable<Quotation>> GetAllWithApprovalsAsync()
    {
        return await _dbSet
            .Include(x => x.PurchaseRequest)
                .ThenInclude(x => x.RequestedByUser)
            .Include(x => x.CreatedByUser)
            .Include(x => x.FirstApprovedByUser)
            .Include(x => x.SecondApprovedByUser)
            .Include(x => x.Attachments)
            .Include(x => x.SupplierOffers)
            .ToListAsync();
    }

    public async Task<Quotation?> GetByIdWithApprovalsAsync(Guid id)
    {
        return await _dbSet
            .Include(x => x.PurchaseRequest)
                .ThenInclude(x => x.RequestedByUser)
            .Include(x => x.CreatedByUser)
            .Include(x => x.FirstApprovedByUser)
            .Include(x => x.SecondApprovedByUser)
            .Include(x => x.Attachments)
            .Include(x => x.SupplierOffers)
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<bool> ExistsByNumberAsync(string number)
    {
        return await _dbSet.IgnoreQueryFilters().AnyAsync(x => x.Number == number);
    }

    public async Task<bool> ExistsForPurchaseRequestAsync(Guid purchaseRequestId)
    {
        return await _dbSet.AnyAsync(x => x.PurchaseRequestId == purchaseRequestId);
    }

    public async Task AddAttachmentAsync(QuotationAttachment attachment) =>
        await _context.Set<QuotationAttachment>().AddAsync(attachment);

    public async Task<T> WithAttachmentLockAsync<T>(Guid quotationId, Func<Task<T>> operation)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        // Every upload locks the same quotation before checking its attachment count.
        // This also waits for concurrent status updates, including final approval.
        await _dbSet.FromSqlInterpolated($"SELECT * FROM quotations WHERE \"Id\" = {quotationId} FOR UPDATE")
            .AsNoTracking().ToListAsync();
        var result = await operation();
        await transaction.CommitAsync();
        return result;
    }

    public async Task AddSupplierOfferAsync(QuotationSupplierOffer supplierOffer) =>
        await _context.Set<QuotationSupplierOffer>().AddAsync(supplierOffer);

    public void RemoveAttachment(QuotationAttachment attachment) =>
        _context.Set<QuotationAttachment>().Remove(attachment);
}
