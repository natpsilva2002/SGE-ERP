// PDF.js parsing/rendering uses synthetic OS documents; never fetch production files.
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {resolve} from 'node:path';
import {createCanvas} from '@napi-rs/canvas';
import {getDocument} from 'pdfjs-dist/legacy/build/pdf.mjs';
const path=resolve(process.argv[2]??'.angular/attachment-preview-check/sample.pdf');
const bytes=new Uint8Array(await readFile(path));
const task=getDocument({data:bytes,isEvalSupported:false});
try {
  const pdf=await task.promise;assert.equal(pdf.numPages,2);
  const dimensions=[];
  for(const [pageNumber,scale] of [[1,.75],[2,.75],[1,1.5]]) {
    const page=await pdf.getPage(pageNumber);const viewport=page.getViewport({scale});
    const canvas=createCanvas(Math.ceil(viewport.width),Math.ceil(viewport.height));
    await page.render({canvas,canvasContext:canvas.getContext('2d'),viewport}).promise;
    assert.ok(canvas.toBuffer('image/png').length>2000,'Rendered PDF page must contain content');
    dimensions.push(canvas.width);
  }
  assert.ok(dimensions[2]>dimensions[0],'Zoom increases rendered page width');
  console.log('PASS: PDF.js reads two pages, renders both and zooms using the installed engine.');
} finally {await task.destroy();}
