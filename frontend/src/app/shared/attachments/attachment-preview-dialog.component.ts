import { NgIf } from '@angular/common';
import { AfterViewInit, Component, ElementRef, inject, OnDestroy, signal, ViewChild } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { Observable, Subscription, take } from 'rxjs';
import type { PDFDocumentLoadingTask, PDFDocumentProxy, RenderTask } from 'pdfjs-dist';

export interface AttachmentPreviewData {
  fileName: string;
  load: () => Observable<Blob>;
}

export function previewKind(fileName: string): 'pdf' | 'image' | 'download' {
  const extension = fileName.split('.').pop()?.toLowerCase();
  if (extension === 'pdf') return 'pdf';
  return ['png', 'jpg', 'jpeg', 'gif', 'webp', 'bmp', 'avif'].includes(extension ?? '') ? 'image' : 'download';
}

@Component({
  selector: 'app-attachment-preview-dialog',
  standalone: true,
  imports: [NgIf, MatDialogModule],
  template: `
    <h2 mat-dialog-title>{{ data.fileName }}</h2>
    <div class="preview-controls" *ngIf="kind !== 'download'">
      <button type="button" aria-label="Diminuir zoom" [disabled]="loading() || zoom() <= .5" (click)="changeZoom(-.25)">−</button>
      <span aria-live="polite">{{ zoomPercent() }}%</span>
      <button type="button" aria-label="Aumentar zoom" [disabled]="loading() || zoom() >= 3" (click)="changeZoom(.25)">+</button>
      <button type="button" [disabled]="loading()" (click)="fit()">Ajustar</button>
      <ng-container *ngIf="kind === 'pdf'">
        <button type="button" aria-label="Página anterior" [disabled]="loading() || page() <= 1" (click)="changePage(-1)">Anterior</button>
        <span aria-live="polite">Página {{ page() }} de {{ pages() || '—' }}</span>
        <button type="button" aria-label="Próxima página" [disabled]="loading() || page() >= pages()" (click)="changePage(1)">Próxima</button>
      </ng-container>
    </div>
    <mat-dialog-content class="preview-body" #previewArea [attr.aria-busy]="loading()">
      <p *ngIf="loading()" role="status">Carregando pré-visualização...</p>
      <p *ngIf="error()" role="alert">{{ error() }}</p>
      <button *ngIf="error() && !blob" type="button" (click)="load()">Tentar novamente</button>
      <p *ngIf="!loading() && !error() && kind === 'download'">Este formato está disponível apenas para download.</p>
      <canvas #pdfCanvas [hidden]="kind !== 'pdf' || !!error() || loading()" role="img"
        [attr.aria-label]="'Página ' + page() + ' de ' + pages() + ' de ' + data.fileName"></canvas>
      <img *ngIf="kind === 'image' && imageUrl() && !error()" [src]="imageUrl()" [alt]="data.fileName"
        [style.width.%]="zoom() * 100" (error)="imageFailed()">
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button type="button" [disabled]="!blob" (click)="download()">Baixar arquivo</button>
      <button type="button" class="secondary" mat-dialog-close>Fechar</button>
    </mat-dialog-actions>
  `,
  styles: [`
    :host { display: flex; flex-direction: column; height: min(85dvh, 900px); min-height: 0; background: var(--surface, #fff); border-radius: 8px; color: var(--text); }
    h2 { flex: 0 0 auto; padding: 18px 20px 10px; margin: 0; font: 650 20px/1.4 Inter, "Segoe UI", Arial, sans-serif; overflow-wrap: anywhere; }
    .preview-controls { display: flex; align-items: center; gap: 8px; padding: 8px 20px; flex-wrap: wrap; flex: 0 0 auto; }
    .preview-controls span { font-size: 13px; }
    .preview-body { flex: 1 1 auto; min-height: 0; max-height: none; overflow: auto; margin: 0 16px; padding: 12px;
      background: var(--surface-muted); border: 1px solid var(--border); border-radius: 6px; color: var(--text); }
    canvas { display: block; margin: 0 auto; background: white; }
    canvas[hidden] { display: none; }
    img { display: block; height: auto; max-width: none; margin: 0 auto; object-fit: contain; }
    mat-dialog-actions { flex: 0 0 auto; padding: 12px 20px 18px; gap: 8px; }
    button { min-height: 40px; padding: 0 12px; background: var(--primary); color: white; border-radius: 6px; font: inherit; }
    button:hover:not(:disabled) { background: var(--primary-strong); }
    button.secondary { background: var(--surface-muted); color: var(--text); }
    button.secondary:hover { background: var(--border); }
    button:disabled { cursor: not-allowed; opacity: .6; }
    @media (max-width: 600px) { :host { height: calc(100dvh - 24px); } h2 { font-size: 17px; padding: 12px; }
      .preview-controls { padding: 6px 12px; gap: 6px; } .preview-body { margin: 0 8px; } mat-dialog-actions { padding: 10px 12px; } }
  `]
})
export class AttachmentPreviewDialogComponent implements AfterViewInit, OnDestroy {
  readonly data = inject<AttachmentPreviewData>(MAT_DIALOG_DATA);
  readonly kind = previewKind(this.data.fileName);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly imageUrl = signal('');
  readonly page = signal(1);
  readonly pages = signal(0);
  readonly zoom = signal(1);
  readonly zoomPercent = () => Math.round(this.zoom() * 100);
  @ViewChild('pdfCanvas', { static: true }) private canvas!: ElementRef<HTMLCanvasElement>;
  @ViewChild('previewArea', { static: true }) private area!: ElementRef<HTMLElement>;
  blob: Blob | null = null;
  private request?: Subscription;
  private loadingTask?: PDFDocumentLoadingTask;
  private pdf?: PDFDocumentProxy;
  private rendering?: RenderTask;
  private resize?: ResizeObserver;
  private destroyed = false;
  private renderVersion = 0;

