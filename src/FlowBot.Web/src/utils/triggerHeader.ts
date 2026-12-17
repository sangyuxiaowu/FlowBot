import type { FlowTrigger } from '../types';

export function updateTriggerHeader(source: string, trigger: FlowTrigger | null): string {
  const newline = source.includes('\r\n') ? '\r\n' : '\n';
  const lines = source.split(/\r?\n/);
  let headerEnd = 0;
  while (headerEnd < lines.length && lines[headerEnd].trim().startsWith('//')) {
    headerEnd++;
  }

  const header = lines.slice(0, headerEnd).filter(line => !/^\/\/\s*trigger\s*:/.test(line.trim()));
  if (trigger) header.push(`// trigger: ${JSON.stringify(trigger)}`);
  return [...header, ...lines.slice(headerEnd)].join(newline);
}
