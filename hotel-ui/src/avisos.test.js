import { renderHook, act } from '@testing-library/react'
import { textoAviso, useAvisos } from './avisos.js'

const datosReserva = { reservaId: 'r1', habitacion: '201', cliente: 'Ana Pérez' }

describe('textoAviso', () => {
  test.each([
    ['reserva.nueva', datosReserva, 'Nueva reserva · hab. 201 · Ana Pérez'],
    ['reserva.checkin', datosReserva, 'Check-in · hab. 201 · Ana Pérez'],
    ['reserva.checkout', datosReserva, 'Check-out · hab. 201 · Ana Pérez'],
    ['reserva.cancelada', datosReserva, 'Reserva cancelada · hab. 201 · Ana Pérez'],
    ['huesped.registrado', { nombre: 'Luis Gómez' }, 'Huésped registrado · Luis Gómez'],
  ])('%s', (tipo, datos, esperado) => {
    expect(textoAviso({ tipo, datos })).toBe(esperado)
  })

  test('un tipo desconocido se muestra como "Aviso"', () => {
    expect(textoAviso({ tipo: 'otra.cosa', datos: {} })).toBe('Aviso')
  })

  test('tolera datos incompletos sin lanzar', () => {
    expect(textoAviso({ tipo: 'reserva.nueva', datos: { habitacion: '201' } })).toBe('Nueva reserva · hab. 201')
    expect(textoAviso({ tipo: 'reserva.nueva' })).toBe('Nueva reserva')
  })
})

function conexionFalsa({ falla = false } = {}) {
  const c = {
    detenida: false, alAvisoFn: null,
    iniciar: vi.fn(() => (falla ? Promise.reject(new Error('hub caído')) : Promise.resolve())),
    alAviso: (fn) => { c.alAvisoFn = fn },
    detener: vi.fn(() => { c.detenida = true; return Promise.resolve() }),
  }
  return c
}

describe('useAvisos', () => {
  test('Agrega_el_aviso_recibido_al_principio_y_cuenta_sin_leer', () => {
    const c = conexionFalsa()
    const { result } = renderHook(() => useAvisos('http://hub', { crear: () => c }))
    act(() => c.alAvisoFn({ tipo: 'reserva.nueva', datos: datosReserva, fecha: 'a' }))
    act(() => c.alAvisoFn({ tipo: 'reserva.checkin', datos: datosReserva, fecha: 'b' }))
    expect(result.current.avisos.map((a) => a.tipo)).toEqual(['reserva.checkin', 'reserva.nueva'])
    expect(result.current.sinLeer).toBe(2)
  })

  test('marcarLeidos_pone_el_contador_en_cero', () => {
    const c = conexionFalsa()
    const { result } = renderHook(() => useAvisos('http://hub', { crear: () => c }))
    act(() => c.alAvisoFn({ tipo: 'reserva.nueva', datos: datosReserva }))
    act(() => result.current.marcarLeidos())
    expect(result.current.sinLeer).toBe(0)
    expect(result.current.avisos).toHaveLength(1)
    act(() => c.alAvisoFn({ tipo: 'reserva.nueva', datos: datosReserva }))
    expect(result.current.sinLeer).toBe(1)
  })

  test('Guarda_como_maximo_20', () => {
    const c = conexionFalsa()
    const { result } = renderHook(() => useAvisos('http://hub', { crear: () => c }))
    act(() => { for (let i = 0; i < 25; i++) c.alAvisoFn({ tipo: 'reserva.nueva', datos: { ...datosReserva, habitacion: String(i) } }) })
    expect(result.current.avisos).toHaveLength(20)
    expect(result.current.avisos[0].datos.habitacion).toBe('24')
    expect(result.current.sinLeer).toBe(20)
  })

  test('Detiene_la_conexion_al_desmontar', () => {
    const c = conexionFalsa()
    const { unmount } = renderHook(() => useAvisos('http://hub', { crear: () => c }))
    unmount()
    expect(c.detener).toHaveBeenCalledTimes(1)
  })

  test('Si_iniciar_falla_no_lanza_y_la_pantalla_sigue', async () => {
    const c = conexionFalsa({ falla: true })
    const { result } = renderHook(() => useAvisos('http://hub', { crear: () => c }))
    await act(async () => { await Promise.resolve() })
    expect(result.current.avisos).toEqual([])
    expect(result.current.sinLeer).toBe(0)
  })

  test('Si_crear_la_conexion_lanza_tampoco_rompe', () => {
    const { result } = renderHook(() => useAvisos('http://hub', { crear: () => { throw new Error('sin websocket') } }))
    expect(result.current.avisos).toEqual([])
  })
})
