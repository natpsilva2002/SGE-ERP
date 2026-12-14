using SGE.Domain.Common;

namespace SGE.Domain.Entities.Purchasing;

public sealed class WorkflowReturn : BaseAuditableEntity
{
    public string SourceType { get; init; } = string.Empty;
    public Guid SourceId { get; init; }
    public string TargetType { get; init; } = string.Empty;
    public Guid TargetId { get; init; }
    public Guid RecipientId { get; init; }
    public string Reason { get; init; } = string.Empty;
}