  ngAfterViewInit(): void {
    if (typeof ResizeObserver !== 'undefined') {
      this.resize = new ResizeObserver(() => { if (this.pdf && !this.loading()) void this.renderPage(); });
      this.resize.observe(this.area.nativeElement);
    }
    this.load();
  }
  load(): void {
    this.request?.unsubscribe();
    this.loading.set(true);
    this.error.set('');
    this.request = this.data.load().pipe(take(1)).subscribe({
      next: blob => { if (!this.destroyed) void this.prepare(blob); },
      error: () => { this.error.set('Não foi possível carregar o anexo. Verifique seu acesso e tente novamente.'); this.loading.set(false); }
    });
  }
  private async prepare(blob: Blob): Promise<void> {
    this.blob = blob;
    try {
      if (this.kind === 'image') {
        this.imageUrl.set(URL.createObjectURL(blob));
      } else if (this.kind === 'pdf') {
        const pdfjs = await import('pdfjs-dist');
        if (this.destroyed) return;
        const asset = (path: string) => new URL('pdfjs/' + path, document.baseURI).href;
        pdfjs.GlobalWorkerOptions.workerSrc = asset('pdf.worker.min.mjs');
        pdfjs.GlobalWorkerOptions.rendererSrc = asset('pdf.renderer.min.mjs');
        const loadingTask = pdfjs.getDocument({ data: new Uint8Array(await blob.arrayBuffer()),
          cMapUrl: asset('cmaps/'), cMapPacked: true, standardFontDataUrl: asset('standard_fonts/'),
          wasmUrl: asset('wasm/') });
        this.loadingTask = loadingTask;
        this.pdf = await loadingTask.promise;
        if (this.destroyed) { await loadingTask.destroy(); return; }
        this.pages.set(this.pdf.numPages);
        await this.renderPage();
      }
    } catch {
      if (!this.destroyed) this.error.set('Não foi possível pré-visualizar este arquivo. Ele permanece disponível para download.');
    } finally {
      if (!this.destroyed) this.loading.set(false);
    }
  }
  changeZoom(delta: number): void { this.zoom.set(Math.max(.5, Math.min(3, this.zoom() + delta))); if (this.pdf) void this.renderPage(); }
  fit(): void { this.zoom.set(1); if (this.pdf) void this.renderPage(); }
  changePage(delta: number): void { this.page.set(Math.max(1, Math.min(this.pages(), this.page() + delta))); if (this.pdf) void this.renderPage(); }
  imageFailed(): void { this.error.set('Não foi possível pré-visualizar esta imagem. Ela permanece disponível para download.'); }
  private async renderPage(): Promise<void> {
    if (!this.pdf || this.destroyed) return;
    const version = ++this.renderVersion;
    const previous = this.rendering;
    previous?.cancel();
    try { await previous?.promise; } catch { /* A newer render superseded this one. */ }
    if (version !== this.renderVersion || this.destroyed) return;
    try {
      const page = await this.pdf.getPage(this.page());
      if (version !== this.renderVersion || this.destroyed) return;
      const base = page.getViewport({ scale: 1 });
      const width = Math.max(100, this.area.nativeElement.clientWidth - 24);
      const density = Math.min(globalThis.devicePixelRatio || 1, 2);
      const scale = Math.min(width / base.width * this.zoom(), Math.sqrt(16_000_000 / (base.width * base.height * density ** 2)));
      const viewport = page.getViewport({ scale });
      const canvas = this.canvas.nativeElement;
      canvas.width = Math.floor(viewport.width * density);
      canvas.height = Math.floor(viewport.height * density);
      canvas.style.width = viewport.width + 'px'; canvas.style.height = viewport.height + 'px';
      const context = canvas.getContext('2d');
      if (!context) throw new Error('Canvas unavailable');
      this.rendering = page.render({ canvas, canvasContext: context, viewport, transform: density === 1 ? undefined : [density, 0, 0, density, 0, 0] });
      await this.rendering.promise;
    } catch {
      if (version === this.renderVersion && !this.destroyed) this.error.set('Não foi possível renderizar esta página. O arquivo permanece disponível para download.');
    }
  }
  download(): void {
    if (!this.blob) return;
    const url = URL.createObjectURL(this.blob);
    const link = document.createElement('a'); link.href = url; link.download = this.data.fileName; link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
  ngOnDestroy(): void {
    this.destroyed = true; this.renderVersion++;
    this.request?.unsubscribe(); this.resize?.disconnect(); this.rendering?.cancel();
    if (this.loadingTask) void this.loadingTask.destroy();
    if (this.imageUrl()) URL.revokeObjectURL(this.imageUrl());
    this.blob = null;
  }
}
