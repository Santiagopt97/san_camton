import { CABECERA_CSRF, extraerError, fetchSeguro } from 'hotel-ui'

// Detrás del proxy reverso todo va por el mismo dominio: las variables llegan vacías y las rutas quedan relativas
const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:5003'
const RESERVAS = import.meta.env.VITE_RESERVAS_API_URL ?? 'http://localhost:5004'
// Portal (auth-front): a donde lleva «Iniciar sesión»
export const APP_URL = import.meta.env.VITE_APP_URL ?? 'http://localhost:5173'

async function json(res) {
  if (!res.ok) throw new Error(await extraerError(res))
  return res.json()
}

// Lecturas y reserva públicas: sin credenciales (la landing no tiene sesión)
export async function listarHabitaciones() {
  return json(await fetchSeguro(`${BASE}/api/publico/habitaciones`))
}

export async function buscarDisponibles({ entrada, salida, huespedes }) {
  const q = new URLSearchParams({ entrada, salida, huespedes: String(huespedes) })
  return json(await fetchSeguro(`${RESERVAS}/api/publico/reservas/disponibles?${q}`))
}

export async function reservar(datos) {
  return json(await fetchSeguro(`${RESERVAS}/api/publico/reservas`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', [CABECERA_CSRF.nombre]: CABECERA_CSRF.valor },
    body: JSON.stringify(datos),
  }))
}
