using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using SGE.Persistence.Contexts;

namespace SGE.API.Services.FileStorage;

// Per-file services share this scoped DbContext. Their SaveChanges must be part
// of one transaction, so upload cleanup cannot leave a committed broken link.
public sealed class AttachmentTransactionFilter(SgeDbContext context) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext action, ActionExecutionDelegate next)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(action.HttpContext.RequestAborted);
        var executed = await next();
        var status = (executed.Result as IStatusCodeActionResult)?.StatusCode ?? StatusCodes.Status200OK;
        if (executed.Exception == null && status is >= 200 and < 300)
            await transaction.CommitAsync(action.HttpContext.RequestAborted);
        // Dispose rolls back exceptions and unsuccessful responses, including
        // controllers that translate validation failures into BadRequest.
    }
}
