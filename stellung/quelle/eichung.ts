export const EICHUNG: [gerechnet: number, angezeigt: number][] = [
  [0, 0],
  [1, 1],
];

export function eiche(quote: number): number {
  let i = 1;
  while (i < EICHUNG.length - 1 && quote > EICHUNG[i]![0]) i++;
  const [a, b] = [EICHUNG[i - 1]!, EICHUNG[i]!];
  const t = b[0] === a[0] ? 1 : Math.max(0, Math.min(1, (quote - a[0]) / (b[0] - a[0])));
  return a[1] + t * (b[1] - a[1]);
}
