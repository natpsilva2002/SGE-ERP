using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using SGE.API.Controllers.Purchasing;
using SGE.API.Services.FileStorage;
using SGE.Application.DTOs.Approval;
using SGE.Application.DTOs.Quotation;
using SGE.Application.Interfaces.Repositories.Administration;
using SGE.Application.Interfaces.Repositories.Companies;
using SGE.Application.Interfaces.Repositories.Purchasing;
using SGE.Application.Interfaces.Services.Authentication;
using SGE.Application.Interfaces.Services.Purchasing;
using SGE.Application.Security;
using SGE.Application.Services.Purchasing;
using SGE.Domain.Entities.Administration;
using SGE.Domain.Entities.Companies;
using SGE.Domain.Entities.Purchasing;
using SGE.Domain.Enums;

// No real database, storage, JWT secrets or application startup/bootstrap is used.
foreach (var quotedCount in new[] { 3, 1 })
{
    var fixture = new Fixture(quotedCount);
    var before = JsonSerializer.Serialize(fixture.RequestItems);
    await CheckAttachment(fixture, QuotationStatus.Draft);
    await fixture.Service.SubmitForApprovalAsync(fixture.Quotation.Id);
    await Reject(() => CheckAttachment(fixture, QuotationStatus.WaitingApproval), "second attachment during first approval");
    await fixture.Service.SelectSupplierAsync(fixture.Quotation.Id, fixture.Supplier.Id);
    var first = await fixture.Service.ApproveAsync(fixture.Quotation.Id, new() { UserId = fixture.Users[0].Id });
    Check(first!.Quotation.Status == QuotationStatus.WaitingSecondApproval && !first.PurchaseOrders.Any(), "first approval does not generate orders");
    await Reject(() => CheckAttachment(fixture, QuotationStatus.WaitingSecondApproval), "second attachment during second approval");
    await Reject(() => fixture.Service.ApproveAsync(fixture.Quotation.Id, new() { UserId = fixture.Users[0].Id }), "same second approver");
    Check(fixture.Orders.Count == 0 && fixture.Approvals.Count == 1, "invalid second approval has no side effects");
    var second = await fixture.Service.ApproveAsync(fixture.Quotation.Id, new() { UserId = fixture.Users[1].Id });
    var order = fixture.Orders.Single();
    await Reject(() => CheckAttachment(fixture, QuotationStatus.Approved), "cannot add attachments after final approval");
    Check(fixture.Quotation.Attachments.Count == 1, "only the first attachment is preserved after final approval");
    var savedAttachment = fixture.Quotation.Attachments.First();
    var download = await fixture.Service.GetAttachmentAsync(fixture.Quotation.Id, savedAttachment.Id);
    Check(download?.FilePath == savedAttachment.FilePath && download?.FileName == "budget.pdf", "approved quotation attachments remain downloadable");
    Check(second!.Quotation.Status == QuotationStatus.Approved && !fixture.Quotation.IsEditable, "second approval finalizes and locks quotation");
    Check(fixture.Request.Status == PurchaseRequestStatus.PurchaseOrderGenerated, "request advances to order generated");
    Check(order.Status == PurchaseOrderStatus.Approved && order.Items.Count == quotedCount, "only selected quoted items reach approved order");
    Check(order.Items.Select(x => x.ItemId).ToHashSet().SetEquals(fixture.RequestItems.Take(quotedCount).Select(x => x.ItemId)), "unquoted items are excluded from order");
    Check(order.FreightValue == 25m && order.TotalValue == quotedCount * 100m + 25m && order.AmountPending == order.TotalValue, "freight and financial amounts preserve partial scope");
    Check(order.Items.All(x => x.QuantityOrdered == 2m && x.QuantityReceived == 0m), "physical receiving contains only ordered quantities");
    Check(before == JsonSerializer.Serialize(fixture.RequestItems), "request items remain unchanged");
    Check(fixture.Items.Count == quotedCount && fixture.Items.All(x => x.Selected && x.TotalPrice == 100m), "no proposal is created or repriced for unquoted items");
    Check(fixture.Approvals.Count == 2 && fixture.History.Count == 3, "approval audit and generation history preserved");
    await Reject(() => fixture.Service.SelectSupplierAsync(fixture.Quotation.Id, fixture.Supplier.Id), "winner cannot change after approval");
    await Reject(() => fixture.Service.UpdateAsync(fixture.Quotation.Id, new() { Observation = "change" }), "approved quotation is immutable");
    await Reject(() => fixture.Service.ApproveAsync(fixture.Quotation.Id, new() { UserId = fixture.Users[1].Id }), "cannot approve again");
    Check(fixture.Orders.Count == 1, "cannot generate duplicate orders");
    Console.WriteLine($"PASS: full flow with {quotedCount}/3 quoted materials");
}

