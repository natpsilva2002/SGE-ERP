using Microsoft.EntityFrameworkCore;
using Npgsql;
using SGE.Persistence.Contexts;
using SGE.Application.DTOs.PurchaseOrder;
using SGE.Application.Interfaces.Repositories.Administration;
using SGE.Domain.Entities.Administration;
using SGE.Domain.Enums;
using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SGE.API.Controllers.Purchasing;
using SGE.API.Services;
using SGE.API.Services.FileStorage;
using SGE.Application.DTOs.Payment;
using SGE.Application.DTOs.Quotation;
using SGE.Application.DTOs.Receipt;
using SGE.Application.DTOs.ServiceOrder;
using SGE.Application.Interfaces.Repositories.Purchasing;
using SGE.Application.Interfaces.Services.Authentication;
using SGE.Application.Interfaces.Services.Purchasing;
using SGE.Application.Security;
using SGE.Application.Services.Purchasing;
using SGE.Domain.Entities.Purchasing;

// Regression checks: real HTTP/controllers, isolated PostgreSQL metadata ledger and simulated private storage. Never use a production database.
if(args.Contains("--pdf-only")) {
 var pdf=new SGE.Infrastructure.Pdf.ServiceOrderPdfService().Generate(new ServiceOrderDto {
  Id=Guid.NewGuid(),Number="OS-AUDIT",CreatedAt=DateTime.UtcNow,PurchaseRequestNumber="REQ-AUDIT",
  WorkName="Obra de teste",SupplierName="Prestador de teste",ServiceDescription="Serviço de teste",
  ContractedValue=1000m,CurrentContractedValue=1000m,CurrentContractedQuantity=10m,EstimatedQuantity=10m,
  Unit="UN",ExecutionStatus=SGE.Domain.Enums.ServiceOrderExecutionStatus.Released,IsReleasedForExecution=true,
  PaymentStatus=SGE.Domain.Enums.ServiceOrderPaymentStatus.Unpaid,AmountPending=1000m
 });
 using var input=new MemoryStream(pdf);using var document=PdfSharp.Pdf.IO.PdfReader.Open(input,PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
 if(!pdf.AsSpan().StartsWith("%PDF-"u8)||document.PageCount==0)throw new Exception("Invalid OS PDF");
 if(args.Contains("--preview-fixture")) {
  var folder=args.FirstOrDefault(arg=>arg.StartsWith("--fixture-dir="))?[14..] ?? Path.Combine("frontend",".angular","attachment-preview-check");Directory.CreateDirectory(folder);
  using var preview=new PdfSharp.Pdf.PdfDocument();preview.AddPage(document.Pages[0]);preview.AddPage(document.Pages[0]);
  preview.Save(Path.Combine(folder,"sample.pdf"));
 }
 Console.WriteLine($"PASS: official OS PDF generated and parsed ({pdf.Length} bytes, {document.PageCount} pages); no real database or records.");return;
}
await ReceiptChecks.RunAsync();
if(args.Contains("--receipt-only")) {Console.WriteLine("PASS: real receipt service saves NF and partial quantities together once; client storage keys ignored.");return;}
var connection = Environment.GetEnvironmentVariable("SGE_ATTACHMENT_CHECKS_CONNECTION")
    ?? throw new Exception("Set SGE_ATTACHMENT_CHECKS_CONNECTION to a local sge_attachment_checks database.");
var connectionSettings = new NpgsqlConnectionStringBuilder(connection);
if (connectionSettings.Database != "sge_attachment_checks" || !new[] { "localhost", "127.0.0.1" }.Contains(connectionSettings.Host))
    throw new Exception("Only local sge_attachment_checks is permitted.");
await using var ledger = new NpgsqlConnection(connection);
await ledger.OpenAsync();
await using (var create = new NpgsqlCommand("CREATE TABLE IF NOT EXISTS attachment_check_metadata (id uuid PRIMARY KEY, run_id uuid, flow text)", ledger))
    await create.ExecuteNonQueryAsync();
var runId = Guid.NewGuid();
var accessor = new Microsoft.AspNetCore.Http.HttpContextAccessor();
int SavedCount(string flow) {
    using var command = new NpgsqlCommand("SELECT COUNT(*) FROM attachment_check_metadata WHERE run_id=@run AND flow=@flow", ledger);
    command.Parameters.AddWithValue("run",runId); command.Parameters.AddWithValue("flow",flow);
    return Convert.ToInt32(command.ExecuteScalar());
}
var storage = new AuditStorage();
var records = new Dictionary<string,List<Document>>();
var passed = new List<string>{"Real ReceiptService: partial quantities and NF saved together once; JSON storage keys ignored."};
int metadataCount=0;int? failMetadataAt=null;
var orderId=Guid.NewGuid(); var parentId=Guid.NewGuid(); var supplierId=Guid.NewGuid();
Document Add(string flow,string name,string key,string ct) { var doc=new Document(Guid.NewGuid(),name,key,ct); if(!records.ContainsKey(flow)) records[flow]=[];records[flow].Add(doc);
    var db=accessor.HttpContext!.RequestServices.GetRequiredService<SgeDbContext>();
    db.Database.ExecuteSqlInterpolated($"INSERT INTO attachment_check_metadata(id,run_id,flow) VALUES ({doc.Id},{runId},{flow})");
    if(++metadataCount==failMetadataAt) throw new IOException("Injected persistence failure after write");
    return doc; }
Document? Get(string flow,Guid id)=>records.GetValueOrDefault(flow)?.FirstOrDefault(x=>x.Id==id);
Task<(string FilePath,string FileName,string ContentType)?> FileData(string flow,Guid id) { var d=Get(flow,id);return Task.FromResult<(string,string,string)?>(d==null?null:(d.Key,d.Name,d.ContentType)); }
Task<(bool Deleted,string? FilePath)> Delete(string flow,Guid id){var d=Get(flow,id);if(d!=null)records[flow].Remove(d);return Task.FromResult((d!=null,d?.Key));}
var so=AuditStub<IServiceOrderService>.Make((name,a)=>name switch {
  "AddAttachmentAsync"=>AddSo("os",a!), "AddPaymentAttachmentAsync"=>AddSo("os-payment",a!),
  "GetAttachmentAsync"=>FileData("os",(Guid)a![1]!), "GetPaymentAttachmentAsync"=>FileData("os-payment",(Guid)a![2]!),
  "DeleteAttachmentAsync"=>Delete("os",(Guid)a![1]!),
  "AttachContractAsync"=>AttachContract(a!), "GetContractAsync"=>GetContract(), _=>throw new Exception("Unexpected SO operation "+name)
});
Task<ServiceOrderDto?> AddSo(string flow,object?[] a){Add(flow,(string)a[2]!, (string)a[3]!, (string)a[4]!);return Task.FromResult<ServiceOrderDto?>(new(){Id=orderId});}
Task<ServiceOrderDto?> AttachContract(object?[] a){Add("contract",(string)a[1]!, (string)a[2]!,"application/pdf");return Task.FromResult<ServiceOrderDto?>(new(){Id=orderId});}
Task<(string FilePath,string FileName)?> GetContract(){var d=records.GetValueOrDefault("contract")?.LastOrDefault();return Task.FromResult<(string,string)?>(d==null?null:(d.Key,d.Name));}
var measurements=AuditStub<IServiceMeasurementService>.Make((name,a)=>name switch {
  "AddAttachmentAsync"=>AddMeasurement(a!), "GetAttachmentAsync"=>FileData("measurement",(Guid)a![2]!), _=>throw new Exception(name)
});
Task<ServiceMeasurementDto?> AddMeasurement(object?[] a){Add("measurement",(string)a[2]!, (string)a[3]!, (string)a[4]!);return Task.FromResult<ServiceMeasurementDto?>(new(){Id=parentId});}
var amendments=AuditStub<IServiceOrderAmendmentService>.Make((name,a)=>name switch {
  "AddAttachmentAsync"=>AddAmendment(a!), "GetAttachmentAsync"=>FileData("amendment",(Guid)a![2]!), "DeleteAttachmentAsync"=>Delete("amendment",(Guid)a![2]!), _=>throw new Exception(name)
});
Task<ServiceOrderAmendmentDto?> AddAmendment(object?[] a){Add("amendment",(string)a[2]!, (string)a[3]!, (string)a[4]!);return Task.FromResult<ServiceOrderAmendmentDto?>(new(){Id=parentId});}
var payments=AuditStub<IPaymentService>.Make((name,a)=>name switch {
  "AddAttachmentAsync"=>AddPayment(a!), "GetAttachmentAsync"=>FileData("payment",(Guid)a![1]!), "DeleteAttachmentAsync"=>Delete("payment",(Guid)a![1]!), _=>throw new Exception(name)
});
Task<PaymentDto?> AddPayment(object?[] a){Add("payment",(string)a[1]!, (string)a[2]!, (string)a[3]!);return Task.FromResult<PaymentDto?>(new(){Id=parentId});}
var receipts=AuditStub<IReceiptService>.Make((name,a)=>name switch {
  "ReceiveAsync"=>Receive(a!), "AttachInvoiceAsync"=>AddInvoice(a!), "GetInvoiceAsync"=>InvoiceData(), _=>throw new Exception(name)
});
Task<ReceiptDto?> Receive(object?[] a) {
    var dto=(ReceivePurchaseOrderDto)a[1]!;
    Require(dto.InvoiceFilePath!=null && dto.InvoiceFileName!=null,"NF metadata must be passed to ReceiveAsync before persistence.");
    Add("invoice",dto.InvoiceFileName!,dto.InvoiceFilePath!,"application/pdf");
    return Task.FromResult<ReceiptDto?>(new(){Id=parentId,InvoiceFileName=dto.InvoiceFileName});
}
Task<ReceiptDto?> AddInvoice(object?[] a){if(a[3] is string key)Add("invoice",(string)a[2]!,key,"application/pdf");return Task.FromResult<ReceiptDto?>(new(){Id=parentId});}
Task<(string FilePath,string FileName)?> InvoiceData(){var d=records.GetValueOrDefault("invoice")?.LastOrDefault();return Task.FromResult<(string,string)?>(d==null?null:(d.Key,d.Name));}
var quotations=AuditStub<IQuotationService>.Make((name,a)=>name switch {
  "AddAttachmentAsync"=>AddQuote(a!), "GetAttachmentAsync"=>FileData("quotation",(Guid)a![1]!), _=>throw new Exception(name)
});
Task<QuotationDto?> AddQuote(object?[] a){Add("quotation",(string)a[2]!, (string)a[3]!, (string)a[4]!);return Task.FromResult<QuotationDto?>(new(){Id=orderId});}

var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],EnvironmentName="AttachmentAudit"});
builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddSingleton<Microsoft.AspNetCore.Http.IHttpContextAccessor>(accessor);
builder.Services.AddDbContext<SgeDbContext>(options=>options.UseNpgsql(connection));
builder.Services.AddScoped<AttachmentTransactionFilter>();
builder.Services.AddSingleton(AuditStub<IPurchaseOrderService>.Make((_,_)=>throw new Exception("Unexpected purchase order service call")));
builder.Services.AddSingleton(AuditStub<IPurchaseOrderPdfService>.Make((_,_)=>throw new Exception("Unexpected PDF service call")));
builder.Services.AddControllers().AddApplicationPart(typeof(ServiceOrderController).Assembly);
builder.Services.AddAuthentication("AuditIdentity").AddScheme<AuthenticationSchemeOptions,AuditIdentity>("AuditIdentity",_=>{});builder.Services.AddAuthorization();
builder.Services.AddSingleton(so);builder.Services.AddSingleton(measurements);builder.Services.AddSingleton(amendments);builder.Services.AddSingleton(payments);builder.Services.AddSingleton(receipts);builder.Services.AddSingleton(quotations);
builder.Services.AddSingleton<IFileStorage>(storage);builder.Services.AddSingleton<ICurrentUserService>(new AuditUser());builder.Services.AddSingleton<ExcelExportService>();
builder.Services.AddSingleton(AuditStub<IServiceOrderPdfService>.Make((_,_)=>throw new Exception("PDF service not needed")));
await using var app=builder.Build();
app.Use(async (context,next)=> {
 try {await next();}
 catch(Exception error) {Console.Error.WriteLine("ATTACHMENT_CHECK_SERVER_FAILURE: "+error);throw;}
});
app.UseAuthentication();app.UseAuthorization();app.MapControllers();await app.StartAsync();
using var client=new HttpClient{BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single())};
var finance=new[]{AppRoles.Finance,AppRoles.Admin};
var flows=new[]{
 new Flow("os",$"/api/ServiceOrder/{orderId}/attachments","files",finance,finance,true),
 new Flow("os-payment",$"/api/ServiceOrder/{orderId}/payments/{parentId}/attachments","files",finance,finance,false),
 new Flow("measurement",$"/api/ServiceOrder/{orderId}/measurements/{parentId}/attachments","files",finance,finance,false),
 new Flow("amendment",$"/api/ServiceOrder/{orderId}/amendments/{parentId}/attachments","files",[AppRoles.Admin],finance,true),
 new Flow("payment",$"/api/Payment/{parentId}/attachments","files",finance,finance,true),
 new Flow("quotation",$"/api/Quotation/{orderId}/attachments","files",[AppRoles.Buyer,AppRoles.Admin],[AppRoles.Buyer,AppRoles.Finance,AppRoles.Admin],false),
 new Flow("contract",$"/api/ServiceOrder/{orderId}/contract","file",finance,finance,false),
 new Flow("invoice",$"/api/Receipt/{parentId}/invoice","file",[AppRoles.Warehouse,AppRoles.Admin],[AppRoles.Buyer,AppRoles.Warehouse,AppRoles.Finance,AppRoles.Admin],false)
};
if(args.Contains("--formats-only")) {
 Role(AppRoles.Admin);
 foreach(var flow in flows) {
  var formats=flow.Name=="contract"?new[]{"pdf","doc","docx"}:flow.Name is "os" or "invoice"?new[]{"pdf","jpg","jpeg","png"}:new[]{"pdf","jpg","jpeg","png","doc","docx","xls","xlsx"};
  foreach(var extension in formats) {records[flow.Name]=[];using var upload=await Upload(flow,[Small("audit."+extension)]);Require(upload.StatusCode==HttpStatusCode.OK,$"{flow.Name} {extension} upload");var doc=records[flow.Name].Single();using var download=await client.GetAsync(DownloadPath(flow,doc));Require(download.StatusCode==HttpStatusCode.OK,"Download format");Require((await download.Content.ReadAsByteArrayAsync()).SequenceEqual("audit"u8.ToArray()),"Format bytes preserved");}
  passed.Add(flow.Name+": "+string.Join(", ",formats));
 }
 await app.StopAsync();Console.WriteLine(JsonSerializer.Serialize(new{formatsPassed=passed},new JsonSerializerOptions{WriteIndented=true}));return;
}
foreach(var flow in flows){
 foreach(var role in new[]{"", "SemPermissao",AppRoles.Buyer,AppRoles.Warehouse,AppRoles.Finance,AppRoles.Admin}){
  Role(role);records[flow.Name]=[];using var upload=await Upload(flow,[Small("audit.pdf")]);
  var allowed=flow.UploadRoles.Contains(role);Require(upload.StatusCode==(allowed?HttpStatusCode.OK:role==""?HttpStatusCode.Unauthorized:HttpStatusCode.Forbidden),$"{flow.Name} upload role {role}: {upload.StatusCode}");
  if(!allowed)continue;var doc=records[flow.Name].Single();
  foreach(var reader in new[]{"","SemPermissao",AppRoles.Buyer,AppRoles.Warehouse,AppRoles.Finance,AppRoles.Admin}){
   Role(reader);using var download=await client.GetAsync(DownloadPath(flow,doc));var readAllowed=flow.ReadRoles.Contains(reader);
   Require(download.StatusCode==(readAllowed?HttpStatusCode.OK:reader==""?HttpStatusCode.Unauthorized:HttpStatusCode.Forbidden),$"{flow.Name} download role {reader}: {download.StatusCode}");
   if(readAllowed)Require((await download.Content.ReadAsByteArrayAsync()).SequenceEqual("audit"u8.ToArray()),"Uploaded bytes preserved");
  }
  if(flow.CanDelete){Role(role);using var deleted=await client.DeleteAsync(DownloadPath(flow,doc));Require(deleted.StatusCode==HttpStatusCode.NoContent,"Delete succeeds");Require(!await storage.ExistsAsync(doc.Key),"Delete removes only selected object");}
 }
 passed.Add(flow.Name+": actual HTTP upload/download role matrix, multipart fields, bytes and supported delete.");
}

