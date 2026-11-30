export interface SearchOption {
  value: string;
  label: string;
  terms: string[];
  detail?: string;
}

export function normalizeSearch(value: string): string {
  const normalized = value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR').trim();
  return /^[0-9.\s/-]+$/.test(normalized) && /[0-9]/.test(normalized) ? normalized.replace(/\D/g, '') : normalized;
}

export function filterOptions(options: readonly SearchOption[], query: string): SearchOption[] {
  const term = normalizeSearch(query);
  const rank = (option: SearchOption): number => {
    const values = [option.label, ...option.terms].map(normalizeSearch);
    if (!term || values.some(value => value.startsWith(term))) return 0;
    return values.some(value => value.includes(term)) ? 1 : 2;
  };
  return options.filter(option => rank(option) < 2).sort((a, b) =>
    rank(a) - rank(b) || a.label.localeCompare(b.label, 'pt-BR', { sensitivity: 'base', numeric: true }) || a.value.localeCompare(b.value));
}

export function materialOptions(items: readonly { id: string; description: string; code: string }[]): SearchOption[] {
  return items.map(item => ({ value: item.id, label: item.description, detail: item.code, terms: [item.code] }));
}

export function supplierOptions(suppliers: readonly { id: string; tradeName: string; corporateName: string; document: string }[]): SearchOption[] {
  return suppliers.map(supplier => ({
    value: supplier.id,
    label: supplier.tradeName || supplier.corporateName,
    detail: supplier.document,
    terms: [supplier.tradeName, supplier.corporateName, supplier.document, supplier.document.replace(/\D/g, '')]
  }));
}