await Reject(() => new Fixture(0).Submit(), "empty quotation");
foreach (var pendingStatus in new[] { QuotationStatus.WaitingApproval, QuotationStatus.WaitingSecondApproval })
{
    var pending = new Fixture(1);
    await pending.Submit();
    if (pendingStatus == QuotationStatus.WaitingSecondApproval)
    {
        await pending.Service.SelectSupplierAsync(pending.Quotation.Id, pending.Supplier.Id);
        await pending.Approve();
    }
    await CheckAttachment(pending, pendingStatus);
    await Reject(() => CheckAttachment(pending, pendingStatus), "only one file across pending approval levels");
    Check(pending.Quotation.Attachments.Count == 1, "pending quotation keeps one attachment");
}
var competing = new Fixture(1);
var otherProposal = new QuotationItem(competing.Quotation.Id, competing.RequestItems[1].Id,
    competing.Supplier.Id, 50m, 100m, 2, paymentCondition: "Pix");
await competing.Submit();
await competing.Service.SelectSupplierAsync(competing.Quotation.Id, competing.Supplier.Id);
// Represents an unselected proposal left by historical item-level selection.
competing.Items.Add(otherProposal);
await Reject(() => competing.Approve(), "all quoted items of winning supplier must be selected");
competing.Items.Remove(otherProposal);
var losingProposal = new QuotationItem(competing.Quotation.Id, competing.RequestItems[1].Id,
    Guid.NewGuid(), 40m, 80m, 2, paymentCondition: "Pix");
competing.Items.Add(losingProposal);
var losingBefore = JsonSerializer.Serialize(losingProposal);
await competing.Approve();
await competing.Service.ApproveAsync(competing.Quotation.Id, new() { UserId = competing.Users[1].Id });
Check(competing.Orders.Single().Items.Count == 1 && losingBefore == JsonSerializer.Serialize(losingProposal), "unselected supplier proposals stay unchanged and outside the order");
var unselected = new Fixture(1);
await unselected.Submit();
await Reject(() => unselected.Approve(), "no winner selected");
var invalidTerms = new Fixture(1);
invalidTerms.Items[0].Update(50m, 100m, 2, paymentCondition: "");
await Reject(() => invalidTerms.Submit(), "payment terms remain mandatory");
var inactive = new Fixture(1);
inactive.Supplier.Deactivate();
await Reject(() => inactive.Submit(), "inactive supplier");
foreach (var invalidSelection in new[] { "foreign", "duplicate", "multiple suppliers", "incomplete selection" })
{
    var f = new Fixture(2);
    await f.Submit();
    await f.Service.SelectSupplierAsync(f.Quotation.Id, f.Supplier.Id);
    if (invalidSelection == "incomplete selection") f.Items[1].Unselect();
    else
    {
        var item = new QuotationItem(f.Quotation.Id,
            invalidSelection == "foreign" ? Guid.NewGuid() : f.RequestItems[0].Id,
            invalidSelection == "multiple suppliers" ? Guid.NewGuid() : f.Supplier.Id,
            50m, 100m, 2, paymentCondition: "Pix");
        item.Select();
        f.Items.Add(item);
    }
    await Reject(() => f.Approve(), invalidSelection);
    Check(f.Quotation.Status == QuotationStatus.WaitingApproval && f.Approvals.Count == 0, "invalid selection does not approve");
}
var existingOrder = new Fixture(1);
await existingOrder.Submit();
await existingOrder.Service.SelectSupplierAsync(existingOrder.Quotation.Id, existingOrder.Supplier.Id);
await existingOrder.Approve();
existingOrder.Orders.Add(new PurchaseOrder(existingOrder.Quotation.Id, existingOrder.Supplier.Id, "existing", null));
await Reject(() => existingOrder.Service.ApproveAsync(existingOrder.Quotation.Id, new() { UserId = existingOrder.Users[1].Id }), "existing order blocks final approval");
Console.WriteLine("PASS: empty quotation, invalid terms, selection integrity, status and duplicate-order guards");