// Every failure must roll back new metadata and preserve documents from earlier requests.
var osFlow=flows.Single(x=>x.Name=="os");Role(AppRoles.Admin);records["os"]=[];
var beforeInvalid=SavedCount("os");
using(var invalid=await Upload(osFlow,[Small("good.pdf"),new UploadFile("too-big.pdf",new byte[11*1024*1024])])) {
 Require(invalid.StatusCode==HttpStatusCode.BadRequest,"Invalid second file rejected");
 Require(records["os"].Count==0 && SavedCount("os")==beforeInvalid,"All files must be validated before any metadata is saved");
}
foreach(var flow in flows.Where(x=>new[]{"os","os-payment","measurement","amendment","payment"}.Contains(x.Name))) {
 Role(AppRoles.Admin);records[flow.Name]=[];
 using(var existing=await Upload(flow,[Small("previous.pdf")])) Require(existing.StatusCode==HttpStatusCode.OK,"Seed previous document");
 var previous=records[flow.Name].Single();var before=SavedCount(flow.Name);
 storage.FailAtUpload=storage.UploadCount+2;
 using(var failed=await Upload(flow,[Small("first.pdf"),Small("second.pdf")])) Require(failed.StatusCode==HttpStatusCode.InternalServerError,"Injected storage failure must fail request");
 Require(SavedCount(flow.Name)==before,"Failed batch must roll back all new metadata");
 Require(await storage.ExistsAsync(previous.Key),"Previous attachment must survive");
 using(var download=await client.GetAsync(DownloadPath(flow,previous))) Require(download.StatusCode==HttpStatusCode.OK,"Previous download must work");
 foreach(var doc in records[flow.Name].Where(d=>d.Id!=previous.Id)) Require(!await storage.ExistsAsync(doc.Key),"Failed batch objects cleaned up");
 storage.FailAtUpload=null;passed.Add(flow.Name+": rollback after second upload failure preserves prior document.");
}
foreach(var flow in flows.Where(x=>new[]{"os","os-payment","measurement","amendment","payment"}.Contains(x.Name))) {
 Role(AppRoles.Admin);records[flow.Name]=[];
 using(var previousUpload=await Upload(flow,[Small("previous.pdf")])) Require(previousUpload.StatusCode==HttpStatusCode.OK,"Seed prior document");
 var previous=records[flow.Name].Single();var before=SavedCount(flow.Name);failMetadataAt=metadataCount+2;
 using(var failed=await Upload(flow,[Small("first.pdf"),Small("second.pdf")])) Require(failed.StatusCode==HttpStatusCode.InternalServerError,"Injected metadata failure must fail request");
 Require(SavedCount(flow.Name)==before,"Persistence failure rolls back every write in batch");
 Require(await storage.ExistsAsync(previous.Key),"Prior file survives persistence failure");
 foreach(var doc in records[flow.Name].Where(d=>d.Id!=previous.Id)) Require(!await storage.ExistsAsync(doc.Key),"Uncommitted objects cleaned up");
 failMetadataAt=null;passed.Add(flow.Name+": metadata failure rolls back batch and preserves prior file.");
}
Role(AppRoles.Admin);records["os"]=[];
var large=new byte[8*1024*1024];
using(var upload=await Upload(osFlow,Enumerable.Range(0,4).Select(i=>new UploadFile($"valid-{i}.pdf",large)).ToArray()))
 Require(upload.StatusCode==HttpStatusCode.OK && records["os"].Count==4,"Four valid 8 MiB files must upload successfully");
