import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, input, signal } from '@angular/core';
import { finalize } from 'rxjs';
import { getApiErrorMessage } from '../../features/purchase-requests/services/api-error';
import { DeletedRecord, WorkflowService, WorkflowType } from './workflow.service';

@Component({
  selector: 'app-deleted-records',
  standalone: true,
  imports: [DatePipe],
  template: `
    @if (loading()) {
      <p role="status">Carregando registros excluídos…</p>
    } @else if (error()) {
      <p role="alert">{{ error() }}</p>
    } @else {
      <ul class="deleted-records">
        @for (record of records(); track record.id) {
          <li>
            <strong>{{ record.number }} · {{ record.label }}</strong>
            <span>Excluído por {{ record.deletedByName || record.deletedBy || 'Usuário não identificado' }}
              em {{ (record.deletedAt | date:'dd/MM/yyyy HH:mm') || 'data não registrada' }}</span>
          </li>
        } @empty {
          <li>Nenhum registro excluído.</li>
        }
      </ul>
    }
  `,
  styles: [`
    .deleted-records { display: grid; gap: .75rem; padding: 0; list-style: none; }
    .deleted-records li { display: grid; gap: .25rem; padding: .75rem; border: 1px solid #d5dde5; border-radius: .5rem; }
  `]
})
export class DeletedRecordsComponent implements OnInit {
  private readonly workflow = inject(WorkflowService);
  readonly type = input.required<WorkflowType>();
  readonly records = signal<DeletedRecord[]>([]);
  readonly loading = signal(true);
  readonly error = signal('');

  ngOnInit(): void {
    this.workflow.getDeleted(this.type()).pipe(finalize(() => this.loading.set(false))).subscribe({
      next: records => this.records.set(records),
      error: error => this.error.set(getApiErrorMessage(error))
    });
  }
}
