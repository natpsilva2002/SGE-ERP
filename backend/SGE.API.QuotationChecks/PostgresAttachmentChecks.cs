using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SGE.Application.Interfaces.Repositories.Purchasing;
using SGE.Application.Services.Purchasing;
using SGE.Domain.Entities.Administration;
using SGE.Domain.Entities.Companies;
using SGE.Domain.Entities.Purchasing;
using SGE.Persistence.Contexts;
using SGE.Persistence.Repositories.Purchasing;

internal static class PostgresAttachmentChecks
{
    public static async Task Run(string connection)
    {
        if (new NpgsqlConnectionStringBuilder(connection).Database != "sge_attachment_checks")
            throw new Exception("Only a fresh, isolated sge_attachment_checks database is allowed.");
        var options = new DbContextOptionsBuilder<SgeDbContext>().UseNpgsql(connection).Options;
        var company = new Company("Check", "Check", "", "", "");
        var work = new Work(null, "CHECK", "Check", null, DateTime.UtcNow);
        var role = new Role("Administrador", "Local test");
        var user = new User("Local", "Check", "local@example.invalid", "unused", role.Id);
        var supplier = new Supplier(null, "Local", "Local", "", "", "", "", "", "", null, "", "", "", "");
        var request = new PurchaseRequest(company.Id, work.Id, user.Id, "REQ-CHECK", "Synthetic local data");
        var quotation = new Quotation(request.Id, "QUO-RACE-CHECK");
        var legacy = new Quotation(request.Id, "QUO-LEGACY-CHECK");
        var finalRace = new Quotation(request.Id, "QUO-APPROVAL-CHECK");
        await using (var setup = new SgeDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
            Require(!await setup.Quotations.AnyAsync() && !await setup.Users.AnyAsync(), "A fresh local test container is required.");
            setup.AddRange(company, work, role, user, supplier, request, quotation, legacy, finalRace);
            setup.AddRange(
                new QuotationAttachment(legacy.Id, supplier.Id, "old-1.pdf", "local-check/old-1.pdf", "application/pdf", 3, user.Id),
                new QuotationAttachment(legacy.Id, supplier.Id, "old-2.pdf", "local-check/old-2.pdf", "application/pdf", 3, user.Id));
            await setup.SaveChangesAsync();
        }

        // Independent request contexts start together; the real repository transaction
        // must allow exactly one attachment, even without a new database constraint.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 8).Select(async i =>
        {
            await using var db = new SgeDbContext(options);
            await gate.Task;
            return await Attempt(db, quotation.Id, i);
        }).ToArray();
        gate.SetResult();
        var results = await Task.WhenAll(attempts).WaitAsync(TimeSpan.FromSeconds(30));
        Require(results.Count(x => x) == 1, "Eight concurrent uploads must have exactly one winner.");

        await using (var verify = new SgeDbContext(options))
        {
            var saved = await new QuotationRepository(verify).GetByIdWithApprovalsAsync(quotation.Id);
            Require(saved!.Attachments.Count == 1, "The database must contain only one attachment.");
            Require(!await Attempt(verify, legacy.Id, 99), "Historical multiple attachments cannot accept a third.");
        }
        await using (var verify = new SgeDbContext(options))
        {
            var old = await new QuotationRepository(verify).GetByIdWithApprovalsAsync(legacy.Id);
            Require(old!.Attachments.Select(x => x.FilePath).Order().SequenceEqual(new[] { "local-check/old-1.pdf", "local-check/old-2.pdf" }), "Historical files must remain unchanged.");
        }

        // Simulate the final approval holding the quotation UPDATE row lock.
        // The upload must wait, then observe the approved status and reject.
        await using (var approval = new SgeDbContext(options))
        await using (var transaction = await approval.Database.BeginTransactionAsync())
        {
            await approval.Database.ExecuteSqlInterpolatedAsync($"UPDATE quotations SET \"Status\" = {(int)SGE.Domain.Enums.QuotationStatus.Approved} WHERE \"Id\" = {finalRace.Id}");
            await using var upload = new SgeDbContext(options);
            var attempt = Attempt(upload, finalRace.Id, 100);
            await Task.Delay(150);
            Require(!attempt.IsCompleted, "Upload must wait for the approval transaction.");
            await transaction.CommitAsync();
            Require(!await attempt.WaitAsync(TimeSpan.FromSeconds(10)), "Final approval must block the waiting upload.");
        }
        Console.WriteLine("PASS: real PostgreSQL: eight simultaneous uploads yield one file; legacy multiple files unchanged; final approval blocks waiting upload. No migration or production data used.");

        async Task<bool> Attempt(SgeDbContext db, Guid quotationId, int number)
        {
            var items = Stub<IQuotationItemRepository>.Create((name, _) => name == "GetAllAsync"
                ? Task.FromResult<IEnumerable<QuotationItem>>([new(quotationId, Guid.NewGuid(), supplier.Id, 1m, 1m, 1)])
                : throw new Exception(name));
            var service = new QuotationService(new QuotationRepository(db), null!, null!, items,
                null!, null!, null!, null!, null!, NullLogger<QuotationService>.Instance);
            try
            {
                await service.AddAttachmentAsync(quotationId, supplier.Id, $"file-{number}.pdf", $"local-check/{number}.pdf", "application/pdf", 3, user.Id);
                return true;
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("ja possui um anexo") || ex.Message.Contains("aprovacao final"))
            {
                return false;
            }
        }
    }

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
    }
}
