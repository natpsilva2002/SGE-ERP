using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SGE.API.Controllers.Companies;
using SGE.Application.DTOs.Supplier;
using SGE.Application.Services.Companies;
using SGE.Domain.Entities.Companies;
using SGE.Persistence.Contexts;
using SGE.Persistence.Repositories.Companies;

var connection = Environment.GetEnvironmentVariable("SGE_CHECK_DB") ?? throw new Exception("Set SGE_CHECK_DB to an isolated PostgreSQL test database.");
if (new NpgsqlConnectionStringBuilder(connection).Database != "sge_supplier_checks")
    throw new Exception("Only the isolated sge_supplier_checks database is allowed.");
var options = new DbContextOptionsBuilder<SgeDbContext>().UseNpgsql(connection).Options;
await using (var setup = new SgeDbContext(options))
{
    await setup.Database.EnsureCreatedAsync();
    Check(!await setup.Suppliers.AnyAsync(), "Use a fresh test container; existing data must not be changed.");
}

await using var context = new SgeDbContext(options);
var service = Service(context);
var first = await service.CreateAsync(Create("12.345.678/0001-90"));
Check(first.Document == "12345678000190", "new document is normalized");
await Duplicate(() => service.CreateAsync(Create("12345678000190")));
await Duplicate(() => service.CreateAsync(Create("12.345.678/0001-90")));
var sameDocument = Update("12.345.678/0001-90");
sameDocument.CorporateName = "Updated supplier";
var updated = await service.UpdateAsync(first.Id, sameDocument);
Check(updated!.CorporateName == "Updated supplier", "editing unchanged document excludes itself");
var second = await service.CreateAsync(Create("98.765.432/0001-10"));
await Duplicate(() => service.UpdateAsync(second.Id, Update(first.Document)));
var cpf = await service.CreateAsync(Create("123.456.789-01"));
Check(cpf.Document == "12345678901", "CPF is normalized");
await Duplicate(() => service.CreateAsync(Create("12345678901")));

// Keep historical formatting and records intact while matching them by digits.
var legacy = new Supplier(null, "Legacy", "Legacy", "11.222.333/0001-44", "", "", "", "", "", null, "", "", "", "");
context.Suppliers.Add(legacy);
await context.SaveChangesAsync();
await Duplicate(() => service.CreateAsync(Create("11222333000144")));
Check(legacy.Document == "11.222.333/0001-44", "legacy document remains unchanged");

// Start all requests only after every repository pre-check has observed no duplicate.
// The real existing PostgreSQL unique index must decide the winner.
await RaceCreate("22.333.444/0001-55", "22333444000155");
await RaceUpdate();

// HTTP controller returns a friendly conflict for both create and edit.
var controller = new SupplierController(service);
var duplicateCreate = await controller.Create(Create(first.Document));
var duplicateEdit = await controller.Update(second.Id, Update(first.Document));
Check(duplicateCreate.Result is ConflictObjectResult && duplicateEdit.Result is ConflictObjectResult, "duplicate create/update return HTTP 409");
Check(JsonSerializer.Serialize(((ConflictObjectResult)duplicateCreate.Result!).Value).Contains("documento"), "friendly document message is returned");
Console.WriteLine("PASS: real PostgreSQL create/edit, CPF/CNPJ formatting, self-exclusion, historical formatting, friendly HTTP 409 and concurrent create/update.");

SupplierService Service(SgeDbContext db) => new(new SupplierRepository(db), new CompanyRepository(db));

async Task RaceCreate(string formatted, string digits)
{
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var ready = 0;
    async Task<bool> Attempt(string document)
    {
        await using var db = new SgeDbContext(options);
        var repository = new RacingRepository(db, async () => { if (Interlocked.Increment(ref ready) == 2) gate.SetResult(); await gate.Task; });
        var concurrent = new SupplierService(repository, new CompanyRepository(db));
        try { await concurrent.CreateAsync(Create(document)); return true; }
        catch (InvalidOperationException ex) when (ex.Message == Supplier.DuplicateDocumentMessage) { return false; }
    }
    var results = await Task.WhenAll(Attempt(formatted), Attempt(digits));
    Check(results.Count(x => x) == 1, "concurrent normalized inserts have exactly one winner");
}

async Task RaceUpdate()
{
    var a = await service.CreateAsync(Create("33444555000166"));
    var b = await service.CreateAsync(Create("44555666000177"));
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var ready = 0;
    async Task<bool> Attempt(Guid id, string document)
    {
        await using var db = new SgeDbContext(options);
        var repository = new RacingRepository(db, async () => { if (Interlocked.Increment(ref ready) == 2) gate.SetResult(); await gate.Task; });
        var concurrent = new SupplierService(repository, new CompanyRepository(db));
        try { await concurrent.UpdateAsync(id, Update(document)); return true; }
        catch (InvalidOperationException ex) when (ex.Message == Supplier.DuplicateDocumentMessage) { return false; }
    }
    var results = await Task.WhenAll(Attempt(a.Id, "55.666.777/0001-88"), Attempt(b.Id, "55666777000188"));
    Check(results.Count(x => x) == 1, "concurrent normalized edits have exactly one winner");
}

static CreateSupplierDto Create(string document) => new() { Document = document, CorporateName = "Check supplier", TradeName = "Check supplier" };
static UpdateSupplierDto Update(string document) => new() { Document = document, CorporateName = "Check supplier", TradeName = "Check supplier" };
static void Check(bool value, string message) { if (!value) throw new Exception(message); }
static async Task Duplicate(Func<Task> action)
{
    try { await action(); }
    catch (InvalidOperationException ex) when (ex.Message == Supplier.DuplicateDocumentMessage) { return; }
    throw new Exception("Expected a friendly duplicate-document rejection.");
}

sealed class RacingRepository(SgeDbContext context, Func<Task> gate) : SupplierRepository(context)
{
    public override async Task SaveChangesAsync() { await gate(); await base.SaveChangesAsync(); }
}
