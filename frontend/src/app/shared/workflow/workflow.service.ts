import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../environments/environment';

export type WorkflowType = 'solicitacoes' | 'cotacoes' | 'ordens-compra' | 'ordens-servico' | 'obras';
export type ReturnTarget = 'solicitacoes' | 'cotacoes';

export interface DeletedRecord {
  id: string;
  number: string;
  label: string;
  deletedBy?: string;
  deletedByName?: string;
  deletedAt?: string;
}

@Injectable({ providedIn: 'root' })
export class WorkflowService {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiUrl + '/Workflow';

  getDeleted(type: WorkflowType) {
    return this.http.get<DeletedRecord[]>(this.url + '/' + type + '/deleted');
  }

  delete(type: WorkflowType, id: string) {
    return this.http.delete<void>(this.url + '/' + type + '/' + id);
  }

  returnForCorrection(type: WorkflowType, id: string, target: ReturnTarget, reason: string) {
    return this.http.post<void>(this.url + '/' + type + '/' + id + '/return', { target, reason });
  }

  setHidden(type: WorkflowType, id: string, hidden: boolean) {
    return this.http.put<void>(this.url + '/' + type + '/' + id + '/visibility', { hidden });
  }
}
