import { build } from 'esbuild';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { dirname, join, resolve } from 'node:path';

// Compile and exercise the real component with Angular DI and mocked API/feedback.
// Output stays under ignored .angular; no browser, database or extra packages needed.
const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const cache = join(root, '.angular');
const { mkdir } = await import('node:fs/promises');
await mkdir(cache, { recursive: true });
const temporary = await mkdtemp(join(cache, 'quotation-check-'));
try {
  const result = await build({
    stdin: {
      resolveDir: root,
      loader: 'ts',
      contents: `
import '@angular/compiler';
import assert from 'node:assert/strict';
import { MatDialog } from '@angular/material/dialog';
import { Injector, runInInjectionContext } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { of } from 'rxjs';
import { HttpClient } from '@angular/common/http';
import { FormBuilder } from '@angular/forms';
import { RegistrationsPageComponent } from './src/app/features/placeholders/registrations-page.component';
import { AdministrationService } from './src/app/features/administration/services/administration.service';
import { UnitOfMeasureService } from './src/app/shared/services/unit-of-measure.service';
import { AuthService } from './src/app/core/auth/auth.service';
import { AppRoles } from './src/app/core/auth/app-roles';
import { ConfirmService } from './src/app/shared/feedback/confirm.service';
import { ToastService } from './src/app/shared/feedback/toast.service';
import { QuotationService } from './src/app/features/quotations/services/quotation.service';
import { QuotationDetailComponent } from './src/app/features/quotations/pages/quotation-detail/quotation-detail.component';
import { QuotationStatus } from './src/app/features/quotations/models/quotation-status';

for (const count of [3, 1]) {
  const calls = [];
  let role = AppRoles.Admin;
  let userId = 'admin-1';
  let component;
  const api = {
    uploadQuotationAttachments: () => { calls.push('upload'); return of(component.quotation()); },
    submitForApproval: () => { calls.push('submit'); return of({ ...component.quotation(), status: QuotationStatus.WaitingApproval }); },
    selectSupplier: () => { calls.push('select'); return of(component.quotation()); },
    approve: () => {
      calls.push('approve');
      const status = component.quotation().status === QuotationStatus.WaitingApproval ? QuotationStatus.WaitingSecondApproval : QuotationStatus.Approved;
      return of({ quotation: { ...component.quotation(), status, firstApprovedByUserId: 'admin-1' }, purchaseOrders: status === QuotationStatus.Approved ? [{ id: 'order-1', items: component.quotationItems().filter(x => x.selected) }] : [] });
    }
  };
  const errors = [];
  const injector = Injector.create({ providers: [
    { provide: MatDialog, useValue: { open() {} } },
    { provide: ActivatedRoute, useValue: {} },
    { provide: QuotationService, useValue: api },
    { provide: AuthService, useValue: { hasRole: roles => roles.includes(role), getCurrentUser: () => ({ id: userId }) } },
    { provide: ConfirmService, useValue: { confirm: () => of(true) } },
    { provide: ToastService, useValue: { success: () => {}, info: () => {}, error: message => errors.push(message) } }
  ] });
  component = runInInjectionContext(injector, () => new QuotationDetailComponent());
  component.quotation.set({ id: 'q', status: QuotationStatus.Draft, supplierOffers: [], attachments: [] });
  component.requestItems.set([1, 2, 3].map(i => ({ id: 'request-' + i, itemId: 'material-' + i, quantity: 2, unit: 'UN' })));
  component.quotationItems.set([1, 2, 3].slice(0, count).map(i => ({ id: 'quote-' + i, quotationId: 'q', purchaseRequestItemId: 'request-' + i, supplierId: 'supplier', selected: false, totalPrice: 100, unitPrice: 50 })));
  const before = JSON.stringify(component.requestItems());
  assert.equal(component.canSubmit(), true);
  component.submitForApproval();
  assert.deepEqual(calls, ['submit']);
  assert.equal(component.canSelectWinner(), true);
  component.selectBudget(component.budgetGroups()[0]);
  assert.equal(component.quotationItems().length, count);
  assert.equal(component.budgetSelected(component.budgetGroups()[0]), true);
  assert.equal(component.canApprove(), true);
  for (const unauthorized of [AppRoles.Buyer, AppRoles.Warehouse, AppRoles.Finance]) {
    // Change a signal dependency as well as the mocked role to invalidate computed values.
    role = unauthorized;
    component.quotation.set({ ...component.quotation() });
    assert.equal(component.canApprove(), false);
    assert.equal(component.canSelectWinner(), false);
  }
  role = AppRoles.Admin;
  component.quotation.set({ ...component.quotation() });
  component.approve();
  assert.equal(component.quotation().status, QuotationStatus.WaitingSecondApproval);
  assert.equal(component.generatedOrders().length, 0);
  assert.equal(component.canSecondApprove(), false);
  userId = 'admin-2';
  component.quotation.set({ ...component.quotation() });
  assert.equal(component.canSecondApprove(), true);
  component.approve();
  assert.equal(component.quotation().status, QuotationStatus.Approved);
  assert.equal(component.canApprove(), false);
  assert.equal(component.canSecondApprove(), false);
  assert.equal(component.generatedOrders()[0].items.length, count);
  assert.equal(JSON.stringify(component.requestItems()), before);
  assert.deepEqual(errors, []);

  component.quotation.set({ ...component.quotation(), status: QuotationStatus.Draft });
  component.quotationItems.set([]);
  const callsBeforeEmpty = calls.length;
  component.submitForApproval();
  assert.equal(calls.length, callsBeforeEmpty);
  assert.equal(errors.length, 1);
  component.quotation.set({ ...component.quotation(), status: QuotationStatus.WaitingApproval });
  component.quotationItems.set([{ id: 'unselected', supplierId: 'supplier', purchaseRequestItemId: 'request-1', selected: false }]);
  component.approve();
  assert.equal(calls.length, callsBeforeEmpty);
  assert.equal(errors.length, 2);
  for (const status of [QuotationStatus.Draft, QuotationStatus.WaitingApproval, QuotationStatus.WaitingSecondApproval, QuotationStatus.Approved, QuotationStatus.Completed, QuotationStatus.Rejected]) {
    component.quotation.set({ ...component.quotation(), status });
    const allowed = [QuotationStatus.Draft, QuotationStatus.WaitingApproval, QuotationStatus.WaitingSecondApproval].includes(status);
    assert.equal(component.canAddAttachments(), allowed);
    assert.equal(component.canManageDraft(), status === QuotationStatus.Draft);
    component.selectedBudgetSupplierId.set('supplier');
    component.selectedBudgetFiles.set([{ name: 'budget.pdf' }]);
    const callsBeforeUpload = calls.length;
    component.uploadBudgetAttachments('supplier');
    assert.equal(calls.length, callsBeforeUpload + (allowed ? 1 : 0));
    assert.equal(component.quotation().status, status);
    assert.equal(component.quotation().firstApprovedByUserId, 'admin-1');
  }
  component.quotation.set({ ...component.quotation(), status: QuotationStatus.WaitingApproval });
  component.selectedBudgetFiles.set([{ name: 'one.pdf' }, { name: 'two.pdf' }]);
  const beforeMultiple = calls.length;
  component.uploadBudgetAttachments('supplier');
  assert.equal(calls.length, beforeMultiple);
  const input = { files: [{ name: 'one.pdf' }, { name: 'two.pdf' }], value: 'selected' };
  component.onBudgetFilesSelected('supplier', { target: input });
  assert.equal(input.value, '');
  assert.equal(component.selectedBudgetFiles().length, 0);
  component.quotation.set({ ...component.quotation(), attachments: [{ id: 'old', supplierId: 'another-supplier', isCurrent: true }] });
  assert.equal(component.canAddAttachments(), true);
  component.selectedBudgetSupplierId.set('supplier');
  component.selectedBudgetFiles.set([{ name: 'new.pdf' }]);
  component.uploadBudgetAttachments('supplier');
  assert.equal(calls.length, beforeMultiple + 1);
  component.quotation.set({ ...component.quotation(), attachments: [
    ...component.quotation().attachments,
    { id: 'current', supplierId: 'supplier', isCurrent: true },
    { id: 'previous', supplierId: 'supplier', isCurrent: false }
  ] });
  assert.equal(component.currentBudgetAttachment('supplier').id, 'current');
  assert.equal(component.attachmentsForSupplier('supplier').length, 2);
  component.quotation.set({ ...component.quotation(), attachments: [] });
  for (const profile of [AppRoles.Buyer, AppRoles.Warehouse, AppRoles.Finance]) {
    role = profile;
    component.quotation.set({ ...component.quotation() });
    assert.equal(component.canAddAttachments(), profile === AppRoles.Buyer);
    assert.equal(component.canManageDraft(), false);
  }
  injector.destroy();
  console.log('PASS: Angular component ' + count + '/3 quoted materials, permissions, two approvals, guards and item integrity');
}
console.log('PASS: attachment permissions in draft, first/second pending approval and final states; upload preserves approval and never opens budget editing');

const supplierCalls = [];
const supplierErrors = [];
const registrationInjector = Injector.create({ providers: [
  { provide: ActivatedRoute, useValue: {} },
  { provide: FormBuilder, useValue: new FormBuilder() },
  { provide: HttpClient, useValue: {
    post: (_url, dto) => { supplierCalls.push('create'); return of({ ...dto, id: 'saved-' + supplierCalls.length }); },
    put: (url, dto) => { supplierCalls.push('update'); return of({ ...dto, id: url.split('/').pop() }); }
  } },
  { provide: AuthService, useValue: { hasRole: () => true } },
  { provide: AdministrationService, useValue: {} },
  { provide: ConfirmService, useValue: { confirm: () => of(true) } },
  { provide: UnitOfMeasureService, useValue: {} },
  { provide: ToastService, useValue: { success: () => {}, error: message => supplierErrors.push(message) } }
] });
const registrations = runInInjectionContext(registrationInjector, () => new RegistrationsPageComponent());
registrations.materials.set([
  { id: 'material-2', description: 'Cimento água', code: 'MAT-02', unit: 'UN' },
  { id: 'material-1', description: 'Água', code: 'MAT-01', unit: 'L' }
]);
registrations.materialSearch.set('AGUA');
assert.deepEqual(registrations.filteredMaterials().map(item => item.id), ['material-1', 'material-2']);
registrations.materialSearch.set('MAT-02');
assert.deepEqual(registrations.filteredMaterials().map(item => item.id), ['material-2']);
registrations.startNewSupplier();
registrations.supplierForm.patchValue({ corporateName: 'São Bento', document: '12.345.678/0001-90' });
registrations.saveSupplier();
assert.deepEqual(supplierCalls, ['create']);
registrations.supplierSearch.set('sao');
assert.equal(registrations.filteredSuppliers().length, 1);
registrations.supplierSearch.set('not-found');
assert.equal(registrations.filteredSuppliers().length, 0);
registrations.supplierSearch.set('12345678');
assert.equal(registrations.filteredSuppliers().length, 1);
registrations.startNewSupplier();
registrations.supplierForm.patchValue({ corporateName: 'Other', document: '12345678000190' });
registrations.saveSupplier();
assert.equal(supplierCalls.length, 1);
assert.equal(supplierErrors.pop(), 'Já existe um fornecedor cadastrado com este documento.');
registrations.editSupplier(registrations.suppliers()[0]);
assert.equal(registrations.hasDuplicateSupplierDocument(), false);
registrations.saveSupplier();
assert.deepEqual(supplierCalls, ['create', 'update']);
registrations.startNewSupplier();
registrations.supplierForm.patchValue({ corporateName: 'CPF supplier', document: '123.456.789-01' });
registrations.saveSupplier();
assert.deepEqual(supplierCalls, ['create', 'update', 'create']);
const cpfSupplier = registrations.suppliers().find(supplier => supplier.document === '123.456.789-01');
registrations.editSupplier(cpfSupplier);
registrations.supplierForm.controls.document.setValue('12345678000190');
registrations.saveSupplier();
assert.equal(supplierCalls.length, 3);
assert.equal(supplierErrors.pop(), 'Já existe um fornecedor cadastrado com este documento.');
registrationInjector.destroy();
console.log('PASS: supplier create/edit, normalized duplicates, self-exclusion and CPF/CNPJ form validation');
`
    },
    bundle: true,
    platform: 'node',
    format: 'esm',
    packages: 'external',
    write: false,
    tsconfig: join(root, 'tsconfig.json')
  });
  const output = join(temporary, 'check.mjs');
  await writeFile(output, result.outputFiles[0].contents);
  await import(pathToFileURL(output).href);
  const template = await readFile(join(root, 'src/app/features/quotations/pages/quotation-detail/quotation-detail.component.html'), 'utf8');
  if (template.includes('[disabled]="!budgetComplete(budget)"')) throw new Error('Partial supplier selection must be enabled.');
  console.log('PASS: template permits selecting partial proposals');
} finally {
  await rm(temporary, { recursive: true, force: true });
}
