import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { NavigationError } from '@angular/router';
import { ToastService } from '../../shared/feedback/toast.service';

const retryKey = 'sge_navigation_reload';
const retryWindowMs = 60_000;

@Injectable({ providedIn: 'root' })
export class NavigationErrorService {
  private readonly document = inject(DOCUMENT);
  private readonly toast = inject(ToastService);

  handle(event: NavigationError): void {
    const message = event.error instanceof Error ? event.error.message : String(event.error);
    const staleModule = /failed to fetch dynamically imported module|error loading dynamically imported module|importing a module script failed/i.test(message);
    const browser = this.document.defaultView;

    if (staleModule && browser && browser.navigator.onLine !== false) {
      try {
        const target = new URL(event.url, browser.location.origin);
        if (target.origin === browser.location.origin) {
          const lastRetry = JSON.parse(browser.sessionStorage.getItem(retryKey) ?? 'null') as
            { url: string; at: number } | null;
          const now = Date.now();
          if (!lastRetry || lastRetry.url !== target.href || now - lastRetry.at >= retryWindowMs) {
            // A deployment can remove a lazy module held by an already-open tab.
            // Fetch the current entry page, at most once per destination per minute.
            browser.sessionStorage.setItem(retryKey, JSON.stringify({ url: target.href, at: now }));
            browser.location.replace(target.href);
            return;
          }
        }
      } catch {
        // Without session storage, do not risk a reload loop.
      }
    }

    this.toast.error('Não foi possível abrir esta tela. Atualize a página e tente novamente.');
  }
}
