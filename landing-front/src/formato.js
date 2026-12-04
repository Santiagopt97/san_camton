export const cop = (n) => new Intl.NumberFormat('es-CO', { style: 'currency', currency: 'COP', maximumFractionDigits: 0 }).format(n)

// '2026-12-24' → 'jue, 24 dic 2026' (sin pasar por UTC: la fecha es local)
export const fechaLarga = (iso) => {
  if (!iso) return ''
  const [a, m, d] = iso.split('-').map(Number)
  return new Intl.DateTimeFormat('es-CO', { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' }).format(new Date(a, m - 1, d))
}
