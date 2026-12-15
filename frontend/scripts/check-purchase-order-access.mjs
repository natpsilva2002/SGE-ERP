import { build } from 'esbuild';
import { JSDOM } from 'jsdom';
import { mkdir, mkdtemp, readFile, writeFile, rm } from 'node:fs/promises';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

// Render the actual list/detail templates and click their RouterLink with the
// operational JSON returned to Compras. HTTP calls stay inside Angular's test backend.
const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const dom = new JSDOM('<!doctype html><html><head><base href="/"></head><body></body></html>', { url: 'http://localhost/', pretendToBeVisual: true });
for (const key of ['window', 'document', 'Node', 'HTMLElement', 'Element', 'Event', 'MouseEvent', 'Document', 'DocumentFragment', 'HTMLInputElement', 'MutationObserver', 'getComputedStyle', 'requestAnimationFrame', 'cancelAnimationFrame']) {
  Object.defineProperty(globalThis, key, { configurable: true, value: typeof dom.window[key] === 'function' && ['getComputedStyle', 'requestAnimationFrame', 'cancelAnimationFrame'].includes(key) ? dom.window[key].bind(dom.window) : dom.window[key] });
}
await import('@angular/compiler');
await mkdir(join(root, '.angular'), { recursive: true });
const temporary = await mkdtemp(join(root, '.angular', 'purchase-order-access-'));
try {
  const result = await build({
    stdin: { resolveDir: root, loader: 'ts', contents: `
import '@angular/compiler';
import assert from 'node:assert/strict';
import { Component, Injector, createComponent, inject, provideZonelessChangeDetection, runInInjectionContext } from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { createApplication } from '@angular/platform-browser';
import { provideRouter, Router, RouterOutlet, NavigationError, withNavigationErrorHandler } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { of } from 'rxjs';
import { AuthService } from './src/app/core/auth/auth.service';
import { AppRoles } from './src/app/core/auth/app-roles';
import { ConfirmService } from './src/app/shared/feedback/confirm.service';
import { ToastService } from './src/app/shared/feedback/toast.service';
import { routes as applicationRoutes } from './src/app/app.routes';
import { NavigationErrorService } from './src/app/core/navigation/navigation-error.service';
import { PurchaseOrderListComponent } from './src/app/features/purchase-orders/pages/purchase-order-list/purchase-order-list.component';
import { PurchaseOrderDetailComponent } from './src/app/features/purchase-orders/pages/purchase-order-detail/purchase-order-detail.component';

@Component({ standalone: true, imports: [RouterOutlet], template: '<router-outlet />' })
class Host {}
let role = AppRoles.Buyer;
const reloads = []; const notices = []; const memory = new Map();
const browser = { location: { origin: 'http://localhost', replace: url => reloads.push(url) },
  navigator: { onLine: true }, sessionStorage: { getItem: key => memory.get(key) ?? null, setItem: (key, value) => memory.set(key, value) } };
const recoveryInjector = Injector.create({ providers: [
  { provide: DOCUMENT, useValue: { defaultView: browser } },
  { provide: ToastService, useValue: { error: message => notices.push(message) } }
] });
const recovery = runInInjectionContext(recoveryInjector, () => new NavigationErrorService());
const failed = (url, message = 'Failed to fetch dynamically imported module: http://localhost/chunk-old.js') => new NavigationError(1, url, new TypeError(message));
recovery.handle(failed('/app/ordens-compra/selected?view=items#receipt'));
assert.deepEqual(reloads, ['http://localhost/app/ordens-compra/selected?view=items#receipt']);
recovery.handle(failed('/app/ordens-compra/selected?view=items#receipt'));
assert.equal(reloads.length, 1, 'a repeated failure must not enter a reload loop');
assert.match(notices.at(-1), /Atualize a página/);
recovery.handle(failed('https://example.invalid/steal'));
assert.equal(reloads.length, 1, 'navigation recovery must stay on the same origin');
recovery.handle(failed('/app/ordens-compra/other', 'ordinary application error'));
assert.equal(reloads.length, 1, 'ordinary errors must not cause a reload');
browser.navigator.onLine = false;
recovery.handle(failed('/app/ordens-compra/offline')); assert.equal(reloads.length, 1);
browser.navigator.onLine = true;
memory.clear();
recovery.handle(failed('/app/ordens-compra/firefox', 'error loading dynamically imported module'));
recovery.handle(failed('/app/ordens-compra/safari', 'Importing a module script failed.'));
assert.equal(reloads.length, 3);
const stored = JSON.parse(memory.get('sge_navigation_reload')); stored.at -= 61000; memory.set('sge_navigation_reload', JSON.stringify(stored));
recovery.handle(failed('/app/ordens-compra/safari', 'Importing a module script failed.')); assert.equal(reloads.length, 4);
const getItem = browser.sessionStorage.getItem; browser.sessionStorage.getItem = () => { throw new Error('storage denied'); };
recovery.handle(failed('/app/ordens-compra/no-storage')); assert.equal(reloads.length, 4);
browser.sessionStorage.getItem = getItem;
assert.ok(notices.every(message => !message.includes('TypeError') && !message.includes('chunk-old')));
console.log('PASS: stale module recovery retains destination, stays on origin, avoids reload loops and handles offline/storage failures with friendly messages.');
const actualApp = applicationRoutes.find(route => route.path === 'app');
const routes = [{ path: 'app', canActivate: actualApp.canActivate, canActivateChild: actualApp.canActivateChild, children: [
  { ...actualApp.children.find(route => route.path === 'ordens-compra'), loadComponent: undefined, component: PurchaseOrderListComponent },
  { ...actualApp.children.find(route => route.path === 'ordens-compra/:id'), loadComponent: undefined, component: PurchaseOrderDetailComponent },
  { path: 'stale-order', data: { roles: [AppRoles.Buyer] }, loadComponent: async () => { throw new TypeError('Failed to fetch dynamically imported module: old.js'); } },
  { path: 'financial-only', data: { roles: [AppRoles.Finance, AppRoles.Admin] }, component: Host }
] }, { path: 'forbidden', component: Host }];
const app = await createApplication({ providers: [provideZonelessChangeDetection(),
  provideRouter(routes, withNavigationErrorHandler(error => inject(NavigationErrorService).handle(error))),
  { provide: NavigationErrorService, useValue: recovery }, provideHttpClient(), provideHttpClientTesting(),
  { provide: AuthService, useValue: { isAuthenticated: () => true, getCurrentUser: () => ({ role }), hasRole: roles => roles.includes(role) } },
  { provide: ConfirmService, useValue: { confirm: () => of(false) } },
  { provide: ToastService, useValue: { success() {}, error() {} } }
] });
const host = document.createElement('test-host'); document.body.append(host);
const ref = createComponent(Host, { hostElement: host, environmentInjector: app.injector }); app.attachView(ref.hostView);
const router = app.injector.get(Router); const http = app.injector.get(HttpTestingController);
const navigationErrors = []; router.events.subscribe(event => { if (event instanceof NavigationError) navigationErrors.push(event); });
const settle = async () => { app.tick(); await new Promise(resolve => setTimeout(resolve, 20)); app.tick(); };
const order = { id: '00000000-0000-0000-0000-000000000001', quotationId: 'q', supplierId: 's', supplierName: 'Fornecedor local', supplierDocument: '', purchaseRequestId: 'r', purchaseRequestNumber: 'REQ-LOCAL', workId: 'w', workName: 'Obra local', quotationNumber: 'COT-LOCAL', number: 'OC-LOCAL', issueDate: new Date().toISOString(), expectedDeliveryDate: null, status: 2,
  items: [{ id: 'i', purchaseOrderId: '00000000-0000-0000-0000-000000000001', itemId: 'm', itemDescription: 'Material local', quantityOrdered: 2, quantityReceived: 0, quantityPending: 2, unit: 'UN', observation: '' }] };
for (role of [AppRoles.Buyer, AppRoles.Warehouse, AppRoles.Finance, AppRoles.Admin]) {
const finance = [AppRoles.Finance, AppRoles.Admin].includes(role);
const payload = finance ? { ...order, totalValue: 225, itemsSubtotal: 200, freightValue: 25, amountPaid: 0, amountPending: 225, paymentStatus: 1, isPaymentApproved: true } : order;
await router.navigateByUrl('/app/ordens-compra'); await settle();
http.expectOne(request => request.url.endsWith('/PurchaseOrder')).flush([payload]); await settle();
const open = [...host.querySelectorAll('a')].find(link => link.textContent.trim() === 'Abrir');
assert.ok(open, 'list exposes Abrir for Compras');
assert.equal(open.getAttribute('href'), '/app/ordens-compra/' + order.id);
open.click(); await settle();
const detail = http.match(request => request.url.endsWith('/PurchaseOrder/' + order.id));
assert.equal(detail.length, 1, 'click requests the selected order detail'); detail[0].flush(payload); await settle();
for (const pending of http.match(() => true)) {
  assert.ok(pending.request.url.includes('/Receipt/') || (finance && pending.request.url.includes('/Payment/')), 'operational roles do not request financial endpoints'); pending.flush([]);
}
await settle();
assert.equal(router.url, '/app/ordens-compra/' + order.id);
assert.match(host.textContent, /Itens da OC/); assert.match(host.textContent, /Material local/);
console.log('PASS: real Abrir link opens selected order for ' + role + ', with the permitted API calls.');
}
role = AppRoles.Buyer;
await router.navigateByUrl('/app/financial-only'); await settle(); assert.equal(router.url, '/forbidden');
const beforeRecovery = reloads.length;
await assert.rejects(router.navigateByUrl('/app/stale-order'), /Failed to fetch/);
assert.equal(reloads.length, beforeRecovery + 1, 'router uses the registered recovery handler');
assert.equal(reloads.at(-1), 'http://localhost/app/stale-order');
http.verify(); ref.destroy(); app.destroy(); recoveryInjector.destroy();
` },
    bundle: true, platform: 'node', format: 'esm', write: false, packages: 'external', tsconfig: join(root, 'tsconfig.json'),
    plugins: [{ name: 'inline-angular-templates', setup(builder) {
      builder.onLoad({ filter: /\.component\.ts$/ }, async ({ path }) => {
        // This unrelated action widget uses compiler-generated signal-input metadata.
        // Stub only that widget so this JIT DOM test exercises the real read-only pages.
        if (basename(path) === 'workflow-actions.component.ts') {
          return { contents: "import { Component, Input, Output, EventEmitter } from '@angular/core'; @Component({selector:'app-workflow-actions',standalone:true,template:''}) export class WorkflowActionsComponent { @Input() type; @Input() recordId; @Input() hidden; @Input() canRemove; @Input() canReturn; @Output() visibilityChanged=new EventEmitter(); }", loader: 'ts' };
        }
        let contents = await readFile(path, 'utf8');
        for (const match of [...contents.matchAll(/templateUrl:\s*'([^']+)'/g)]) {
          contents = contents.replace(match[0], 'template: ' + JSON.stringify(await readFile(resolve(dirname(path), match[1]), 'utf8')));
        }
        contents = contents.replace(/styleUrl:\s*'[^']+'/g, 'styles: []');
        return { contents, loader: 'ts' };
      });
    } }]
  });
  const file = join(temporary, 'checks.mjs'); await writeFile(file, result.outputFiles[0].text); await import(pathToFileURL(file).href);
} finally { await rm(temporary, { recursive: true, force: true }); dom.window.close(); }
