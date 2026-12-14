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
        var otherSupplier = new Supplier(null, "Outro", "Outro", "00000000001", "", "", "", "", "", null, "", "", "", "");
        var buyerRole = new Role("Compras", "Local test");
        var buyer = new User("Compras", "Check", "buyer@example.invalid", "unused", buyerRole.Id);
        var legacyRequest = new PurchaseRequest(company.Id, work.Id, user.Id, "REQ-LEGACY", "Synthetic local data");
        var finalRequest = new PurchaseRequest(company.Id, work.Id, user.Id, "REQ-FINAL", "Synthetic local data");
        var quotation = new Quotation(request.Id, "QUO-RACE-CHECK") { CreatedBy = buyer.Id };
        var legacy = new Quotation(legacyRequest.Id, "QUO-LEGACY-CHECK");
        var finalRace = new Quotation(finalRequest.Id, "QUO-APPROVAL-CHECK");
        await using (var setup = new SgeDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
            Require(!await setup.Quotations.AnyAsync() && !await setup.Users.AnyAsync(), "A fresh local test container is required.");
            setup.AddRange(company, work, role, user, buyerRole, buyer, supplier, otherSupplier,
                request, legacyRequest, finalRequest, quotation, legacy, finalRace);
            var historical = new QuotationAttachment(legacy.Id, supplier.Id, "old-1.pdf",
                "local-check/old-1.pdf", "application/pdf", 3, user.Id);
            historical.Archive(user.Id);
            setup.AddRange(historical,
                new QuotationAttachment(legacy.Id, supplier.Id, "old-2.pdf", "local-check/old-2.pdf",
                    "application/pdf", 3, user.Id));
            await setup.SaveChangesAsync();
        }

        // The row lock and partial unique index permit one current attachment per supplier.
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
            Require(saved!.Attachments.Count == 1, "A supplier must have exactly one current attachment.");
            Require(await Attempt(verify, quotation.Id, 98, otherSupplier.Id), "A second supplier can upload independently.");
            var current = saved.Attachments.Single(x => x.SupplierId == supplier.Id);
            Require(await Attempt(verify, quotation.Id, 99, supplier.Id, current.Id), "Current attachment can be replaced.");
            Require(saved.Attachments.Count(x => x.IsCurrent) == 2 && !current.IsCurrent,
                "Replacement preserves history and the other supplier's current file.");
            Require(!await Attempt(verify, legacy.Id, 97), "The current historical attachment requires explicit replacement.");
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
        await using (var verify = new SgeDbContext(options))
        {
            var workflow = new WorkflowRepository(verify);
            Require(await workflow.SetHiddenAsync("cotacoes", quotation.Id, true, default), "Hide quotation.");
            Require(await verify.Quotations.AnyAsync(x => x.Id == quotation.Id && x.IsHidden), "Hidden record remains operational.");
            Require(await workflow.ReturnAsync("cotacoes", quotation.Id, "cotacoes", "Corrigir proposta", user.Id, default),
                "Administrator can return the quotation.");
            var notices = await workflow.GetReturnsAsync(buyer.Id, default);
            Require(notices.Count == 1 && notices[0].Description == "Corrigir proposta", "Notify only the quotation creator.");
            Require((await workflow.GetReturnsAsync(user.Id, default)).Count == 0, "Administrator is not notified for buyer's quote.");
            var id = Guid.Parse(notices[0].Route!.Split('/').Last());
            var draft = await verify.Quotations.SingleAsync(x => x.Id == id);
            Require(draft.Status == SGE.Domain.Enums.QuotationStatus.Draft && !draft.IsHidden, "Notification links to new draft.");
            Require(!await verify.Quotations.AnyAsync(x => x.Id == quotation.Id), "Original quotation is archived.");
            Require((await workflow.GetDeletedAsync("cotacoes", default)).Single().DeletedBy == user.Id, "Deletion is audited.");
            Require(await verify.QuotationAttachments.CountAsync(x => x.QuotationId == draft.Id && x.IsCurrent) == 2,
                "The replacement draft retains current proposals by supplier.");
            Require(await workflow.DeleteAsync("obras", work.Id, user.Id, default), "Work can be deleted.");
            Require((await workflow.GetDeletedAsync("obras", default)).Single().DeletedByName == "Local Check", "Deleted work shows actor name.");
            Require(await verify.PurchaseRequests.AnyAsync(x => x.WorkId == work.Id), "Historical work references are kept.");
        }
        Console.WriteLine("PASS: PostgreSQL uploads, attachment history, approval locking, visibility, audited deletion and return notifications.");

        async Task<bool> Attempt(SgeDbContext db, Guid quotationId, int number, Guid? supplierId = null, Guid? replacementId = null)
        {
            var items = Stub<IQuotationItemRepository>.Create((name, _) => name == "GetAllAsync"
                ? Task.FromResult<IEnumerable<QuotationItem>>([new(quotationId, Guid.NewGuid(), supplierId ?? supplier.Id, 1m, 1m, 1)])
                : throw new Exception(name));
            var service = new QuotationService(new QuotationRepository(db), null!, null!, items,
                null!, null!, null!, null!, null!, NullLogger<QuotationService>.Instance);
            try
            {
                await service.AddAttachmentAsync(quotationId, supplierId ?? supplier.Id, $"file-{number}.pdf", $"local-check/{number}.pdf", "application/pdf", 3, user.Id, replacementId);
                return true;
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("anexo vigente") || ex.Message.Contains("aprovacao final"))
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
