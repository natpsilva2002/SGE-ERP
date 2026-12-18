import { build } from 'esbuild';
import { JSDOM } from 'jsdom';
import { mkdir, mkdtemp, readFile, writeFile } from 'node:fs/promises';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const dom = new JSDOM('<html><head><base href="/"></head><body></body></html>', { url: 'http://localhost', pretendToBeVisual: true });
for (const key of ['window','document','Node','HTMLElement','Element','Event','MouseEvent','Document','DocumentFragment','HTMLInputElement','MutationObserver','getComputedStyle','requestAnimationFrame','cancelAnimationFrame']) {
  Object.defineProperty(globalThis,key,{configurable:true,value:typeof dom.window[key]==='function'&&['getComputedStyle','requestAnimationFrame','cancelAnimationFrame'].includes(key)?dom.window[key].bind(dom.window):dom.window[key]});
}
await import('@angular/compiler');
const temp = await mkdtemp(join(root,'.angular','attachment-review-'));
const result = await build({stdin:{resolveDir:root,loader:'ts',contents:`
import '@angular/compiler';
import assert from 'node:assert/strict';
import { HttpClient } from '@angular/common/http';
import { Injector, runInInjectionContext, createComponent, provideZonelessChangeDetection } from '@angular/core';
import { createApplication } from '@angular/platform-browser';
import { MatDialog, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { AttachmentPreviewDialogComponent, previewKind } from './src/app/shared/attachments/attachment-preview-dialog.component';
import { FormBuilder } from '@angular/forms';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AuthService } from './src/app/core/auth/auth.service';
import { AppRoles } from './src/app/core/auth/app-roles';
import { ConfirmService } from './src/app/shared/feedback/confirm.service';
import { ToastService } from './src/app/shared/feedback/toast.service';
import { ServiceOrderService } from './src/app/features/service-orders/services/service-order.service';
import { ServiceOrderDetailComponent } from './src/app/features/service-orders/pages/service-order-detail/service-order-detail.component';
import { PurchaseOrderService } from './src/app/features/purchase-orders/services/purchase-order.service';
import { PurchaseOrderDetailComponent } from './src/app/features/purchase-orders/pages/purchase-order-detail/purchase-order-detail.component';
import { QuotationService } from './src/app/features/quotations/services/quotation.service';
import { QuotationDetailComponent } from './src/app/features/quotations/pages/quotation-detail/quotation-detail.component';
import { QuotationStatus } from './src/app/features/quotations/models/quotation-status';
const success=[];
const file={name:'comprovante.pdf',size:50,type:'application/pdf'};
const failure=()=>throwError(()=>({status:503,error:{message:'Falha de armazenamento simulada'}}));
const base={id:'order',number:'OS-AUDIT',createdAt:new Date().toISOString(),purchaseRequestId:'r',purchaseRequestNumber:'REQ',workName:'Obra local',supplierName:'Prestador local',supplierDocument:'',serviceDescription:'Serviço local',executionStatus:2,paymentStatus:1,isReleasedForExecution:true,contractedValue:1000,currentContractedValue:1000,currentContractedQuantity:100,estimatedQuantity:100,unit:'UN',remainingQuantity:100,remainingToMeasure:1000,approvedMeasuredAmount:100,committedMeasuredAmount:100,amountPaid:0,amountPending:1000,availableMeasuredToPay:100,availableToPay:100,availableAdvanceToPay:0,unmeasuredBalance:900,measuredQuantity:0,executionPercentage:0,physicalPercentage:0,financialPercentage:0,measurements:[],payments:[],advancePaymentRequests:[],attachments:[],amendments:[]};
let confirmed=true;
const common=[{provide:ActivatedRoute,useValue:{snapshot:{paramMap:{get:()=> 'order'}}}},{provide:FormBuilder,useValue:new FormBuilder()},
{provide:AuthService,useValue:{hasRole:roles=>roles.includes(AppRoles.Admin),getCurrentUser:()=>({id:'admin'})}},
{provide:MatDialog,useValue:{open(){}}},{provide:ToastService,useValue:{error(){},success(){},info(){}}},{provide:ConfirmService,useValue:{confirm:()=>of(confirmed)}}];
function make(Type, token, api){const injector=Injector.create({providers:[...common,{provide:token,useValue:api}]});return runInInjectionContext(injector,()=>new Type());}
let poPay=0;let poUploads=0;
const poOrder={id:'po',amountPending:1000,items:[]};
const po=make(PurchaseOrderDetailComponent,PurchaseOrderService,{pay:()=>{poPay++;return of({id:'payment-'+poPay,purchaseOrderId:'po'});},uploadPaymentAttachments:()=>++poUploads===1?failure():of({}),getById:()=>of(poOrder),getReceiptsByPurchaseOrder:()=>of([]),getPaymentsByPurchaseOrder:()=>of([])});
po.openPaymentDialog(poOrder);po.paymentForm.controls.amount.setValue(10);po.selectedPaymentFiles.set([file]);
po.submitPayment(poOrder);assert.equal(po.showPaymentDialog(),true);assert.equal(po.saving(),false);po.submitPayment(poOrder);
assert.equal(poPay,1);assert.equal(poUploads,2);assert.equal(po.pendingPaymentAttachmentId(),null);assert.equal(po.showPaymentDialog(),false);success.push('OC: repetir upload nao registra outro pagamento.');
let soPay=0;let soUploads=0;
const soApi={getById:()=>of(base),pay:()=>{soPay++;return of({...base,lastPaymentId:'p'+soPay,payments:[{id:'p'+soPay}],amountPaid:10*soPay});},uploadPaymentAttachments:()=>++soUploads===1?failure():of(base)};
const so=make(ServiceOrderDetailComponent,ServiceOrderService,soApi);so.serviceOrder.set(base);so.openPaymentDialog(base);so.paymentForm.controls.amount.setValue(10);so.selectedPaymentAttachmentFiles.set([file]);so.submitPayment(base);assert.equal(so.showPaymentDialog(),true);so.submitPayment(base);assert.equal(soPay,1);assert.equal(soUploads,2);assert.equal(so.pendingPaymentAttachmentId(),null);assert.equal(so.showPaymentDialog(),false);
success.push('OS: repetir upload nao registra outro pagamento.');
let measured=0;let measurementUploads=0;
const measure=make(ServiceOrderDetailComponent,ServiceOrderService,{getById:()=>of(base),createMeasurement:()=>{measured++;return of({id:'m'+measured});},uploadMeasurementAttachments:()=>{measurementUploads++;return measurementUploads===1?failure():of({});}});
measure.serviceOrder.set(base);measure.openCreateMeasurement();measure.measurementForm.patchValue({description:'Medição auditada',quantityMeasured:1,amount:10});measure.selectedMeasurementAttachmentFiles.set([file]);measure.submitMeasurementForm();assert.equal(measure.showMeasurementDialog(),true);assert.equal(measure.pendingMeasurementAttachmentId(),'m1');measure.submitMeasurementForm();assert.equal(measured,1);assert.equal(measurementUploads,2);assert.equal(measure.showMeasurementDialog(),false);
success.push('OS: repetir upload nao cria outra medicao.');
// Existing records can recover attachment uploads after a page reload.
po.purchaseOrder.set(poOrder);po.openPaymentAttachments({id:'historic-po-payment',amount:10,paymentDate:'2026-01-01T12:00:00Z',paymentMethod:0});po.selectedPaymentFiles.set([file]);po.submitPayment(poOrder);assert.equal(poPay,1);assert.equal(poUploads,3);
so.openPaymentAttachments({id:'historic-so-payment',amount:10,paymentDate:'2026-01-01T12:00:00Z',paymentMethod:0});so.selectedPaymentAttachmentFiles.set([file]);so.submitPayment(base);assert.equal(soPay,1);assert.equal(soUploads,3);
measure.openMeasurementAttachments({id:'historic-measurement',measurementDate:'2026-01-01',description:'Medicao existente',quantityMeasured:1,amount:10});measure.selectedMeasurementAttachmentFiles.set([file]);measure.submitMeasurementForm();assert.equal(measured,1);assert.equal(measurementUploads,3);
success.push('Historico: anexar a pagamentos OC/OS e medicao existentes nao cria nem edita o registro de origem.');
let quoteUploads=[];
const quote=make(QuotationDetailComponent,QuotationService,{uploadQuotationAttachments:(...args)=>{quoteUploads.push(args);return of(quote.quotation());}});
quote.quotation.set({id:'q',status:QuotationStatus.WaitingApproval,attachments:[{id:'current',supplierId:'s1',isCurrent:true}],supplierOffers:[]});
quote.selectedBudgetFiles.set([file]);quote.selectedBudgetSupplierId.set('s1');confirmed=false;quote.uploadBudgetAttachments('s1');assert.equal(quoteUploads.length,0);confirmed=true;quote.uploadBudgetAttachments('s1');assert.equal(quoteUploads[0][3],'current');quote.selectedBudgetFiles.set([file]);quote.selectedBudgetSupplierId.set('s2');quote.uploadBudgetAttachments('s2');assert.equal(quoteUploads[1][3],undefined);quote.quotation.set({...quote.quotation(),status:QuotationStatus.Approved});quote.selectedBudgetFiles.set([file]);quote.selectedBudgetSupplierId.set('s1');quote.uploadBudgetAttachments('s1');assert.equal(quoteUploads.length,2);success.push('Cotação: um vigente por fornecedor, confirmação de substituição/cancelamento e bloqueio após aprovação final.');
const app=await createApplication({providers:[provideZonelessChangeDetection(),provideRouter([]),...common,{provide:ServiceOrderService,useValue:soApi}]});
const host=document.createElement('app-service-order-detail');document.body.append(host);const ref=createComponent(ServiceOrderDetailComponent,{hostElement:host,environmentInjector:app.injector});app.attachView(ref.hostView);app.tick();
ref.instance.openPaymentDialog(base);app.tick();
let paymentForm=[...host.querySelectorAll('form')].find(f=>f.querySelector('h2')?.textContent.trim()==='Registrar pagamento');assert.ok(paymentForm);assert.equal(paymentForm.querySelectorAll('input[type=file]').length,1);
success.push('OS: seletor de comprovantes presente no formulario de pagamento.');
ref.instance.closePaymentDialog();ref.instance.openCreateMeasurement();app.tick();
let measureForm=[...host.querySelectorAll('form')].find(f=>f.querySelector('[formcontrolname="quantityMeasured"]'));assert.ok(measureForm);assert.equal(measureForm.querySelectorAll('input[type=file]').length,1);assert.doesNotMatch(measureForm.textContent,/Anexos do pagamento/);
const pickers=[...measureForm.querySelectorAll('input[type=file]')];Object.defineProperty(pickers[0],'files',{configurable:true,value:[file]});pickers[0].dispatchEvent(new Event('change',{bubbles:true}));assert.equal(ref.instance.selectedPaymentAttachmentFiles().length,0);assert.equal(ref.instance.selectedMeasurementAttachmentFiles().length,1);
success.push('OS: medicao possui apenas seu proprio seletor de anexos.');
ref.destroy();app.destroy();
// NF: browsers may report an empty or generic MIME. FormData must retain the file.
const receiptApi={getById:()=>of(poOrder),getReceiptsByPurchaseOrder:()=>of([]),getPaymentsByPurchaseOrder:()=>of([]),receive:(id,payload)=>{assert.equal(payload.invoiceFile.name,'nf.pdf');return of({id:'receipt'});}};
const receiptComponent=make(PurchaseOrderDetailComponent,PurchaseOrderService,receiptApi);
assert.equal(receiptComponent['validateInvoiceFile']({name:'nf.pdf',size:100,type:''}),'');
assert.equal(receiptComponent['validateInvoiceFile']({name:'nf.pdf',size:100,type:'application/octet-stream'}),'');
assert.notEqual(receiptComponent['validateInvoiceFile']({name:'nf.pdf',size:0,type:''}),'');
assert.notEqual(receiptComponent['validateInvoiceFile']({name:'nf.exe',size:100,type:''}),'');
let multipart;
const transport=runInInjectionContext(Injector.create({providers:[{provide:HttpClient,useValue:{post:(url,data)=>{multipart={url,data};return of({id:'receipt'});}}}]}),()=>new PurchaseOrderService());
const nf=new File(['NF bytes'],'nf.pdf',{type:''});
transport.receive('po',{items:[{purchaseOrderItemId:'item',quantityReceived:1}],invoiceFile:nf}).subscribe();
assert.equal(multipart.data.get('invoiceFile').name,'nf.pdf');assert.equal(JSON.parse(multipart.data.get('payload')).items[0].quantityReceived,1);
success.push('NF: MIME vazio/generico, vazio/extensao invalida e transporte multipart verificados.');
assert.equal(quote.canManageDraft(),false);
// Modal lifecycle, image zoom, download-only and authorization failure.
assert.equal(previewKind('document.PDF'),'pdf');assert.equal(previewKind('foto.png'),'image');assert.equal(previewKind('planilha.xlsx'),'download');
let revoked=[];URL.createObjectURL=()=> 'blob:synthetic-preview';URL.revokeObjectURL=url=>revoked.push(url);
function preview(fileName,load){return runInInjectionContext(Injector.create({providers:[{provide:MAT_DIALOG_DATA,useValue:{fileName,load}}]}),()=>new AttachmentPreviewDialogComponent());}
const image=preview('foto.png',()=>of(new Blob(['synthetic image'])));image.ngAfterViewInit();assert.equal(image.loading(),false);assert.equal(image.imageUrl(),'blob:synthetic-preview');image.changeZoom(.25);assert.equal(image.zoom(),1.25);image.fit();assert.equal(image.zoom(),1);image.ngOnDestroy();assert.equal(image.blob,null);assert.ok(revoked.includes('blob:synthetic-preview'));
const office=preview('planilha.xlsx',()=>of(new Blob(['synthetic file'])));office.ngAfterViewInit();assert.equal(office.kind,'download');assert.ok(office.blob);office.ngOnDestroy();
const denied=preview('private.pdf',failure);denied.ngAfterViewInit();assert.equal(denied.blob,null);assert.equal(denied.loading(),false);assert.match(denied.error(),/acesso/);denied.ngOnDestroy();
success.push('Modal: formatos, zoom de imagem, limpeza do blob, fallback Office e erro de acesso.');
const invalidInput={files:[{name:'bad.exe',size:10}],value:'bad.exe'};so.selectedPaymentAttachmentFiles.set([file]);so.onPaymentAttachmentFilesSelected({target:invalidInput});assert.equal(so.selectedPaymentAttachmentFiles().length,0);
success.push('Selecao invalida nao envia silenciosamente um arquivo selecionado antes.');
// Open the real Material dialog in DOM, including its download and close buttons.
const dialogApp=await createApplication({providers:[provideZonelessChangeDetection()]});
const dialogs=dialogApp.injector.get(MatDialog);
const dialogRef=dialogs.open(AttachmentPreviewDialogComponent,{enterAnimationDuration:0,exitAnimationDuration:0,data:{fileName:'documento.docx',load:()=>of(new Blob(['synthetic document']))}});
dialogApp.tick();
const renderedDialog=document.querySelector('[role="dialog"]');assert.ok(renderedDialog);assert.match(renderedDialog.textContent,/documento.docx/);assert.match(renderedDialog.textContent,/apenas para download/);
let downloadedName;const anchorPrototype=window.HTMLAnchorElement.prototype;const originalClick=anchorPrototype.click;anchorPrototype.click=function(){downloadedName=this.download;};
const downloadButton=[...renderedDialog.querySelectorAll('button')].find(b=>b.textContent.includes('Baixar arquivo'));assert.ok(downloadButton && !downloadButton.disabled);downloadButton.click();assert.equal(downloadedName,'documento.docx');anchorPrototype.click=originalClick;
const closed=new Promise(resolve=>dialogRef.afterClosed().subscribe(resolve));[...renderedDialog.querySelectorAll('button')].find(b=>b.textContent==='Fechar').click();await closed;dialogApp.tick();assert.equal(document.querySelector('[role="dialog"]'),null);dialogApp.destroy();
success.push('Modal Material real: abre no DOM, oferece download e fecha pelo botao.');
console.log(JSON.stringify({passed:success.map(x=>typeof x==='string'?x:x.id)},null,2));
`},bundle:true,platform:'node',format:'esm',packages:'external',write:false,tsconfig:join(root,'tsconfig.json'),plugins:[{name:'audit-templates',setup(builder){builder.onLoad({filter:/\.component\.ts$/},async({path})=>{if(basename(path)==='workflow-actions.component.ts')return{contents:"import {Component,Input,Output,EventEmitter} from '@angular/core';@Component({selector:'app-workflow-actions',standalone:true,template:''})export class WorkflowActionsComponent{@Input()type;@Input()recordId;@Input()hidden;@Input()canRemove;@Input()canReturn;@Output()visibilityChanged=new EventEmitter();}",loader:'ts'};let contents=await readFile(path,'utf8');for(const match of [...contents.matchAll(/templateUrl:\s*'([^']+)'/g)])contents=contents.replace(match[0],'template:'+JSON.stringify(await readFile(resolve(dirname(path),match[1]),'utf8')));contents=contents.replace(/styleUrl:\s*'[^']+'/g,'styles:[]');return{contents,loader:'ts'};});}}]});
const target=join(temp,'audit.mjs');await writeFile(target,result.outputFiles[0].contents);await import(pathToFileURL(target).href);dom.window.close();
