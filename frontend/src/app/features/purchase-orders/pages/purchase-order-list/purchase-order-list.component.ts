import { AppRoles } from '../../../../core/auth/app-roles';
import { AuthService } from '../../../../core/auth/auth.service';
import { matchesDateRange, recentPeriod, periodBoundary } from '../../../../shared/workflow/list-period';
import { DeletedRecordsComponent } from '../../../../shared/workflow/deleted-records.component';
import { DatePipe, NgFor, NgIf } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { formatCurrency } from '../../../quotations/services/formatters';
import { getApiErrorMessage } from '../../../purchase-requests/services/api-error';
import {
  PurchaseOrder,
  PurchaseOrderPaymentStatus,
  PurchaseOrderStatus,
  getPurchaseOrderFinancialStatusLabel,
  getPurchaseOrderPaymentStatusLabel,
  getPurchaseOrderReceivingStatusLabel,
  getPurchaseOrderStatusLabel,
  purchaseOrderStatusOptions
} from '../../models/purchase-order.models';
import { PurchaseOrderService } from '../../services/purchase-order.service';

type ReceivingTab = 'all' | 'approval' | 'pending' | 'completed';

@Component({
  selector: 'app-purchase-order-list',
  standalone: true,
  imports: [DeletedRecordsComponent, DatePipe, NgFor, NgIf, ReactiveFormsModule, RouterLink],
  templateUrl: './purchase-order-list.component.html',
  styleUrl: './purchase-order-list.component.css'
})
export class PurchaseOrderListComponent implements OnInit {
  private readonly authService = inject(AuthService);
  private readonly service = inject(PurchaseOrderService);

  readonly canViewDeleted = this.authService.hasRole([AppRoles.Admin]);
  readonly view = signal<'main' | 'hidden' | 'deleted'>('main');
  readonly periods = [7, 15, 30];
  private readonly defaultPeriod = recentPeriod(30);

  readonly searchControl = new FormControl('', { nonNullable: true });
  readonly statusControl = new FormControl<number | 'all'>('all', { nonNullable: true });
  readonly startDateControl = new FormControl(this.defaultPeriod.start, { nonNullable: true });
  readonly endDateControl = new FormControl(this.defaultPeriod.end, { nonNullable: true });
  readonly statusOptions = purchaseOrderStatusOptions;

  readonly loading = signal(false);
  readonly exporting = signal(false);
  readonly error = signal('');
  readonly purchaseOrders = signal<PurchaseOrder[]>([]);
  readonly receivingTab = signal<ReceivingTab>('all');

  readonly ordersInView = computed(() =>
    this.purchaseOrders().filter(order => Boolean(order.isHidden) === (this.view() === 'hidden')));

  readonly allCount = computed(() => this.ordersInView().length);
  readonly awaitingApprovalCount = computed(() =>
    this.ordersInView().filter((order) => this.isAwaitingApproval(order)).length);
  readonly pendingReceivingCount = computed(() =>
    this.ordersInView().filter((order) => this.isAwaitingReceiving(order)).length);
  readonly completedReceivingCount = computed(() =>
    this.ordersInView().filter((order) => this.isReceivingCompleted(order)).length);

  readonly filteredOrders = computed(() => {
    const search = this.searchControl.value.trim().toLowerCase();
    const status = this.statusControl.value;
    const receivingTab = this.receivingTab();

    return this.ordersInView().filter((order) => {
      const matchesSearch = !search ||
        order.number.toLowerCase().includes(search) ||
        (order.supplierName ?? '').toLowerCase().includes(search) ||
        (order.workName ?? '').toLowerCase().includes(search);
      const matchesStatus = status === 'all' || order.status === status;
      const matchesDate = matchesDateRange(
        order.issueDate,
        this.startDateControl.value,
        this.endDateControl.value);
      const matchesReceivingTab = receivingTab === 'all' ||
        (receivingTab === 'approval' && this.isAwaitingApproval(order)) ||
        (receivingTab === 'pending' && this.isAwaitingReceiving(order)) ||
        (receivingTab === 'completed' && this.isReceivingCompleted(order));

      return matchesSearch && matchesStatus && matchesDate && matchesReceivingTab;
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
    this.searchControl.valueChanges.subscribe(() => this.purchaseOrders.update((items) => [...items]));
    this.statusControl.valueChanges.subscribe(() => this.purchaseOrders.update((items) => [...items]));
    this.startDateControl.valueChanges.subscribe(() => this.purchaseOrders.update((items) => [...items]));
    this.endDateControl.valueChanges.subscribe(() => this.purchaseOrders.update((items) => [...items]));
  }

  load(): void {
    this.loading.set(true);
    this.error.set('');

    this.service.getAll()
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (orders) => this.purchaseOrders.set(orders),
        error: (error) => this.error.set(getApiErrorMessage(error))
      });
  }

  statusLabel(status: PurchaseOrderStatus): string {
    return getPurchaseOrderStatusLabel(status);
  }

  paymentStatusLabel(status: PurchaseOrderPaymentStatus): string {
    return getPurchaseOrderPaymentStatusLabel(status);
  }

  financialStatusLabel(order: PurchaseOrder): string {
    return getPurchaseOrderFinancialStatusLabel(order);
  }

  receivingStatusLabel(order: PurchaseOrder): string {
    return getPurchaseOrderReceivingStatusLabel(order);
  }

  clearFilters(): void {
    this.searchControl.setValue('');
    this.statusControl.setValue('all');
    this.startDateControl.setValue('');
    this.endDateControl.setValue('');
  }

  selectReceivingTab(tab: ReceivingTab): void {
    this.receivingTab.set(tab);
  }

  exportExcel(): void {
    if (this.exporting()) return;

    this.exporting.set(true);
    this.service.export({
      search: this.searchControl.value,
      status: this.statusControl.value,
      startDate: periodBoundary(this.startDateControl.value),
      endDate: periodBoundary(this.endDateControl.value, true),
      hidden: this.view() === 'hidden',
      receivingTab: this.receivingTab()
    }).pipe(finalize(() => this.exporting.set(false))).subscribe({
      next: (file) => this.downloadFile(file, 'ordens-de-compra.xlsx'),
      error: (error) => this.error.set(getApiErrorMessage(error))
    });
  }

  money(value: number): string {
    return formatCurrency(value);
  }


  private isReceivingCompleted(order: PurchaseOrder): boolean {
    if (order.status === PurchaseOrderStatus.Received ||
      order.status === PurchaseOrderStatus.Completed) {
      return true;
    }

    return order.items.length > 0 &&
      order.items.every((item) => item.quantityPending <= 0);
  }

  private isAwaitingReceiving(order: PurchaseOrder): boolean {
    return !this.isReceivingCompleted(order);
  }

  private isAwaitingApproval(order: PurchaseOrder): boolean {
    return order.paymentStatus === PurchaseOrderPaymentStatus.Unpaid &&
      !order.isPaymentApproved &&
      !order.paymentApprovedAt;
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