passed.Add("OS: 4 x 8 MiB accepted within documented batch limit.");
records["os"]=[];var beforeLimit=SavedCount("os");
using(var overLimit=await Upload(osFlow,Enumerable.Range(0,8).Select(i=>new UploadFile($"limit-{i}.pdf",new byte[9*1024*1024])).ToArray()))
 Require(overLimit.StatusCode==HttpStatusCode.BadRequest && SavedCount("os")==beforeLimit && records["os"].Count==0,"72 MiB batch must be rejected before saving metadata");
passed.Add("OS: batch above 70 MiB rejected before uploading or saving any file.");

// The actual new-receipt multipart route must pass NF to ReceiveAsync, not persist then attach.
var receiveFlow=new Flow("invoice",$"/api/PurchaseOrder/{orderId}/receive","invoiceFile",[AppRoles.Warehouse,AppRoles.Admin],[AppRoles.Buyer,AppRoles.Warehouse,AppRoles.Finance,AppRoles.Admin],false);
foreach(var role in new[]{"","SemPermissao",AppRoles.Buyer,AppRoles.Warehouse,AppRoles.Finance,AppRoles.Admin}) {
 Role(role);records["invoice"]=[];
 using var upload=await Upload(receiveFlow,[new UploadFile("nf.pdf","audit"u8.ToArray(),"application/octet-stream")]);
 var allowed=receiveFlow.UploadRoles.Contains(role);
 Require(upload.StatusCode==(allowed?HttpStatusCode.OK:role==""?HttpStatusCode.Unauthorized:HttpStatusCode.Forbidden),"Receive with NF role "+role);
 if(allowed) {using var download=await client.GetAsync($"/api/Receipt/{parentId}/invoice");Require(download.StatusCode==HttpStatusCode.OK && (await download.Content.ReadAsByteArrayAsync()).SequenceEqual("audit"u8.ToArray()),"NF download bytes");}
}
Role(AppRoles.Admin);
using(var missing=await Upload(receiveFlow,[])) Require(missing.StatusCode==HttpStatusCode.BadRequest,"New receipt requires NF");
passed.Add("New receipt: multipart NF with generic MIME, download, required NF and all role permissions.");