// Exercise the actual MVC authorization pipeline on loopback with a test-only identity.
var httpFixture = new Fixture(1);
await httpFixture.Submit();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "QuotationChecks" });
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddControllers().AddApplicationPart(typeof(QuotationController).Assembly);
builder.Services.AddAuthentication("CheckIdentity").AddScheme<AuthenticationSchemeOptions, CheckIdentityHandler>("CheckIdentity", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CheckCurrentUser>();
builder.Services.AddSingleton<IQuotationService>(httpFixture.Service);
builder.Services.AddSingleton<IFileStorage>(new MemoryFileStorage());
await using var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
await app.StartAsync();
using var client = new HttpClient { BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()) };
var basePath = $"/api/Quotation/{httpFixture.Quotation.Id}";
foreach (var role in new[] { "", AppRoles.Buyer, AppRoles.Warehouse, AppRoles.Finance })
{
    client.DefaultRequestHeaders.Remove("Check-Role");
    if (role != "") client.DefaultRequestHeaders.Add("Check-Role", role);
    foreach (var (method, path) in new[] { (HttpMethod.Post, "/approve"), (HttpMethod.Patch, $"/select-supplier/{httpFixture.Supplier.Id}"), (HttpMethod.Post, "/reject") })
    {
        using var response = await client.SendAsync(new HttpRequestMessage(method, basePath + path) { Content = JsonContent.Create(new { }) });
        Check(response.StatusCode == (role == "" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden), $"HTTP authorization: {role} {path}");
    }
    using var forbiddenDelete = await client.DeleteAsync($"/api/Workflow/cotacoes/{httpFixture.Quotation.Id}");
    Check(forbiddenDelete.StatusCode == (role == "" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden),
        "Workflow deletion is restricted to administrators.");
    if (role != AppRoles.Buyer)
    {
        using var forbiddenUpload = await PostAttachment(client, basePath, httpFixture.Supplier.Id);
        Check(forbiddenUpload.StatusCode == (role == "" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden), "attachment upload preserves role restrictions");
    }
}
Check(httpFixture.Approvals.Count == 0 && httpFixture.Items.All(x => !x.Selected), "forbidden calls cannot mutate data");
client.DefaultRequestHeaders.Remove("Check-Role");
client.DefaultRequestHeaders.Add("Check-Role", AppRoles.Admin);
client.DefaultRequestHeaders.Add("Check-User", httpFixture.Users[0].Id.ToString());
using (var select = await client.PatchAsync(basePath + $"/select-supplier/{httpFixture.Supplier.Id}", null))
    Check(select.StatusCode == HttpStatusCode.OK, "admin can select partial supplier via HTTP");
using (var upload = await PostAttachment(client, basePath, httpFixture.Supplier.Id))
    Check(upload.StatusCode == HttpStatusCode.OK && httpFixture.Quotation.Status == QuotationStatus.WaitingApproval, "upload during first pending approval preserves state");
using (var multiple = await PostAttachment(client, basePath, httpFixture.Supplier.Id, 2))
    Check(multiple.StatusCode == HttpStatusCode.BadRequest && httpFixture.Quotation.Attachments.Count == 1, "multipart upload rejects multiple files without changing existing file");
using (var approve = await client.PostAsJsonAsync(basePath + "/approve", new { userId = httpFixture.Users[1].Id }))
{
    Check(approve.StatusCode == HttpStatusCode.OK, "admin first approval via HTTP");
    Check(httpFixture.Quotation.FirstApprovedByUserId == httpFixture.Users[0].Id, "controller uses authenticated identity instead of supplied user ID");
}
client.DefaultRequestHeaders.Remove("Check-Role");
client.DefaultRequestHeaders.Add("Check-Role", AppRoles.Buyer);
using (var upload = await PostAttachment(client, basePath, httpFixture.Supplier.Id))
    Check(upload.StatusCode == HttpStatusCode.BadRequest && httpFixture.Quotation.Attachments.Count == 1 && httpFixture.Quotation.Status == QuotationStatus.WaitingSecondApproval, "buyer cannot add second attachment or change approval state");
client.DefaultRequestHeaders.Remove("Check-Role");
client.DefaultRequestHeaders.Add("Check-Role", AppRoles.Admin);
using (var sameUser = await client.PostAsJsonAsync(basePath + "/approve", new { }))
    Check(sameUser.StatusCode == HttpStatusCode.BadRequest, "same admin cannot perform second approval via HTTP");
client.DefaultRequestHeaders.Remove("Check-User");
client.DefaultRequestHeaders.Add("Check-User", httpFixture.Users[1].Id.ToString());
using (var final = await client.PostAsJsonAsync(basePath + "/approve", new { }))
    Check(final.StatusCode == HttpStatusCode.OK && httpFixture.Orders.Single().Items.Count == 1, "second admin generates partial order via HTTP");
