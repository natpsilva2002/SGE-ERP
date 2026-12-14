using SGE.Application.DTOs.Dashboard;

namespace SGE.Application.Interfaces.Repositories.Purchasing;

public record DeletedRecord(Guid Id, string Number, string Label, DateTime? DeletedAt, Guid? DeletedBy, string? DeletedByName);

public interface IWorkflowRepository
{
    Task<IReadOnlyList<DeletedRecord>> GetDeletedAsync(string type, CancellationToken cancellationToken);
    Task<IReadOnlyList<DashboardEntryDto>> GetReturnsAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(string type, Guid id, Guid userId, CancellationToken cancellationToken);
    Task<bool> ReturnAsync(string type, Guid id, string target, string reason, Guid userId, CancellationToken cancellationToken);
    Task<bool> SetHiddenAsync(string type, Guid id, bool hidden, CancellationToken cancellationToken);
}
