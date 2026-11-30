import { build } from 'esbuild';
import { JSDOM } from 'jsdom';
import { mkdir, mkdtemp, writeFile, rm } from 'node:fs/promises';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { dirname, join, resolve } from 'node:path';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const dom = new JSDOM('<!doctype html><html><body></body></html>', { url: 'http://localhost', pretendToBeVisual: true });
for (const key of ['window', 'document', 'Node', 'HTMLElement', 'Element', 'Event', 'KeyboardEvent', 'MouseEvent', 'FocusEvent', 'Document', 'DocumentFragment', 'HTMLInputElement', 'MutationObserver', 'getComputedStyle', 'requestAnimationFrame', 'cancelAnimationFrame']) {
  Object.defineProperty(globalThis, key, { configurable: true, value: typeof dom.window[key] === 'function' && ['getComputedStyle', 'requestAnimationFrame', 'cancelAnimationFrame'].includes(key) ? dom.window[key].bind(dom.window) : dom.window[key] });
}
await mkdir(join(root, '.angular'), { recursive: true });
const temporary = await mkdtemp(join(root, '.angular', 'search-select-check-'));
try {
  const bundle = await build({
    stdin: { resolveDir: root, loader: 'ts', contents: `
import '@angular/compiler';
import assert from 'node:assert/strict';
import { createComponent, provideZonelessChangeDetection } from '@angular/core';
import { createApplication } from '@angular/platform-browser';
import { SearchSelectComponent } from './src/app/shared/selection/search-select.component';
import { filterOptions, materialOptions, supplierOptions } from './src/app/shared/selection/search-options';

const materials = materialOptions([
  { id: 'z', description: 'Zinco', code: 'MAT-03' },
  { id: 'a', description: 'Água', code: 'MAT-01' },
  { id: 'c', description: 'Cimento água', code: 'MAT-02' }
]);
assert.deepEqual(filterOptions(materials, '').map(x => x.value), ['a', 'c', 'z']);
assert.deepEqual(filterOptions(materials, 'AGUA').map(x => x.value), ['a', 'c']);
assert.deepEqual(filterOptions(materials, 'mat-03').map(x => x.value), ['z']);
assert.equal(filterOptions(materials, 'inexistente').length, 0);
const suppliers = supplierOptions([{ id: '1', tradeName: 'São Bento', corporateName: 'Comércio Bento', document: '12.345.678/0001-90' }]);
for (const query of ['sao', 'BENTO', 'comercio', '12345678', '12.345']) assert.equal(filterOptions(suppliers, query).length, 1);
const normalizedSupplier = supplierOptions([{ id: '2', tradeName: 'Nome', corporateName: 'Nome', document: '12345678000190' }]);
assert.equal(filterOptions(normalizedSupplier, '12.345.678/0001-90').length, 1);
console.log('PASS: pt-BR alphabetical order, prefix priority, contained words, accents/case, material code and formatted/unformatted supplier document');

const app = await createApplication({ providers: [provideZonelessChangeDetection()] });
const host = document.createElement('app-search-select');
document.body.append(host);
const component = createComponent(SearchSelectComponent, { hostElement: host, environmentInjector: app.injector });
app.attachView(component.hostView);
component.setInput('label', 'Material');
component.setInput('options', materials);
let changed = '';
let touched = false;
component.instance.registerOnChange(value => changed = value);
component.instance.registerOnTouched(() => touched = true);
const settle = async () => { component.changeDetectorRef.detectChanges(); await new Promise(resolve => setTimeout(resolve, 40)); component.changeDetectorRef.detectChanges(); };
await settle();
const input = host.querySelector('input');
assert.equal(input.getAttribute('role'), 'combobox');
assert.equal(input.getAttribute('aria-label'), 'Material');
input.focus();
await settle();
assert.equal(input.getAttribute('aria-expanded'), 'true');
const labels = () => [...document.querySelectorAll('mat-option')].map(option => option.textContent.trim());
assert.match(labels()[0], /^Água/);
input.value = 'AGUA'; input.dispatchEvent(new Event('input', { bubbles: true }));
await settle();
assert.equal(document.querySelectorAll('mat-option').length, 2);
assert.equal(host.querySelector('button.clear').getAttribute('aria-label'), 'Limpar Material');
const key = (name, code) => input.dispatchEvent(new KeyboardEvent('keydown', { key: name, code: name, keyCode: code, which: code, bubbles: true, cancelable: true }));
key('ArrowDown', 40); await settle();
key('Enter', 13); await settle();
assert.ok(['a', 'c'].includes(changed));
assert.equal(input.getAttribute('aria-expanded'), 'false');
assert.equal(touched, true);
assert.ok(['Água', 'Cimento água'].includes(input.value));

host.querySelector('button.clear').click(); await settle();
assert.equal(changed, ''); assert.equal(document.activeElement, input);
input.value = 'inexistente'; input.dispatchEvent(new Event('input', { bubbles: true })); await settle();
assert.match(document.querySelector('mat-option').textContent, /Nenhum resultado encontrado/);
assert.equal(document.querySelector('mat-option').getAttribute('aria-disabled'), 'true');
key('Escape', 27); await settle();
assert.equal(input.getAttribute('aria-expanded'), 'false');

component.instance.writeValue('z'); await settle();
assert.equal(input.value, 'Zinco');
component.instance.setDisabledState(true); await settle();
assert.equal(input.disabled, true);
component.instance.setDisabledState(false); component.instance.writeValue(''); await settle();
input.dispatchEvent(new Event('compositionstart', { bubbles: true }));
input.value = 'agua'; input.dispatchEvent(new Event('input', { bubbles: true })); await settle();
assert.equal(component.instance.query(), '');
input.dispatchEvent(new Event('compositionend', { bubbles: true })); await settle();
assert.equal(component.instance.query(), 'agua');
console.log('PASS: DOM autocomplete, keyboard selection/Escape, no results, clear/focus, CVA value/disabled/touched and IME composition');
app.detachView(component.hostView); component.destroy(); app.destroy();
` },
    bundle: true, platform: 'node', format: 'esm', packages: 'external', write: false,
    tsconfig: join(root, 'tsconfig.json')
  });
  const output = join(temporary, 'check.mjs');
  await writeFile(output, bundle.outputFiles[0].contents);
  await import(pathToFileURL(output).href);
} finally {
  dom.window.close();
  await rm(temporary, { recursive: true, force: true });
}
