using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using SGE.Application.DTOs.PurchaseOrder;
using SGE.Application.DTOs.ServiceOrder;
using SGE.Domain.Enums;

namespace SGE.API.Services;

public sealed class ExcelExportService
{
    private static readonly CultureInfo BrazilianCulture = CultureInfo.GetCultureInfo("pt-BR");

    public byte[] CreatePurchaseOrdersWorkbook(IEnumerable<PurchaseOrderDto> orders, bool includeFinancialData)
    {
        string[] headers = includeFinancialData
            ? ["Número", "Fornecedor", "Obra", "Valor total", "Status OC", "Financeiro", "Recebimento", "Data", "Solicitado por"]
            : ["Número", "Fornecedor", "Obra", "Status OC", "Recebimento", "Data", "Solicitado por"];
        var rows = orders.Select(order => includeFinancialData
            ? new[] { order.Number, order.SupplierName, order.WorkName, order.TotalValue.ToString("C", BrazilianCulture), PurchaseOrderStatusLabel(order.Status), PurchaseOrderFinancialLabel(order), PurchaseOrderReceivingLabel(order), order.IssueDate.ToString("dd/MM/yyyy HH:mm", BrazilianCulture), order.RequestedByUserName ?? "Não informado" }
            : new[] { order.Number, order.SupplierName, order.WorkName, PurchaseOrderStatusLabel(order.Status), PurchaseOrderReceivingLabel(order), order.IssueDate.ToString("dd/MM/yyyy HH:mm", BrazilianCulture), order.RequestedByUserName ?? "Não informado" });

        return BuildWorkbook("Ordens de Compra", headers, rows);
    }

    public byte[] CreateServiceOrdersWorkbook(IEnumerable<ServiceOrderDto> orders)
    {
        string[] headers = ["Número", "Serviço", "Prestador", "Obra", "Valor contratado", "Execução", "Financeiro", "Contrato", "Solicitado por"];
        var rows = orders.Select(order => new[] { order.Number, order.ServiceDescription, order.SupplierName, order.WorkName, order.ContractedValue.ToString("C", BrazilianCulture), ServiceOrderExecutionLabel(order.ExecutionStatus), ServiceOrderPaymentLabel(order.PaymentStatus), order.ContractFileName ?? "Pendente", order.RequestedByUserName ?? "Não informado" });
        return BuildWorkbook("Ordens de Serviço", headers, rows);
    }

    private static byte[] BuildWorkbook(string sheetName, IReadOnlyList<string> headers, IEnumerable<string[]> rows)
    {
        var allRows = new List<string[]> { headers.ToArray() };
        allRows.AddRange(rows);

        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(archive, "[Content_Types].xml", ContentTypesXml());
            AddEntry(archive, "_rels/.rels", RootRelationshipsXml());
            AddEntry(archive, "xl/workbook.xml", WorkbookXml(sheetName));
            AddEntry(archive, "xl/_rels/workbook.xml.rels", WorkbookRelationshipsXml());
            AddEntry(archive, "xl/styles.xml", StylesXml());
            AddEntry(archive, "xl/worksheets/sheet1.xml", WorksheetXml(allRows));
            AddEntry(archive, "docProps/core.xml", CorePropertiesXml());
            AddEntry(archive, "docProps/app.xml", AppPropertiesXml());
        }

