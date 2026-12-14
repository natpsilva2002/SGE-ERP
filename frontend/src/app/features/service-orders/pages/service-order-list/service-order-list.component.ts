import { matchesDateRange, recentPeriod, periodBoundary } from '../../../../shared/workflow/list-period';
import { DeletedRecordsComponent } from '../../../../shared/workflow/deleted-records.component';
import { NgFor, NgIf } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AppRoles } from '../../../../core/auth/app-roles';
import { AuthService } from '../../../../core/auth/auth.service';
import { getApiErrorMessage } from '../../../purchase-requests/services/api-error';
import {
  ServiceOrder,
  ServiceOrderExecutionStatus,
  getExecutionStatusLabel,
  getPaymentStatusLabel
} from '../../models/service-order.models';
import { formatCurrency } from '../../services/formatters';
import { ServiceOrderService } from '../../services/service-order.service';
import { finalize } from 'rxjs';

@Component({
  selector: 'app-service-order-list',
  standalone: true,
  imports: [DeletedRecordsComponent, NgFor, NgIf, ReactiveFormsModule, RouterLink],
  templateUrl: './service-order-list.component.html',
  styleUrl: './service-order-list.component.css'
})
export class ServiceOrderListComponent implements OnInit {
  private readonly service = inject(ServiceOrderService);
  private readonly authService = inject(AuthService);

  readonly canViewDeleted = this.authService.hasRole([AppRoles.Admin]);
  readonly view = signal<'main' | 'deleted'>('main');
  readonly periods = [7, 15, 30];
  private readonly defaultPeriod = recentPeriod(30);

  readonly searchControl = new FormControl('', { nonNullable: true });
  readonly startDateControl = new FormControl(this.defaultPeriod.start, { nonNullable: true });
  readonly endDateControl = new FormControl(this.defaultPeriod.end, { nonNullable: true });
  readonly loading = signal(false);
  readonly exporting = signal(false);
  readonly error = signal('');
  readonly serviceOrders = signal<ServiceOrder[]>([]);
  readonly selectedStatus = signal<ServiceOrderExecutionStatus | null>(null);

  readonly filteredOrders = computed(() => {
    const search = this.searchControl.value.trim().toLowerCase();
    const status = this.selectedStatus();

    return this.serviceOrders().filter((order) => !search ||
      order.number.toLowerCase().includes(search) ||
      order.serviceDescription.toLowerCase().includes(search) ||
      order.supplierName.toLowerCase().includes(search))
      .filter((order) => (status === null || order.executionStatus === status) &&
        matchesDateRange(order.createdAt, this.startDateControl.value, this.endDateControl.value));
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
    this.startDateControl.valueChanges.subscribe(() => this.serviceOrders.update(orders => [...orders]));
    this.endDateControl.valueChanges.subscribe(() => this.serviceOrders.update(orders => [...orders]));
    this.searchControl.valueChanges.subscribe(() =>
      this.serviceOrders.update((orders) => [...orders]));
  }

  load(): void {
    this.loading.set(true);
    this.error.set('');

    this.service.getAll()
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (orders) => this.serviceOrders.set(orders),
        error: (error) => this.error.set(getApiErrorMessage(error))
      });
  }

  setStatusFilter(status: ServiceOrderExecutionStatus | null): void {
    this.selectedStatus.set(status);
  }

  exportExcel(): void {
    if (this.exporting()) return;

    this.exporting.set(true);
    this.service.export(this.searchControl.value, this.selectedStatus(),
      periodBoundary(this.startDateControl.value), periodBoundary(this.endDateControl.value, true))
      .pipe(finalize(() => this.exporting.set(false)))
      .subscribe({
        next: (file) => this.downloadFile(file, 'ordens-de-servico.xlsx'),
        error: (error) => this.error.set(getApiErrorMessage(error))
      });
  }

  countByStatus(status: ServiceOrderExecutionStatus | null): number {
    if (status === null) {
      return this.serviceOrders().length;
    }

    return this.serviceOrders().filter((order) => order.executionStatus === status).length;
  }

  canCreate(): boolean {
    return this.authService.hasRole([AppRoles.Admin]);
  }

  executionLabel(order: ServiceOrder): string {
    return getExecutionStatusLabel(order.executionStatus);
  }

  paymentLabel(order: ServiceOrder): string {
    return getPaymentStatusLabel(order.paymentStatus);
  }

  money(value: number): string {
    return formatCurrency(value);
  }

  hasPendingAdvance(order: ServiceOrder): boolean {
    return order.advancePaymentRequests.some((request) => request.status === 1);
  }

  private downloadFile(file: Blob, fileName: string): void {
    const url = URL.createObjectURL(file);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = fileName;
    anchor.click();
    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}
