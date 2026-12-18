namespace SGE.Application.DTOs.Receipt;

public class ReceivePurchaseOrderDto
{
    public Guid ReceivedByUserId { get; set; }

    // Only the authenticated controller assigns storage metadata after upload.
    [System.Text.Json.Serialization.JsonIgnore]
    public string? InvoiceNumber { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? InvoiceFileName { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? InvoiceFilePath { get; set; }

    public string? Observation { get; set; }

    public IEnumerable<ReceivePurchaseOrderItemDto> Items { get; set; } =
        new List<ReceivePurchaseOrderItemDto>();
}
