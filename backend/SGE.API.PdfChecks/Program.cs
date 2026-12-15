using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;
using PdfSharp.Pdf.IO;
using SGE.API.Controllers.Purchasing;
using SGE.API.Services;
using SGE.API.Services.FileStorage;
using SGE.Application.DTOs.PurchaseOrder;
using SGE.Application.Interfaces.Services.Authentication;
using SGE.Application.Interfaces.Services.Purchasing;
using SGE.Application.Security;
using SGE.Domain.Enums;
using SGE.Infrastructure.Pdf;

// Only synthetic in-memory data. No database, production login or persisted orders.
var order = new PurchaseOrderDto
{
    Id = Guid.NewGuid(), Number = "OC-VERIFICACAO-LOCAL", Status = PurchaseOrderStatus.Approved,
    IssueDate = DateTime.UtcNow, SupplierName = "Fornecedor de verificacao local",
    WorkName = "Obra de verificacao local", PurchaseRequestNumber = "REQ-LOCAL",
    PurchaseRequestDescription = "Documento sintetico para validar o download do PDF.",
    QuotationNumber = "COT-LOCAL", RequestedByUserName = "Usuario de verificacao",
    PaymentCondition = "Pix", DeliveryDays = 5, InstallmentCount = 1,
    FreightValue = 25m, ItemsSubtotal = 200m, TotalValue = 225m,
    Items = [new() { ItemDescription = "Material de teste", QuantityOrdered = 2m, Unit = "UN", UnitPrice = 100m, TotalValue = 200m }]
};
var pdfService = new PurchaseOrderPdfService();
var generated = pdfService.Generate(order);
CheckPdf(generated);
if (args.Contains("--probe"))
{
    Console.WriteLine($"PASS: generated official OC PDF ({generated.Length} bytes).");
    return;
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "PdfChecks" });
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddControllers().AddApplicationPart(typeof(PurchaseOrderController).Assembly);
builder.Services.AddAuthentication("PdfCheckIdentity").AddScheme<AuthenticationSchemeOptions, PdfCheckIdentity>("PdfCheckIdentity", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IPurchaseOrderPdfService>(pdfService);
builder.Services.AddSingleton(PdfStub<IPurchaseOrderService>.Create((name, values) => name switch
{
    "GetByIdAsync" => Task.FromResult<PurchaseOrderDto?>((Guid)values![0]! == order.Id ? order : null),
    "GetAllAsync" => Task.FromResult<IEnumerable<PurchaseOrderDto>>([order]),
    _ => throw new Exception("Unexpected order mutation.")
}));
builder.Services.AddSingleton(PdfStub<IReceiptService>.Create((_, _) => throw new Exception("Receipts must not be used.")));
builder.Services.AddSingleton(PdfStub<IPaymentService>.Create((_, _) => throw new Exception("Payments must not be used.")));
builder.Services.AddSingleton(PdfStub<ICurrentUserService>.Create((_, _) => throw new Exception("User data must not be used.")));
builder.Services.AddSingleton(PdfStub<IFileStorage>.Create((_, _) => throw new Exception("Storage must not be used.")));
builder.Services.AddSingleton<ExcelExportService>();
await using var app = builder.Build();
app.UseAuthentication(); app.UseAuthorization(); app.MapControllers();
await app.StartAsync();
using var client = new HttpClient { BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()) };
var path = $"/api/PurchaseOrder/{order.Id}/pdf";
using (var anonymous = await client.GetAsync(path)) Require(anonymous.StatusCode == HttpStatusCode.Unauthorized, "anonymous download must return 401");
client.DefaultRequestHeaders.Add("Check-Role", "SemPermissao");
using (var forbidden = await client.GetAsync(path)) Require(forbidden.StatusCode == HttpStatusCode.Forbidden, "unauthorized role must return 403");
client.DefaultRequestHeaders.Remove("Check-Role");
foreach (var role in AppRoles.OfficialRoles)
{
    client.DefaultRequestHeaders.Add("Check-Role", role);
    using var list = await client.GetAsync("/api/PurchaseOrder");
    using var detail = await client.GetAsync($"/api/PurchaseOrder/{order.Id}");
    Require(list.StatusCode == HttpStatusCode.OK && detail.StatusCode == HttpStatusCode.OK,
        $"authorized {role} must list and open the OC");
    using var data = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
    Require(data.RootElement.GetProperty("id").GetGuid() == order.Id && data.RootElement.GetProperty("items").GetArrayLength() == 1,
        "operational detail remains complete enough to open the order");
    Require(data.RootElement.TryGetProperty("totalValue", out _) == (role is AppRoles.Admin or AppRoles.Finance),
        "opening the order must preserve financial data restrictions");
    if (role is AppRoles.Buyer or AppRoles.Warehouse)
    {
        foreach (var action in new[] { "approve", "approve-payment", "pay" })
        {
            using var blocked = await client.PostAsync($"/api/PurchaseOrder/{order.Id}/{action}", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));
            Require(blocked.StatusCode == HttpStatusCode.Forbidden, $"{role} cannot perform restricted {action}");
        }
    }
    using var response = await client.GetAsync(path);
    Require(response.StatusCode == HttpStatusCode.OK, $"authorized {role} must download the OC");
    Require(response.Content.Headers.ContentType?.MediaType == "application/pdf", "download content type");
    Require(response.Content.Headers.ContentDisposition?.DispositionType == "attachment", "download disposition");
    Require((response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName)?.Trim('"') == "OC-VERIFICACAO-LOCAL.pdf", "download filename");
    CheckPdf(await response.Content.ReadAsByteArrayAsync());
    client.DefaultRequestHeaders.Remove("Check-Role");
}
client.DefaultRequestHeaders.Add("Check-Role", AppRoles.Admin);
foreach (var status in Enum.GetValues<PurchaseOrderStatus>())
{
    order.Status = status;
    using var response = await client.GetAsync(path);
    var blocked = status is PurchaseOrderStatus.Open or PurchaseOrderStatus.WaitingSecondApproval or PurchaseOrderStatus.Cancelled;
    Require(response.StatusCode == (blocked ? HttpStatusCode.BadRequest : HttpStatusCode.OK), $"PDF status guard: {status}");
}
using (var missing = await client.GetAsync($"/api/PurchaseOrder/{Guid.Empty}/pdf")) Require(missing.StatusCode == HttpStatusCode.NotFound, "missing order must return 404");
await app.StopAsync();
Console.WriteLine("PASS: actual HTTP OC download returns 200, application/pdf and attachment filename for all four official profiles.");
Console.WriteLine("PASS: all four profiles can list and open orders; Compras/Almoxarife remain blocked from approvals/payments and financial data.");
Console.WriteLine("PASS: valid PDF, 401/403, missing order 404 and original status restrictions; no database or file storage accessed.");

static void Require(bool value, string message) { if (!value) throw new Exception(message); }
static void CheckPdf(byte[] bytes)
{
    Require(bytes.Length > 1000 && bytes.AsSpan().StartsWith("%PDF-"u8), "a real PDF must be generated");
    using var stream = new MemoryStream(bytes);
    using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
    Require(document.PageCount > 0, "PDF must contain a readable page");
}

public class PdfStub<T> : DispatchProxy where T : class
{
    private Func<string, object?[]?, object?> handler = null!;
    public static T Create(Func<string, object?[]?, object?> handler)
    {
        var instance = Create<T, PdfStub<T>>(); ((PdfStub<T>)(object)instance).handler = handler; return instance;
    }
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => handler(targetMethod!.Name, args);
}
sealed class PdfCheckIdentity(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Check-Role", out var role)) return Task.FromResult(AuthenticateResult.NoResult());
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, role.ToString())], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
