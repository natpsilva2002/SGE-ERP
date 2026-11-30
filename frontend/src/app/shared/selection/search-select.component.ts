import { NgFor, NgIf } from '@angular/common';
import { Component, ElementRef, EventEmitter, forwardRef, Input, Output, ViewChild, computed, signal } from '@angular/core';
import { ControlValueAccessor, FormControl, NG_VALUE_ACCESSOR, ReactiveFormsModule } from '@angular/forms';
import { MatAutocompleteModule, MatAutocompleteSelectedEvent, MatAutocompleteTrigger } from '@angular/material/autocomplete';
import { SearchOption, filterOptions } from './search-options';

@Component({
  selector: 'app-search-select',
  standalone: true,
  imports: [NgFor, NgIf, ReactiveFormsModule, MatAutocompleteModule],
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => SearchSelectComponent), multi: true }],
  template: `
    <div class="search-control">
      <input #searchInput type="text" [formControl]="searchControl" [matAutocomplete]="suggestions"
        [attr.aria-label]="label" [placeholder]="placeholder" autocomplete="off"
        (focus)="query.set('')" (blur)="touched()"
        (compositionstart)="composing = true" (compositionend)="endComposition($event)"
        (input)="type($event)">
      <button *ngIf="(query() || searchControl.value) && !disabled" type="button" class="clear"
        [attr.aria-label]="'Limpar ' + label" (click)="clear()">×</button>
    </div>
    <mat-autocomplete #suggestions="matAutocomplete" class="sge-search-panel" [displayWith]="display"
      [autoActiveFirstOption]="true" [requireSelection]="true" (optionSelected)="select($event)">
      <mat-option *ngFor="let option of filtered(); trackBy: trackOption" [value]="option">
        {{ option.label }}
        <small *ngIf="option.detail"> · {{ option.detail }}</small>
      </mat-option>
      <mat-option *ngIf="filtered().length === 0" disabled>Nenhum resultado encontrado.</mat-option>
    </mat-autocomplete>
    <span class="sr-only" role="status" aria-live="polite">{{ filtered().length ? filtered().length + ' resultado(s)' : 'Nenhum resultado encontrado.' }}</span>
  `,
  styles: [`
    :host { display: block; min-width: 0; width: 100%; }
    .search-control { position: relative; }
    input { width: 100%; min-width: 0; min-height: 40px; padding: 0 36px 0 10px;
      background: var(--surface); color: var(--text); border: 1px solid var(--border); border-radius: 6px; font: inherit; }
    input:disabled { opacity: .65; cursor: not-allowed; }
    .clear { position: absolute; right: 4px; top: 4px; width: 32px; height: 32px; padding: 0;
      background: transparent; color: var(--muted); border-radius: 6px; font-size: 20px; cursor: pointer; }
    .clear:hover { background: var(--surface-muted); color: var(--text); }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
  `]
})
export class SearchSelectComponent implements ControlValueAccessor {
  @Input() label = 'Registro';
  @Input() placeholder = 'Digite para buscar';
  @Input() set options(value: SearchOption[]) { this.entries.set(value); this.syncValue(); }
  @Input() set value(value: string) { if (value !== this.selectedValue) this.writeValue(value); }
  @Input() set disabled(value: boolean) { this.setDisabledState(value); }
  get disabled(): boolean { return this.searchControl.disabled; }
  @Output() readonly valueChange = new EventEmitter<string>();
  @ViewChild('searchInput') private input?: ElementRef<HTMLInputElement>;
  @ViewChild(MatAutocompleteTrigger) private trigger?: MatAutocompleteTrigger;

  readonly searchControl = new FormControl<string | SearchOption | null>('');
  readonly query = signal('');
  readonly entries = signal<SearchOption[]>([]);
  readonly filtered = computed(() => filterOptions(this.entries(), this.query()));
  composing = false;
  private selectedValue = '';
  private change: (value: string) => void = () => {};
  touched: () => void = () => {};

  readonly display = (value: string | SearchOption | null): string => typeof value === 'string' ? value : value?.label ?? '';
  trackOption(_index: number, option: SearchOption): string { return option.value; }
  writeValue(value: string | null): void {
    this.selectedValue = value ?? '';
    this.query.set('');
    this.syncValue();
  }
  registerOnChange(fn: (value: string) => void): void { this.change = fn; }
  registerOnTouched(fn: () => void): void { this.touched = fn; }
  setDisabledState(disabled: boolean): void {
    if (disabled) { this.searchControl.disable({ emitEvent: false }); this.trigger?.closePanel(); }
    else this.searchControl.enable({ emitEvent: false });
  }
  type(event: Event): void {
    if (!this.composing) this.applyQuery((event.target as HTMLInputElement).value);
  }
  endComposition(event: Event): void {
    this.composing = false;
    this.applyQuery((event.target as HTMLInputElement).value);
  }
  select(event: MatAutocompleteSelectedEvent): void {
    if (this.disabled) return;
    const option = event.option.value as SearchOption;
    this.commit(option.value);
    this.query.set('');
    this.touched();
  }
  clear(): void {
    if (this.disabled) return;
    this.commit('');
    this.query.set('');
    this.searchControl.setValue('', { emitEvent: false });
    this.input?.nativeElement.focus();
    this.trigger?.openPanel();
  }
  private applyQuery(query: string): void { this.query.set(query); if (this.selectedValue) this.commit(''); }
  private commit(value: string): void { this.selectedValue = value; this.change(value); this.valueChange.emit(value); }
  private syncValue(): void {
    this.searchControl.setValue(this.entries().find(option => option.value === this.selectedValue) ?? '', { emitEvent: false });
  }
}
