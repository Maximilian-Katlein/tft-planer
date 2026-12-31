import type { GameData } from './data/types.ts';

const EINHEIT_ALIAS: Record<string, string> = { seraphine: 'seraphine_indie' };

export const einheitSchluessel = (id: string): string =>
  id
    .toLowerCase()
    .replace(/^(da|tft\d*)_/, '')
    .replace(/^19_/, '')
    .replace(/19(?=_|$)/, '');

export interface Zuordnung {
  einheit(schluessel: unknown): string | null;
  item(schluessel: unknown): string | null;
  augment(schluessel: unknown): string | null;
}

export function zuordnung(data: GameData): Zuordnung {
  const einheiten = new Map<string, string>();
  for (const u of data.units) if (u.shop) einheiten.set(einheitSchluessel(u.id), u.id);
  for (const u of data.units) einheiten.set(u.id.toLowerCase(), u.id);
  for (const [von, nach] of Object.entries(EINHEIT_ALIAS)) {
    const id = einheiten.get(nach);
    if (id) einheiten.set(von, id);
  }
  const items = new Map(data.items.filter((i) => i.kind !== 'consumable').map((i) => [i.id.toLowerCase(), i.id]));
  const augments = new Map(data.augments.map((a) => [a.id.toLowerCase(), a.id]));
  const suche = (karte: Map<string, string>) => (s: unknown) => (typeof s === 'string' ? (karte.get(s.toLowerCase()) ?? null) : null);
  return { einheit: suche(einheiten), item: suche(items), augment: suche(augments) };
}