// Real quotation service: removal is permitted by CanAddAttachments even while approval is pending.
var q=new Quotation(Guid.NewGuid(),"QUO-AUDIT");var qa=new QuotationAttachment(q.Id,supplierId,"kept.pdf","private/kept.pdf","application/pdf",5,Guid.NewGuid());q.Attachments.Add(qa);q.SubmitForApproval();
var repository=AuditStub<IQuotationRepository>.Make((name,a)=>name switch {"GetByIdWithApprovalsAsync"=>Task.FromResult<Quotation?>(q),"WithAttachmentLockAsync"=>((Func<Task<bool>>)a![1]!)(),"SaveChangesAsync"=>Task.CompletedTask,_=>throw new Exception(name)});
var service=new QuotationService(repository,null!,null!,null!,null!,null!,null!,null!,null!,NullLogger<QuotationService>.Instance);
var blocked=false;try { await service.DeleteAttachmentAsync(q.Id,qa.Id,Guid.NewGuid()); }catch(InvalidOperationException){blocked=true;}
Require(blocked && qa.IsCurrent,"Pending quotation removal must be blocked and preserve the current document");
passed.Add("Quotation: pending removal rejected by actual application service.");
await app.StopAsync();Console.WriteLine(JsonSerializer.Serialize(new{passed},new JsonSerializerOptions{WriteIndented=true}));