using (var upload = await PostAttachment(client, basePath, httpFixture.Supplier.Id))
    Check(upload.StatusCode == HttpStatusCode.BadRequest && httpFixture.Quotation.Attachments.Count == 1, "final approval blocks new uploads without changing existing attachments");
foreach (var attachment in httpFixture.Quotation.Attachments)
{
    using var downloadResponse = await client.GetAsync(basePath + $"/attachments/{attachment.Id}");
    Check(downloadResponse.StatusCode == HttpStatusCode.OK && (await downloadResponse.Content.ReadAsByteArrayAsync()).SequenceEqual("budget"u8.ToArray()), "all existing files remain downloadable after final approval");
}
await app.StopAsync();
Console.WriteLine("PASS: real HTTP 401/403, authorized two-step approval, identity and partial order generation");
Console.WriteLine("PASS: attachments before/through pending approval, final upload blocking, existing downloads and unchanged approval flow/roles.");
Console.WriteLine("All quotation regression checks passed (no real database or storage).");
if (Environment.GetEnvironmentVariable("SGE_CHECK_DB") is { } testConnection)
    await PostgresAttachmentChecks.Run(testConnection);

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static async Task Reject(Func<Task> operation, string message)
{
    try { await operation(); }
    catch (InvalidOperationException) { return; }
    throw new Exception($"Expected rejection: {message}");
}

static async Task CheckAttachment(Fixture fixture, QuotationStatus expectedStatus)
{
    var firstApproval = fixture.Quotation.FirstApprovedByUserId;
    await fixture.Service.AddAttachmentAsync(fixture.Quotation.Id, fixture.Supplier.Id, "budget.pdf",
        $"quotation-attachments/{Guid.NewGuid():N}.pdf", "application/pdf", 3, fixture.Users[0].Id);
    Check(fixture.Quotation.Status == expectedStatus && fixture.Quotation.FirstApprovedByUserId == firstApproval,
        "adding attachment preserves approval state and approver");
}

static async Task<HttpResponseMessage> PostAttachment(HttpClient client, string basePath, Guid supplierId, int count = 1)
{
    using var body = new MultipartFormDataContent();
    body.Add(new StringContent(supplierId.ToString()), "supplierId");
    for (var i = 0; i < count; i++)
    {
        var file = new ByteArrayContent("budget"u8.ToArray());
        file.Headers.ContentType = new("application/pdf");
        body.Add(file, "files", $"budget-{i}.pdf");
    }
    return await client.PostAsync(basePath + "/attachments", body);
}

sealed class Fixture
{
    public PurchaseRequest Request { get; }
    public Quotation Quotation { get; }
    public List<PurchaseRequestItem> RequestItems { get; }
    public List<QuotationItem> Items { get; }
    public List<PurchaseOrder> Orders { get; } = [];
    public List<Approval> Approvals { get; } = [];
    public List<ApprovalHistory> History { get; } = [];
    public User[] Users { get; } = [new("First", "Admin", "first@example.invalid", "unused", Guid.NewGuid()), new("Second", "Admin", "second@example.invalid", "unused", Guid.NewGuid())];
    public Supplier Supplier { get; } = new(null, "Supplier", "Supplier", "", "", "", "", "", "", null, "", "", "", "");
    public QuotationService Service { get; }

