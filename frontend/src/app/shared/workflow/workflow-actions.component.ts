import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { Observable, finalize, take } from 'rxjs';
import { AppRoles } from '../../core/auth/app-roles';
import { AuthService } from '../../core/auth/auth.service';
import { getApiErrorMessage } from '../../features/purchase-requests/services/api-error';
import { ConfirmService } from '../feedback/confirm.service';
import { ToastService } from '../feedback/toast.service';
import { ReturnTarget, WorkflowService, WorkflowType } from './workflow.service';

@Component({
  selector: 'app-workflow-actions',
  standalone: true,
  imports: [ReactiveFormsModule],
  template: `
    @if (canManage) {
      <div class="workflow-actions">
        @if (canRemove()) {
          <button type="button" class="danger" [disabled]="saving()" (click)="deleteRecord()">Excluir</button>
        }
        @if (canReturn()) {
          <button type="button" class="secondary" [disabled]="saving()" [attr.aria-expanded]="returning()"
            (click)="returning.set(!returning())">Devolver para refazer</button>
        }
        @if (canHide()) {
          <button type="button" class="secondary" [disabled]="saving()" (click)="toggleVisibility()">
            {{ hidden() ? 'Mostrar novamente' : 'Ocultar' }}
          </button>
        }
      </div>
      @if (returning()) {
        <form class="return-form" (ngSubmit)="sendReturn()">
          @if (canChooseQuote()) {
            <label>Etapa para refazer
              <select [formControl]="target">
                <option value="cotacoes">Cotação</option>
                <option value="solicitacoes">Solicitação de origem</option>
              </select>
            </label>
          }
          <label>Motivo da devolução
            <textarea rows="3" maxlength="500" [formControl]="reason"></textarea>
          </label>
          <button type="submit" [disabled]="saving() || reason.invalid || !reason.value.trim()">Confirmar devolução</button>
          <button type="button" class="secondary" (click)="returning.set(false)">Cancelar</button>
        </form>
      }
    }
  `,
  styles: [`
    .workflow-actions { display: flex; flex-wrap: wrap; gap: .5rem; }
    .return-form { display: grid; gap: .5rem; margin-block: .5rem; }
    .return-form label { display: grid; gap: .25rem; }
    .return-form textarea { width: 100%; }
  `]
})
export class WorkflowActionsComponent {
  private readonly workflow = inject(WorkflowService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly type = input.required<Exclude<WorkflowType, 'obras'>>();
  readonly recordId = input.required<string>();
  readonly hidden = input(false);
  readonly canRemove = input(true);
  readonly canReturn = input(true);
  readonly visibilityChanged = output<boolean>();

  readonly canManage = inject(AuthService).hasRole([AppRoles.Admin]);
  readonly canHide = computed(() => this.type() === 'cotacoes' || this.type() === 'ordens-compra');
  readonly canChooseQuote = this.canHide;
  readonly returning = signal(false);
  readonly saving = signal(false);
  readonly target = new FormControl<ReturnTarget>('cotacoes', { nonNullable: true });
  readonly reason = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(500)] });

  deleteRecord(): void {
    this.confirm.confirm({
      title: 'Excluir registro',
      message: 'Deseja excluir este registro? O Administrador poderá consultá-lo em Excluídos.',
      confirmLabel: 'Excluir'
    }).pipe(take(1)).subscribe(confirmed => {
      if (confirmed) this.perform(this.workflow.delete(this.type(), this.recordId()), 'Registro excluído.', () => this.back());
    });
  }

  sendReturn(): void {
    if (this.reason.invalid || !this.reason.value.trim()) return;
    const target = this.canChooseQuote() ? this.target.value : 'solicitacoes';
    const request = this.workflow.returnForCorrection(this.type(), this.recordId(), target, this.reason.value.trim());
    this.perform(request, 'Etapa devolvida e responsável notificado.', () => this.back());
  }

  toggleVisibility(): void {
    const hidden = !this.hidden();
    this.perform(this.workflow.setHidden(this.type(), this.recordId(), hidden),
      hidden ? 'Registro movido para Ocultos.' : 'Registro voltou à lista principal.',
      () => this.visibilityChanged.emit(hidden));
  }

  private back(): void {
    void this.router.navigate(['/app', this.type()]);
  }

  private perform(request: Observable<void>, message: string, onSuccess: () => void): void {
    if (this.saving()) return;
    this.saving.set(true);
    request.pipe(finalize(() => this.saving.set(false))).subscribe({
      next: () => {
        this.toast.success(message);
        onSuccess();
      },
      error: error => this.toast.error(getApiErrorMessage(error))
    });
  }
}