void Role(string role){client.DefaultRequestHeaders.Remove("Audit-Role");if(role!="")client.DefaultRequestHeaders.Add("Audit-Role",role);}
static UploadFile Small(string name)=>new(name,"audit"u8.ToArray());
async Task<HttpResponseMessage> Upload(Flow flow,UploadFile[] files){using var body=new MultipartFormDataContent();body.Add(new StringContent("{\"items\":[{\"purchaseOrderItemId\":\"00000000-0000-0000-0000-000000000002\",\"quantityReceived\":1}]}"),"payload");body.Add(new StringContent("1"),"type");body.Add(new StringContent(supplierId.ToString()),"supplierId");body.Add(new StringContent("NF-AUDIT"),"invoiceNumber");foreach(var f in files){var data=new ByteArrayContent(f.Bytes);data.Headers.ContentType=new(f.ContentType ?? (Path.GetExtension(f.Name).ToLowerInvariant() switch {".jpg" or ".jpeg"=>"image/jpeg",".png"=>"image/png",".doc"=>"application/msword",".docx"=>"application/vnd.openxmlformats-officedocument.wordprocessingml.document",".xls"=>"application/vnd.ms-excel",".xlsx"=>"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",_=>"application/pdf"}));body.Add(data,flow.Field,f.Name);}return await client.PostAsync(flow.Path,body);}
static string DownloadPath(Flow flow,Document doc)=>flow.Name is "contract" or "invoice"?flow.Path:flow.Path+"/"+doc.Id;
static void Require(bool valid,string text){if(!valid)throw new Exception(text);}
record Document(Guid Id,string Name,string Key,string ContentType);
record UploadFile(string Name,byte[] Bytes,string? ContentType=null);
record Flow(string Name,string Path,string Field,string[] UploadRoles,string[] ReadRoles,bool CanDelete);
public class AuditStub<T>:DispatchProxy where T:class{private Func<string,object?[]?,object?> handler=null!;public static T Make(Func<string,object?[]?,object?> action){var value=Create<T,AuditStub<T>>();((AuditStub<T>)(object)value).handler=action;return value;}protected override object? Invoke(MethodInfo? method,object?[]? args)=>handler(method!.Name,args);}
sealed class AuditUser:ICurrentUserService{public Guid UserId=>Guid.Parse("00000000-0000-0000-0000-000000000001");public string Name=>"Audit";public string Email=>"audit@example.invalid";public string Role=>AppRoles.Admin;public bool IsAuthenticated=>true;}
sealed class AuditIdentity(IOptionsMonitor<AuthenticationSchemeOptions> options,ILoggerFactory logger,UrlEncoder encoder):AuthenticationHandler<AuthenticationSchemeOptions>(options,logger,encoder){protected override Task<AuthenticateResult> HandleAuthenticateAsync(){if(!Request.Headers.TryGetValue("Audit-Role",out var role))return Task.FromResult(AuthenticateResult.NoResult());return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,role.ToString())],Scheme.Name)),Scheme.Name)));}}
sealed class AuditStorage:IFileStorage{private readonly Dictionary<string,byte[]> objects=[];public int UploadCount;public int? FailAtUpload;public async Task<string> UploadAsync(Stream content,string prefix,string extension,string contentType,CancellationToken cancellationToken=default,long? contentLength=null){UploadCount++;if(UploadCount==FailAtUpload)throw new IOException("Simulated storage outage");var key=$"{prefix}/{Guid.NewGuid():N}{extension}";using var bytes=new MemoryStream();await content.CopyToAsync(bytes,cancellationToken);objects[key]=bytes.ToArray();return key;}public Task<Stream?> DownloadAsync(string key,CancellationToken cancellationToken=default)=>Task.FromResult<Stream?>(objects.TryGetValue(key,out var bytes)?new MemoryStream(bytes):null);public Task<bool> ExistsAsync(string key,CancellationToken cancellationToken=default)=>Task.FromResult(objects.ContainsKey(key));public Task DeleteAsync(string key,CancellationToken cancellationToken=default){objects.Remove(key);return Task.CompletedTask;}}
