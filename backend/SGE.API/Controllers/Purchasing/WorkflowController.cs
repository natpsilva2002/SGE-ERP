using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SGE.Application.Interfaces.Repositories.Purchasing;
using SGE.Application.Interfaces.Services.Authentication;
using SGE.Application.Security;

namespace SGE.API.Controllers.Purchasing;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class WorkflowController(IWorkflowRepository workflow, ICurrentUserService currentUser) : ControllerBase
{
    [HttpGet("{type}/deleted")]
    public async Task<IActionResult> Deleted(string type, CancellationToken cancellationToken)
    {
        try { return Ok(await workflow.GetDeletedAsync(type, cancellationToken)); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("{type}/{id:guid}")]
    public Task<IActionResult> Delete(string type, Guid id, CancellationToken cancellationToken) =>
        ApplyAsync(() => workflow.DeleteAsync(type, id, currentUser.UserId, cancellationToken));

    [HttpDelete("~/api/PurchaseRequest/{id:guid}")]
    public Task<IActionResult> DeletePurchaseRequest(Guid id, CancellationToken cancellationToken) =>
        Delete("solicitacoes", id, cancellationToken);

    [HttpDelete("~/api/Quotation/{id:guid}")]
    public Task<IActionResult> DeleteQuotation(Guid id, CancellationToken cancellationToken) =>
        Delete("cotacoes", id, cancellationToken);

    [HttpDelete("~/api/Work/{id:guid}")]
    public Task<IActionResult> DeleteWork(Guid id, CancellationToken cancellationToken) =>
        Delete("obras", id, cancellationToken);

    [HttpPost("{type}/{id:guid}/return")]
    public Task<IActionResult> Return(string type, Guid id, ReturnRequest request, CancellationToken cancellationToken)
    {
        var reason = request.Reason.Trim();
        if (reason.Length == 0)
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Informe o motivo da devolução." }));
        return ApplyAsync(() => workflow.ReturnAsync(type, id, request.Target, reason, currentUser.UserId, cancellationToken));
    }

    [HttpPut("{type}/{id:guid}/visibility")]
    public Task<IActionResult> SetVisibility(string type, Guid id, VisibilityRequest request, CancellationToken cancellationToken) =>
        ApplyAsync(() => workflow.SetHiddenAsync(type, id, request.Hidden, cancellationToken));

    private async Task<IActionResult> ApplyAsync(Func<Task<bool>> action)
    {
        try { return await action() ? NoContent() : NotFound(); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "O registro mudou. Atualize a página e tente novamente." }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    public sealed record ReturnRequest([Required] string Target, [Required, MaxLength(500)] string Reason);
    public sealed record VisibilityRequest(bool Hidden);
}
