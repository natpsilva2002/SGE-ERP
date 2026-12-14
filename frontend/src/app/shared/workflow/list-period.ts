export function recentPeriod(days: number): { start: string; end: string } {
  const today = new Date();
  const firstDay = new Date(today.getFullYear(), today.getMonth(), today.getDate() - days + 1);
  return { start: dateInputValue(firstDay), end: dateInputValue(today) };
}

export function matchesDateRange(value: string, start: string, end: string): boolean {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return false;
  const day = dateInputValue(date);
  return (!start || day >= start) && (!end || day <= end);
}

export function periodBoundary(day: string, exclusiveEnd = false): string {
  if (!day) return '';
  const date = new Date(day + 'T00:00:00');
  if (exclusiveEnd) date.setDate(date.getDate() + 1);
  return date.toISOString();
}

function dateInputValue(date: Date): string {
  return [date.getFullYear(), date.getMonth() + 1, date.getDate()]
    .map(part => String(part).padStart(2, '0')).join('-');
}
