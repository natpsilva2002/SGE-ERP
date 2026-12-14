import { AppRoles } from '../../../../core/auth/app-roles';
import { AuthService } from '../../../../core/auth/auth.service';
import { matchesDateRange, recentPeriod } from '../../../../shared/workflow/list-period';
import { DeletedRecordsComponent } from '../../../../shared/workflow/deleted-records.component';
import { DatePipe, NgFor, NgIf } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize, forkJoin } from 'rxjs';
import { PurchaseRequest, Work } from '../../../purchase-requests/models/purchase-request.models';
import { getApiErrorMessage } from '../../../purchase-requests/services/api-error';
import { Quotation } from '../../models/quotation.models';
import { QuotationStatus, getQuotationStatusLabel, quotationStatusOptions } from '../../models/quotation-status';
import { QuotationService } from '../../services/quotation.service';

@Component({
  selector: 'app-quotation-list',
  standalone: true,
  imports: [DeletedRecordsComponent, DatePipe, NgFor, NgIf, ReactiveFormsModule, RouterLink],
  templateUrl: './quotation-list.component.html',
  styleUrl: './quotation-list.component.css'
})
export class QuotationListComponent implements OnInit {
  private readonly authService = inject(AuthService);
  private readonly service = inject(QuotationService);

  readonly canViewDeleted = this.authService.hasRole([AppRoles.Admin]);
  readonly view = signal<'main' | 'hidden' | 'deleted'>('main');
  readonly periods = [7, 15, 30];
  private readonly defaultPeriod = recentPeriod(30);

  readonly searchControl = new FormControl('', { nonNullable: true });
  readonly statusControl = new FormControl<number | 'all'>('all', { nonNullable: true });
  readonly startDateControl = new FormControl(this.defaultPeriod.start, { nonNullable: true });
  readonly endDateControl = new FormControl(this.defaultPeriod.end, { nonNullable: true });
  readonly statusOptions = quotationStatusOptions;

  readonly quotations = signal<Quotation[]>([]);
  readonly purchaseRequests = signal<PurchaseRequest[]>([]);
  readonly works = signal<Work[]>([]);
  readonly loading = signal(false);
  readonly error = signal('');

  readonly filteredQuotations = computed(() => {
    const search = this.searchControl.value.trim().toLowerCase();
    const status = this.statusControl.value;

    return this.quotations().filter((quotation) => {
      const request = this.findPurchaseRequest(quotation.purchaseRequestId);
      const text = [
        quotation.id,
        quotation.number,
        request?.number,
        request?.description,
        request ? this.workLabel(request.workId) : '',
        quotation.observation
      ].join(' ').toLowerCase();

      const matchesDate = matchesDateRange(
        quotation.quotationDate,
        this.startDateControl.value,
        this.endDateControl.value);

      return Boolean(quotation.isHidden) === (this.view() === 'hidden') &&
        (!search || text.includes(search)) &&
        (status === 'all' || quotation.status === status) &&
        matchesDate;
    });
  });

  setPeriod(days: number): void {
    const period = recentPeriod(days);
    this.startDateControl.setValue(period.start);
    this.endDateControl.setValue(period.end);
  }

  isPeriod(days: number): boolean {
    const period = recentPeriod(days);
    return this.startDateControl.value === period.start && this.endDateControl.value === period.end;
  }

  ngOnInit(): void {
    this.load();
    this.searchControl.valueChanges.subscribe(() => this.quotations.update((items) => [...items]));
    this.statusControl.valueChanges.subscribe(() => this.quotations.update((items) => [...items]));
    this.startDateControl.valueChanges.subscribe(() => this.quotations.update((items) => [...items]));
    this.endDateControl.valueChanges.subscribe(() => this.quotations.update((items) => [...items]));
  }

  load(): void {
    this.loading.set(true);
    this.error.set('');

    forkJoin({
      quotations: this.service.getAll(),
      purchaseRequests: this.service.getPurchaseRequests(),
      works: this.service.getWorks()
    }).pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: ({ quotations, purchaseRequests, works }) => {
          this.quotations.set(quotations);
          this.purchaseRequests.set(purchaseRequests);
          this.works.set(works);
        },
        error: (error) => this.error.set(getApiErrorMessage(error))
      });
  }

  requestLabel(purchaseRequestId: string): string {
    const request = this.findPurchaseRequest(purchaseRequestId);
    return request ? request.number : 'Solicitacao nao encontrada';
  }

  workLabel(workId: string): string {
    const work = this.works().find((candidate) => candidate.id === workId);
    return work ? `${work.code} - ${work.name}` : 'Nao informado';
  }

  quotationNumber(quotation: Quotation): string {
    return quotation.number || quotation.id;
  }

  statusLabel(status: QuotationStatus): string {
    return getQuotationStatusLabel(status);
  }

  clearFilters(): void {
    this.searchControl.setValue('');
    this.statusControl.setValue('all');
    this.startDateControl.setValue('');
    this.endDateControl.setValue('');
  }

  findPurchaseRequest(id: string): PurchaseRequest | undefined {
    return this.purchaseRequests().find((request) => request.id === id);
  }

}
