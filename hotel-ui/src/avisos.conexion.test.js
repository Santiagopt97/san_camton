import { crearConexionAvisos } from './avisos.js'

const hubs = []
vi.mock('@microsoft/signalr', () => {
  class HubConnectionBuilder {
    withUrl() { return this }
    withAutomaticReconnect() { return this }
    configureLogging() { return this }
    build() {
      const h = { intentos: 0, falla: 0, detenido: false, on: vi.fn(), stop: vi.fn(async () => { h.detenido = true }),
        start: vi.fn(async () => { h.intentos++; if (h.intentos <= h.falla) throw new Error('hub caído') }) }
      hubs.push(h)
      return h
    }
  }
  return { HubConnectionBuilder, HttpTransportType: { WebSockets: 1 }, LogLevel: { None: 0 } }
})

beforeEach(() => { hubs.length = 0; vi.useFakeTimers() })
afterEach(() => { vi.useRealTimers() })

describe('crearConexionAvisos', () => {
  test('Reintenta_iniciar_con_espera_si_el_hub_no_estaba_disponible', async () => {
    const c = crearConexionAvisos('http://hub')
    hubs[0].falla = 3
    const lista = c.iniciar()
    await vi.advanceTimersByTimeAsync(1000 + 2000 + 4000)
    await lista
    expect(hubs[0].start).toHaveBeenCalledTimes(4)
  })

  test('Deja_de_reintentar_al_detener', async () => {
    const c = crearConexionAvisos('http://hub')
    hubs[0].falla = 99
    const lista = c.iniciar()
    await vi.advanceTimersByTimeAsync(1000)
    await c.detener()
    await vi.advanceTimersByTimeAsync(60000)
    await lista
    expect(hubs[0].start.mock.calls.length).toBeLessThanOrEqual(3)
    const antes = hubs[0].start.mock.calls.length
    await vi.advanceTimersByTimeAsync(60000)
    expect(hubs[0].start.mock.calls.length).toBe(antes)
  })

  test('La_espera_entre_intentos_no_pasa_de_30_segundos', async () => {
    const c = crearConexionAvisos('http://hub')
    hubs[0].falla = 99
    c.iniciar()
    await vi.advanceTimersByTimeAsync(1000 + 2000 + 4000 + 8000 + 16000)
    const antes = hubs[0].start.mock.calls.length
    await vi.advanceTimersByTimeAsync(30000)
    expect(hubs[0].start.mock.calls.length).toBe(antes + 1)
    await c.detener()
  })
})