    public Fixture(int quotedCount)
    {
        Request = new(Guid.NewGuid(), Guid.NewGuid(), Users[0].Id, "REQ-CHECK", "Materials");
        Request.RequestMaterial();
        Request.MarkQuotationInProgress();
        Quotation = new(Request.Id, "QUO-CHECK");
        Quotation.SupplierOffers.Add(new(Quotation.Id, Supplier.Id, 25m));
        RequestItems = Enumerable.Range(0, 3).Select(_ => new PurchaseRequestItem(Request.Id, Guid.NewGuid(), 2m, "UN", "preserved")).ToList();
        Items = RequestItems.Take(quotedCount).Select(x => new QuotationItem(Quotation.Id, x.Id, Supplier.Id, 50m, 100m, 2, paymentCondition: "Pix", installmentCount: 1)).ToList();
        var quotations = Stub<IQuotationRepository>.Create((name, args) => name switch
        {
            "GetByIdAsync" or "GetByIdWithApprovalsAsync" => Task.FromResult<Quotation?>(Quotation),
            "Update" => null,
            "AddAttachmentAsync" => Task.CompletedTask,
            "WithAttachmentLockAsync" => ((Func<Task<QuotationDto?>>)args![1]!)(),
            "SaveChangesAsync" => Task.CompletedTask,
            _ => throw new Exception(name)
        });
        var requests = Stub<IPurchaseRequestRepository>.Create((name, _) => name switch
        {
            "GetByIdAsync" => Task.FromResult<PurchaseRequest?>(Request),
            "Update" => null,
            _ => throw new Exception(name)
        });
        var requestItems = Stub<IPurchaseRequestItemRepository>.Create((name, args) => name == "FindAsync"
            ? Task.FromResult<IEnumerable<PurchaseRequestItem>>(RequestItems.Where(((Expression<Func<PurchaseRequestItem, bool>>)args![0]!).Compile()).ToList()) : throw new Exception(name));
        var items = Stub<IQuotationItemRepository>.Create((name, _) => name == "GetAllAsync" ? Task.FromResult<IEnumerable<QuotationItem>>(Items) : throw new Exception(name));
        var orders = Stub<IPurchaseOrderRepository>.Create((name, args) => name switch
        {
            "ExistsActiveForPurchaseRequestAsync" => Task.FromResult(Orders.Count > 0),
            "AddAsync" => Add(Orders, args),
            _ => throw new Exception(name)
        });
        var suppliers = Stub<ISupplierRepository>.Create((name, args) => name == "GetByIdAsync" ? Task.FromResult<Supplier?>((Guid)args![0]! == Supplier.Id ? Supplier : null) : throw new Exception(name));
        var approvals = Stub<IApprovalRepository>.Create((name, args) => name == "AddAsync" ? Add(Approvals, args) : throw new Exception(name));
        var history = Stub<IApprovalHistoryRepository>.Create((name, args) => name == "AddAsync" ? Add(History, args) : throw new Exception(name));
        var users = Stub<IUserRepository>.Create((name, args) => name == "GetByIdAsync" ? Task.FromResult(Users.FirstOrDefault(x => x.Id == (Guid)args![0]!)) : throw new Exception(name));
        Service = new(quotations, requests, requestItems, items, orders, suppliers, approvals, history, users, NullLogger<QuotationService>.Instance);
    }

    public Task Submit() => Service.SubmitForApprovalAsync(Quotation.Id);
    public Task Approve() => Service.ApproveAsync(Quotation.Id, new ApprovalDecisionDto { UserId = Users[0].Id });
    private static Task Add<T>(List<T> list, object?[]? args) { list.Add((T)args![0]!); return Task.CompletedTask; }
}

public class Stub<T> : DispatchProxy where T : class
{
    private Func<string, object?[]?, object?> handler = null!;
    public static T Create(Func<string, object?[]?, object?> handler)
    {
        var proxy = Create<T, Stub<T>>();
        ((Stub<T>)(object)proxy).handler = handler;
        return proxy;
    }
    protected override object? Invoke(MethodInfo? method, object?[]? args) => handler(method!.Name, args);
}

sealed class CheckIdentityHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Check-Role", out var role)) return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new[] { new Claim(ClaimTypes.Role, role.ToString()), new Claim(ClaimTypes.NameIdentifier, Request.Headers["Check-User"].ToString()) };
        return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
    }
}

sealed class CheckCurrentUser(IHttpContextAccessor accessor) : ICurrentUserService
{
    public Guid UserId => Guid.Parse(accessor.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public string Email => "check@example.invalid";
    public string Name => "Check";
    public string Role => accessor.HttpContext!.User.FindFirstValue(ClaimTypes.Role)!;
    public bool IsAuthenticated => accessor.HttpContext!.User.Identity!.IsAuthenticated;
}

sealed class MemoryFileStorage : IFileStorage
{
    private readonly Dictionary<string, byte[]> files = [];
    public async Task<string> UploadAsync(Stream content, string keyPrefix, string fileExtension, string contentType, CancellationToken cancellationToken = default, long? contentLength = null)
    {
        var key = $"{keyPrefix}/{Guid.NewGuid():N}{fileExtension}";
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        files[key] = buffer.ToArray();
        return key;
    }
    public Task<Stream?> DownloadAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<Stream?>(files.TryGetValue(key, out var data) ? new MemoryStream(data) : null);
    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(files.ContainsKey(key));
    public Task DeleteAsync(string key, CancellationToken cancellationToken = default) { files.Remove(key); return Task.CompletedTask; }
}
