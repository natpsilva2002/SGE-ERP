using SGE.Application.Interfaces.Repositories.Companies;
using SGE.Domain.Entities.Companies;
using Microsoft.EntityFrameworkCore;
using SGE.Persistence.Contexts;
using SGE.Persistence.Repositories.Base;
using Npgsql;

namespace SGE.Persistence.Repositories.Companies;

public class SupplierRepository : GenericRepository<Supplier>, ISupplierRepository
{
    public SupplierRepository(SgeDbContext context)
        : base(context)
    {
    }

    public async Task<bool> ExistsByDocumentAsync(string document, Guid? ignoredId = null)
    {
        return await _dbSet.FromSqlInterpolated($"""
            SELECT * FROM suppliers
            WHERE regexp_replace("Document", '[^0-9]', '', 'g') = {document}
            """)
            .AnyAsync(x => !ignoredId.HasValue || x.Id != ignoredId.Value);
    }

    public override async Task SaveChangesAsync()
    {
        try
        {
            await base.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_suppliers_Document" })
        {
            // New and edited documents are normalized by SupplierService. The existing
            // unique index arbitrates concurrent requests without a schema/data migration.
            throw new InvalidOperationException(Supplier.DuplicateDocumentMessage, exception);
        }
    }
}
