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
using var client=new HttpClient{BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single())};

internal static class ReceiptChecks
{
    public static async Task RunAsync()
    {
// Actual receipt service must save the NF and quantities together, exactly once.
var receiptOrder=new PurchaseOrder(Guid.NewGuid(),Guid.NewGuid(),"OC-NF-CHECK",null);
receiptOrder.ChangeStatus(PurchaseOrderStatus.Approved);
receiptOrder.AddItem(Guid.NewGuid(),10m,"UN",2m);
var receiver=new User("Local","Check","local@example.invalid","unused",Guid.NewGuid());
Receipt? savedReceipt=null;var receiptSaves=0;
var receiptRepository=AuditStub<IReceiptRepository>.Make((name,a)=>name switch {
 "AddAsync"=>CaptureReceipt((Receipt)a![0]!), "SaveChangesAsync"=>SaveReceipt(), _=>throw new Exception(name)
});
Task CaptureReceipt(Receipt receipt) {savedReceipt=receipt;return Task.CompletedTask;}
Task SaveReceipt() {Require(savedReceipt?.InvoiceFilePath=="private/nf.pdf","NF must be linked before SaveChanges");receiptSaves++;return Task.CompletedTask;}
var orderRepository=AuditStub<IPurchaseOrderRepository>.Make((name,a)=>name switch {
 "GetWithItemsByIdAsync"=>Task.FromResult<PurchaseOrder?>(receiptOrder),"Update"=>null,_=>throw new Exception(name)
});
var userRepository=AuditStub<IUserRepository>.Make((name,a)=>name=="GetByIdAsync"?Task.FromResult<User?>(receiver):throw new Exception(name));
var actualReceiptService=new ReceiptService(receiptRepository,orderRepository,userRepository);
var receiptInput=new ReceivePurchaseOrderDto {ReceivedByUserId=receiver.Id,InvoiceNumber="NF-CHECK",InvoiceFileName="nf.pdf",InvoiceFilePath="private/nf.pdf",Items=[new(){PurchaseOrderItemId=receiptOrder.Items.Single().Id,QuantityReceived=2m}]};
var createdReceipt=await actualReceiptService.ReceiveAsync(receiptOrder.Id,receiptInput);
Require(receiptSaves==1 && createdReceipt!.InvoiceFileName=="nf.pdf" && receiptOrder.Items.Single().QuantityReceived==2m,"Partial receipt and NF saved in one operation");
var poisoned=JsonSerializer.Deserialize<ReceivePurchaseOrderDto>("{\"InvoiceFilePath\":\"untrusted/path.pdf\",\"InvoiceFileName\":\"forged.pdf\"}")!;
Require(poisoned.InvoiceFilePath==null && poisoned.InvoiceFileName==null,"Client cannot forge storage metadata");
    }
    private static void Require(bool valid,string message) { if(!valid) throw new Exception(message); }
}
