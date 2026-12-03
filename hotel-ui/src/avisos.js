import { useCallback, useEffect, useState } from 'react'
import { HubConnectionBuilder, HttpTransportType, LogLevel } from '@microsoft/signalr'

const MAXIMO = 20

const TITULOS = {
  'reserva.nueva': 'Nueva reserva',
  'reserva.checkin': 'Check-in',
  'reserva.checkout': 'Check-out',
  'reserva.cancelada': 'Reserva cancelada',
}

// Texto corto de un aviso para la campana. Tolera datos incompletos.
export function textoAviso(aviso) {
  const d = aviso?.datos ?? {}
  if (aviso?.tipo === 'huesped.registrado') return ['Huésped registrado', d.nombre].filter(Boolean).join(' · ')
  const titulo = TITULOS[aviso?.tipo]
  if (!titulo) return 'Aviso'
  return [titulo, d.habitacion && `hab. ${d.habitacion}`, d.cliente].filter(Boolean).join(' · ')
}

// Conexión de solo lectura al servicio de comunicaciones: WebSockets con la cookie de sesión y reconexión automática
export function crearConexionAvisos(url) {
  const hub = new HubConnectionBuilder()
    .withUrl(url, { transport: HttpTransportType.WebSockets, skipNegotiation: true, withCredentials: true })
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (c) => Math.min(1000 * 2 ** c.previousRetryCount, 30000) })
    .configureLogging(LogLevel.None)
    .build()
  let detenida = false
  return {
    // `withAutomaticReconnect` solo cubre conexiones que ya se establecieron una vez: si el hub no está al cargar la
    // pantalla (arranque simultáneo, reinicio), el primer intento se repite con espera creciente hasta lograrlo.
    iniciar: async () => {
      for (let n = 0; !detenida; n++) {
        try { await hub.start(); return } catch {
          if (detenida) return
          await new Promise((r) => setTimeout(r, Math.min(1000 * 2 ** n, 30000)))
        }
      }
    },
    alAviso: (fn) => hub.on('Aviso', fn),
    detener: () => { detenida = true; return hub.stop() },
  }
}

// Avisos en tiempo real (el más reciente primero, máximo 20). Si el servicio no está, la pantalla sigue sin avisos.
export function useAvisos(url, { crear = crearConexionAvisos } = {}) {
  const [avisos, setAvisos] = useState([])
  const [sinLeer, setSinLeer] = useState(0)

  useEffect(() => {
    let conexion
    try { conexion = crear(url) } catch { return undefined }
    conexion.alAviso((a) => {
      setAvisos((prev) => [a, ...prev].slice(0, MAXIMO))
      setSinLeer((n) => Math.min(MAXIMO, n + 1))
    })
    Promise.resolve().then(() => conexion.iniciar()).catch(() => {})
    return () => { Promise.resolve(conexion.detener()).catch(() => {}) }
  }, [url, crear])

  const marcarLeidos = useCallback(() => setSinLeer(0), [])
  return { avisos, sinLeer, marcarLeidos }
}
