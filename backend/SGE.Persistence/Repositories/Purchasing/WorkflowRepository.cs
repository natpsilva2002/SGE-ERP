using Microsoft.EntityFrameworkCore;
using SGE.Application.DTOs.Dashboard;
using SGE.Application.Interfaces.Repositories.Purchasing;
using SGE.Domain.Common;
using SGE.Domain.Entities.Purchasing;
using SGE.Domain.Enums;
using SGE.Persistence.Contexts;

namespace SGE.Persistence.Repositories.Purchasing;

public sealed class WorkflowRepository(SgeDbContext db) : IWorkflowRepository
{
    public async Task<IReadOnlyList<DeletedRecord>> GetDeletedAsync(string type, CancellationToken ct)
    {
        var records = type switch
        {
            "solicitacoes" => db.PurchaseRequests.IgnoreQueryFilters().Where(x => x.IsDeleted)
                .Select(x => new { x.Id, x.Number, Label = x.Description, x.DeletedAt, x.DeletedBy }),
            "cotacoes" => db.Quotations.IgnoreQueryFilters().Where(x => x.IsDeleted)
                .Select(x => new { x.Id, x.Number, Label = x.PurchaseRequest.Number, x.DeletedAt, x.DeletedBy }),
            "ordens-compra" => db.PurchaseOrders.IgnoreQueryFilters().Where(x => x.IsDeleted)
                .Select(x => new { x.Id, x.Number, Label = x.Supplier.CorporateName, x.DeletedAt, x.DeletedBy }),
            "ordens-servico" => db.ServiceOrders.IgnoreQueryFilters().Where(x => x.IsDeleted)
                .Select(x => new { x.Id, x.Number, Label = x.ServiceDescription, x.DeletedAt, x.DeletedBy }),
            "obras" => db.Works.Where(x => x.IsDeleted)
                .Select(x => new { x.Id, Number = x.Code, Label = x.Name, x.DeletedAt, x.DeletedBy }),
            _ => throw new InvalidOperationException("Tipo de registro inválido.")
        };
        return await (from record in records
                      join user in db.Users on record.DeletedBy equals (Guid?)user.Id into users
                      from user in users.DefaultIfEmpty()
                      orderby record.DeletedAt descending
                      select new DeletedRecord(record.Id, record.Number, record.Label, record.DeletedAt,
                          record.DeletedBy, user == null ? null : user.FirstName + " " + user.LastName))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DashboardEntryDto>> GetReturnsAsync(Guid userId, CancellationToken ct)
    {
        var quoteReturns = from item in db.WorkflowReturns
                           join quote in db.Quotations on item.TargetId equals quote.Id
                           where item.RecipientId == userId && item.TargetType == "cotacoes" &&
                                 quote.Status == QuotationStatus.Draft
                           select new { item.TargetId, item.TargetType, item.Reason, item.CreatedAt, quote.Number };
        var requestReturns = from item in db.WorkflowReturns
                             join request in db.PurchaseRequests on item.TargetId equals request.Id
                             where item.RecipientId == userId && item.TargetType == "solicitacoes" &&
                                   request.Status == PurchaseRequestStatus.Draft
                             select new { item.TargetId, item.TargetType, item.Reason, item.CreatedAt, request.Number };
        var pending = await quoteReturns.Concat(requestReturns).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        return pending.DistinctBy(x => new { x.TargetType, x.TargetId }).Select(x => new DashboardEntryDto
        {
            Type = "workflow-return",
            Title = $"Correção solicitada · {x.Number}",
            Description = x.Reason,
            Date = x.CreatedAt,
            Status = "Devolvido para refazer",
            Route = $"/app/{x.TargetType}/{x.TargetId}"
        }).ToArray();
    }

    public async Task<bool> DeleteAsync(string type, Guid id, Guid userId, CancellationToken ct)
    {
        var record = await LoadAsync(type, id, ct);
        if (record is null)
            return false;

        switch (record)
        {
            case PurchaseRequest request:
                await EnsureRequestHasNoDependentsAsync(request.Id, ct);
                break;
            case Quotation quote:
                await EnsureQuotationHasNoOrdersAsync(quote.Id, ct);
                break;
            case PurchaseOrder order:
                await EnsurePurchaseOrderCanBeRemovedAsync(order, ct);
                break;
            case ServiceOrder order:
                await EnsureServiceOrderCanBeRemovedAsync(order, ct);
                break;
        }

        record.MarkDeleted(userId, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> ReturnAsync(string type, Guid id, string target, string reason, Guid userId, CancellationToken ct)
    {
        var record = await LoadAsync(type, id, ct);
        if (record is null)
            return false;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        WorkflowReturn returned = record switch
        {
            PurchaseRequest request when target == "solicitacoes" =>
                await ReturnRequestAsync(type, id, request, reason, userId, ct),
            Quotation quote when target == "cotacoes" || target == "solicitacoes" =>
                await ReturnQuotationAsync(type, id, quote, target, reason, userId, ct),
            PurchaseOrder order when target == "cotacoes" || target == "solicitacoes" =>
                await ReturnPurchaseOrderAsync(order, target, reason, userId, ct),
            ServiceOrder order when target == "solicitacoes" =>
                await ReturnServiceOrderAsync(order, reason, userId, ct),
            _ => throw new InvalidOperationException("Selecione uma etapa disponível para devolução.")
        };

        db.WorkflowReturns.Add(returned);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<bool> SetHiddenAsync(string type, Guid id, bool hidden, CancellationToken ct)
    {
        switch (await LoadAsync(type, id, ct))
        {
            case null:
                return false;
            case Quotation quote:
                quote.IsHidden = hidden;
                break;
            case PurchaseOrder order:
                order.IsHidden = hidden;
                break;
            default:
                throw new InvalidOperationException("Apenas cotações e ordens de compra podem ser ocultadas.");
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<BaseSoftDeleteEntity?> LoadAsync(string type, Guid id, CancellationToken ct) =>
        type switch
        {
            "solicitacoes" => await db.PurchaseRequests.SingleOrDefaultAsync(x => x.Id == id, ct),
            "cotacoes" => await db.Quotations.SingleOrDefaultAsync(x => x.Id == id, ct),
            "ordens-compra" => await db.PurchaseOrders.SingleOrDefaultAsync(x => x.Id == id, ct),
            "ordens-servico" => await db.ServiceOrders.SingleOrDefaultAsync(x => x.Id == id, ct),
            "obras" => await db.Works.SingleOrDefaultAsync(x => x.Id == id && !x.IsDeleted, ct),
            _ => throw new InvalidOperationException("Tipo de registro inválido.")
        };

    private async Task<WorkflowReturn> ReturnRequestAsync(string type, Guid id, PurchaseRequest request,
        string reason, Guid userId, CancellationToken ct)
    {
        await EnsureRequestHasNoDependentsAsync(request.Id, ct);
        EnsureRequestCanBeReturned(request);
        return await CreateRequestRevisionAsync(type, id, request, reason, userId, ct);
    }

    private async Task<WorkflowReturn> ReturnPurchaseOrderAsync(PurchaseOrder order, string target, string reason,
        Guid userId, CancellationToken ct)
    {
        await EnsurePurchaseOrderCanBeRemovedAsync(order, ct);
        var quote = await db.Quotations.SingleAsync(x => x.Id == order.QuotationId, ct);
        var returned = await ReturnQuotationAsync("ordens-compra", order.Id, quote, target, reason, userId, ct, order.Id);
        order.MarkDeleted(userId, returned.CreatedAt);
        return returned;
    }

    private async Task<WorkflowReturn> ReturnServiceOrderAsync(ServiceOrder order, string reason, Guid userId,
        CancellationToken ct)
    {
        await EnsureServiceOrderCanBeRemovedAsync(order, ct);
        var request = await db.PurchaseRequests.SingleAsync(x => x.Id == order.PurchaseRequestId, ct);
        EnsureRequestCanBeReturned(request);
        var returned = await CreateRequestRevisionAsync("ordens-servico", order.Id, request, reason, userId, ct);
        order.MarkDeleted(userId, returned.CreatedAt);
        return returned;
    }

    private async Task<WorkflowReturn> ReturnQuotationAsync(string type, Guid id, Quotation quote, string target,
        string reason, Guid userId, CancellationToken ct, Guid? replacedOrderId = null)
    {
        await EnsureQuotationHasNoOrdersAsync(quote.Id, ct, replacedOrderId);
        var request = await db.PurchaseRequests.SingleAsync(x => x.Id == quote.PurchaseRequestId, ct);
        EnsureRequestCanBeReturned(request);

        if (target == "solicitacoes")
        {
            var returned = await CreateRequestRevisionAsync(type, id, request, reason, userId, ct);
            quote.MarkDeleted(userId, returned.CreatedAt);
            return returned;
        }

        var attachments = await db.QuotationAttachments.Where(x => x.QuotationId == quote.Id && x.IsCurrent).ToListAsync(ct);
        var previousUploader = await db.QuotationAttachments.Where(x => x.QuotationId == quote.Id)
            .OrderByDescending(x => x.UploadedAt).Select(x => (Guid?)x.UploadedByUserId).FirstOrDefaultAsync(ct);
        var recipient = quote.CreatedBy ?? previousUploader ?? userId;
        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var draft = new Quotation(request.Id, $"CT-{DateTime.UtcNow:yyyyMMdd}-{suffix}") { CreatedBy = recipient };
        draft.Update(quote.Observation);
        var items = await db.QuotationItems.Where(x => x.QuotationId == quote.Id).ToListAsync(ct);
        foreach (var item in items)
            draft.Items.Add(item.CopyTo(draft.Id));
        var offers = await db.QuotationSupplierOffers.Where(x => x.QuotationId == quote.Id).ToListAsync(ct);
        foreach (var offer in offers)
            draft.SupplierOffers.Add(new QuotationSupplierOffer(draft.Id, offer.SupplierId, offer.FreightValue));
        foreach (var attachment in attachments)
            draft.Attachments.Add(attachment.CopyTo(draft.Id));

        request.ReturnToQuotation();
        var revision = MakeReturn(type, id, target, draft.Id, recipient, reason, userId);
        quote.MarkDeleted(userId, revision.CreatedAt);
        // Release the unique active quotation slot before inserting its replacement.
        await db.SaveChangesAsync(ct);
        db.Quotations.Add(draft);
        return revision;
    }

    private async Task<WorkflowReturn> CreateRequestRevisionAsync(string type, Guid id, PurchaseRequest request,
        string reason, Guid userId, CancellationToken ct)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var draft = request.CopyToDraft($"SOL-{DateTime.UtcNow:yyyyMMdd}-{suffix}");
        var items = await db.PurchaseRequestItems.Where(x => x.PurchaseRequestId == request.Id).ToListAsync(ct);
        foreach (var item in items)
            draft.Items.Add(item.CopyTo(draft.Id));

        var returned = MakeReturn(type, id, "solicitacoes", draft.Id, request.RequestedByUserId, reason, userId);
        request.MarkDeleted(userId, returned.CreatedAt);
        db.PurchaseRequests.Add(draft);
        return returned;
    }

    private async Task EnsureRequestHasNoDependentsAsync(Guid requestId, CancellationToken ct)
    {
        if (await db.Quotations.AnyAsync(x => x.PurchaseRequestId == requestId, ct) ||
            await db.ServiceOrders.AnyAsync(x => x.PurchaseRequestId == requestId, ct))
            throw new InvalidOperationException("A solicitação tem uma cotação ou ordem de serviço vinculada. Trate o documento vinculado primeiro.");
    }

    private async Task EnsureQuotationHasNoOrdersAsync(Guid quoteId, CancellationToken ct, Guid? exceptId = null)
    {
        if (await db.PurchaseOrders.AnyAsync(x => x.QuotationId == quoteId && x.Id != exceptId, ct))
            throw new InvalidOperationException("A cotação tem ordem de compra vinculada. Trate a ordem de compra primeiro.");
    }

    private async Task EnsurePurchaseOrderCanBeRemovedAsync(PurchaseOrder order, CancellationToken ct)
    {
        if (order.SentAt.HasValue ||
            order.Status is not (PurchaseOrderStatus.Open or PurchaseOrderStatus.WaitingSecondApproval
                or PurchaseOrderStatus.Approved or PurchaseOrderStatus.Cancelled) ||
            await db.Payments.AnyAsync(x => x.PurchaseOrderId == order.Id, ct) ||
            await db.Receipts.AnyAsync(x => x.PurchaseOrderId == order.Id, ct))
            throw new InvalidOperationException("A ordem de compra já foi enviada ou possui movimentações registradas.");
    }

    private async Task EnsureServiceOrderCanBeRemovedAsync(ServiceOrder order, CancellationToken ct)
    {
        if (order.ExecutionStatus != ServiceOrderExecutionStatus.WaitingContract ||
            await db.ServiceOrderPayments.AnyAsync(x => x.ServiceOrderId == order.Id, ct) ||
            await db.ServiceMeasurements.AnyAsync(x => x.ServiceOrderId == order.Id, ct))
            throw new InvalidOperationException("A ordem de serviço já foi liberada ou possui movimentações registradas.");
    }

    private static void EnsureRequestCanBeReturned(PurchaseRequest request)
    {
        if (request.Status is PurchaseRequestStatus.Finished or PurchaseRequestStatus.Cancelled)
            throw new InvalidOperationException("A solicitação já foi finalizada ou cancelada.");
    }

    private static WorkflowReturn MakeReturn(string sourceType, Guid sourceId, string targetType, Guid targetId,
        Guid recipientId, string reason, Guid userId) => new()
        {
            SourceType = sourceType,
            SourceId = sourceId,
            TargetType = targetType,
            TargetId = targetId,
            RecipientId = recipientId,
            Reason = reason,
            CreatedBy = userId
        };
}
