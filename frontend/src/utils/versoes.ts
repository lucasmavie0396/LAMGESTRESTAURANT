/** A versão «a» é anterior a «b»? Compara número a número (1.0.9 é anterior a 1.0.10); versões desconhecidas não contam. */
export function versaoAnterior(a: string | null | undefined, b: string | null | undefined): boolean {
  const ler = (v: string | null | undefined) => (v && /^\d+(\.\d+)+$/.test(v) ? v.split('.').map(Number) : null)
  const [x, y] = [ler(a), ler(b)]
  if (!x || !y) return false
  for (let i = 0; i < Math.max(x.length, y.length); i++) {
    const d = (x[i] ?? 0) - (y[i] ?? 0)
    if (d !== 0) return d < 0
  }
  return false
}
