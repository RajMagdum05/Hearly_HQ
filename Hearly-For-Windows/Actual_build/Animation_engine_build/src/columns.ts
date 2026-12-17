// Keep individual blocks legible in the notepad and bound the number of SVG elements.
export const MAX_COLUMN_LEVEL = 12;

export function columnHeights(content: unknown): number[] | undefined {
  if (!Array.isArray(content) || content.length < 1 || content.length > 12) return;
  if (!content.every(height => typeof height === 'string' && /^(0|[1-9]\d*)$/.test(height) && Number(height) <= MAX_COLUMN_LEVEL)) return;
  return content.map(Number);
}

export function validColumnFill(range: unknown, level: unknown, length?: number): range is [number, number] {
  return Array.isArray(range) && range.length === 2 && range.every(Number.isInteger)
    && range[0] >= 0 && range[1] >= range[0] && (length === undefined || range[1] < length)
    && typeof level === 'number' && Number.isInteger(level) && level > 0 && level <= MAX_COLUMN_LEVEL;
}