        return stream.ToArray();
    }

    private static void AddEntry(ZipArchive archive, string path, string content)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string WorksheetXml(IReadOnlyList<string[]> rows)
    {
        var sheetData = new StringBuilder();
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            sheetData.Append($"<row r=\"{rowIndex + 1}\">");
            for (var columnIndex = 0; columnIndex < rows[rowIndex].Length; columnIndex++)
            {
                var style = rowIndex == 0 ? " s=\"1\"" : string.Empty;
                sheetData.Append($"<c r=\"{ColumnName(columnIndex + 1)}{rowIndex + 1}\" t=\"inlineStr\"{style}><is><t xml:space=\"preserve\">{Escape(rows[rowIndex][columnIndex])}</t></is></c>");
            }
            sheetData.Append("</row>");
        }

        var columnCount = rows.Count == 0 ? 1 : rows[0].Length;
        var columns = string.Join(string.Empty, Enumerable.Range(1, columnCount).Select(column => $"<col min=\"{column}\" max=\"{column}\" width=\"22\" customWidth=\"1\"/>"));
        return $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews><cols>{columns}</cols><sheetData>{sheetData}</sheetData></worksheet>";
    }

    private static string ColumnName(int number)
    {
        var result = string.Empty;
        while (number > 0)
        {
            number--;
            result = (char)('A' + number % 26) + result;
            number /= 26;
        }
        return result;
    }

    private static string Escape(string value) => SecurityElement.Escape(value ?? string.Empty) ?? string.Empty;

    private static string ContentTypesXml() => "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/><Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/><Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/></Types>";

    private static string RootRelationshipsXml() => "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/><Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties\" Target=\"docProps/app.xml\"/></Relationships>";

    private static string WorkbookXml(string sheetName) => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"{Escape(sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";

    private static string WorkbookRelationshipsXml() => "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>";

    private static string StylesXml() => "<?xml version=\"1.0\" encoding=\"UTF-8\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFEEF2F5\"/><bgColor indexed=\"64\"/></patternFill></fill></fills><borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/><xf numFmtId=\"0\" fontId=\"1\" fillId=\"1\" borderId=\"0\" applyFont=\"1\" applyFill=\"1\"/></cellXfs></styleSheet>";

    private static string CorePropertiesXml() => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:creator>SGE-ERP</dc:creator><cp:lastModifiedBy>SGE-ERP</cp:lastModifiedBy><dcterms:created xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:type=\"dcterms:W3CDTF\">{DateTime.UtcNow:O}</dcterms:created></cp:coreProperties>";

    private static string AppPropertiesXml() => "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Application>SGE-ERP</Application></Properties>";

    private static string PurchaseOrderStatusLabel(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.Open => "Em aberto", PurchaseOrderStatus.Approved => "Aprovada", PurchaseOrderStatus.Sent => "Enviada",
        PurchaseOrderStatus.PartiallyReceived => "Recebimento parcial", PurchaseOrderStatus.Received => "Recebida integralmente",
        PurchaseOrderStatus.PartiallyCompleted => "Concluída parcialmente", PurchaseOrderStatus.Completed => "Concluída",
        PurchaseOrderStatus.Cancelled => "Cancelada", PurchaseOrderStatus.WaitingSecondApproval => "Aguardando segundo aprovador", _ => "Desconhecido"
    };

    private static string PurchaseOrderFinancialLabel(PurchaseOrderDto order)
    {
        if (order.PaymentStatus == PurchaseOrderPaymentStatus.Paid) return "Pago";
        if (order.PaymentStatus == PurchaseOrderPaymentStatus.PartiallyPaid) return "Parcialmente pago";
        return order.IsPaymentApproved || order.PaymentApprovedAt.HasValue ? "Pagamento autorizado" : "Aguardando aprovação";
    }

    private static string PurchaseOrderReceivingLabel(PurchaseOrderDto order)
    {
        var items = order.Items.ToList();
        if (items.Any(item => item.QuantityReceived > item.QuantityOrdered)) return "Recebimento com divergência";
        if (order.Status == PurchaseOrderStatus.Received) return "Recebida";
        if (order.Status == PurchaseOrderStatus.PartiallyReceived || items.Any(item => item.QuantityReceived > 0)) return "Parcialmente recebida";
        return "Não recebida";
    }

    private static string ServiceOrderExecutionLabel(ServiceOrderExecutionStatus status) => status switch
    {
        ServiceOrderExecutionStatus.WaitingContract => "Aguardando contrato", ServiceOrderExecutionStatus.Released => "Liberada",
        ServiceOrderExecutionStatus.InProgress => "Em execução", ServiceOrderExecutionStatus.Completed => "Concluída",
        ServiceOrderExecutionStatus.Cancelled => "Cancelada", _ => "Desconhecida"
    };

    private static string ServiceOrderPaymentLabel(ServiceOrderPaymentStatus status) => status switch
    {
        ServiceOrderPaymentStatus.Unpaid => "Não pago", ServiceOrderPaymentStatus.PartiallyPaid => "Parcialmente pago",
        ServiceOrderPaymentStatus.Paid => "Pago", _ => "Desconhecido"
    };
}
