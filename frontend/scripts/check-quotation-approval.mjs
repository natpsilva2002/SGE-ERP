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
import { Injector, runInInjectionContext } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { of } from 'rxjs';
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
  injector.destroy();
  console.log('PASS: Angular component ' + count + '/3 quoted materials, permissions, two approvals, guards and item integrity');
}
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
