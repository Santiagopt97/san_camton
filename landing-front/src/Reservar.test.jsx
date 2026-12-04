import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { hoyLocal } from 'hotel-ui'
import Reservar from './Reservar.jsx'

const ok = (cuerpo) => ({ ok: true, status: 200, json: async () => cuerpo })
const falla = (status, message) => ({ ok: false, status, json: async () => ({ message }) })
let fetchFalso
beforeEach(() => { fetchFalso = vi.fn(); vi.stubGlobal('fetch', fetchFalso) })
afterEach(() => vi.unstubAllGlobals())

const dias = (n) => {
  const d = new Date(`${hoyLocal()}T00:00:00`); d.setDate(d.getDate() + n)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}
const LIBRES = [
  { id: 'h1', numero: '101', tipo: 'Sencilla', capacidad: 1, precioNoche: 120000, noches: 2, total: 240000, imagenes: [] },
  { id: 'h2', numero: '201', tipo: 'Doble', capacidad: 2, precioNoche: 180000, noches: 2, total: 360000, imagenes: [] },
]
const COMPROBANTE = { codigo: 'abcd1234-0000-0000-0000-000000000000', habitacion: '201', tipo: 'Doble',
  fechaEntrada: dias(3), fechaSalida: dias(5), noches: 2, huespedes: 2, total: 360000, estado: 'Confirmada' }

const escribir = (etiqueta, valor) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } })

async function buscar(huespedes = '2') {
  escribir('Entrada', dias(3)); escribir('Salida', dias(5)); escribir('Huéspedes', huespedes)
  fireEvent.click(screen.getByRole('button', { name: 'Ver disponibilidad' }))
}

describe('Reservar (sin cuenta)', () => {
  test('busca disponibilidad en la API pública, sin credenciales', async () => {
    fetchFalso.mockResolvedValue(ok(LIBRES))
    render(<Reservar />)
    await buscar()
    await screen.findByRole('heading', { name: /Doble/ })
    const [url, opciones] = fetchFalso.mock.calls[0]
    expect(url).toBe(`http://localhost:5004/api/publico/reservas/disponibles?entrada=${dias(3)}&salida=${dias(5)}&huespedes=2`)
    expect(opciones?.credentials).toBeUndefined()
  })

  test('no busca con fechas inválidas', async () => {
    render(<Reservar />)
    escribir('Entrada', dias(5)); escribir('Salida', dias(3))
    fireEvent.click(screen.getByRole('button', { name: 'Ver disponibilidad' }))
    expect(await screen.findByText('Debe ser posterior a la entrada')).toBeInTheDocument()
    expect(fetchFalso).not.toHaveBeenCalled()
  })

  test('el tipo que se miraba en la ficha sale primero', async () => {
    fetchFalso.mockResolvedValue(ok(LIBRES))
    render(<Reservar preferencia={{ tipo: 'Doble' }} />)
    await buscar()
    const titulos = await screen.findAllByRole('heading', { level: 4 })
    expect(titulos[0]).toHaveTextContent('Doble')
  })

  test('elige habitación, deja sus datos y recibe el comprobante', async () => {
    fetchFalso.mockResolvedValueOnce(ok(LIBRES)).mockResolvedValueOnce(ok(COMPROBANTE))
    render(<Reservar />)
    await buscar()
    const doble = (await screen.findByRole('heading', { name: /Doble/ })).closest('article')
    fireEvent.click(within(doble).getByRole('button', { name: 'Elegir' }))

    escribir('Número de documento', '1234567890'); escribir('Nombres', 'Ana'); escribir('Apellidos', 'Pérez')
    escribir('Correo', 'ana@correo.com')
    fireEvent.click(screen.getByRole('button', { name: /Confirmar reserva/ }))

    expect(await screen.findByText('¡Reserva confirmada!')).toBeInTheDocument()
    expect(screen.getByText('ABCD1234')).toBeInTheDocument()
    const [url, opciones] = fetchFalso.mock.calls[1]
    expect(url).toBe('http://localhost:5004/api/publico/reservas')
    expect(opciones.method).toBe('POST')
    expect(opciones.credentials).toBeUndefined()
    expect(opciones.headers['X-Requested-With']).toBe('hotel-ui')
    expect(JSON.parse(opciones.body)).toEqual({
      habitacionId: 'h2', fechaEntrada: dias(3), fechaSalida: dias(5), huespedes: 2,
      tipoDocumento: 'CC', numeroDocumento: '1234567890', nombres: 'Ana', apellidos: 'Pérez',
      email: 'ana@correo.com', telefono: null, notas: null,
    })
  })

  test('no envía la reserva si faltan datos del huésped', async () => {
    fetchFalso.mockResolvedValue(ok(LIBRES))
    render(<Reservar />)
    await buscar()
    fireEvent.click((await screen.findAllByRole('button', { name: 'Elegir' }))[0])
    fireEvent.click(screen.getByRole('button', { name: /Confirmar reserva/ }))
    expect((await screen.findAllByText('Este campo es obligatorio')).length).toBeGreaterThan(0)
    expect(fetchFalso).toHaveBeenCalledTimes(1)
  })

  test('muestra el error de la API (p. ej. habitación ya reservada)', async () => {
    fetchFalso.mockResolvedValueOnce(ok(LIBRES)).mockResolvedValueOnce(falla(409, 'La habitación ya está reservada en esas fechas.'))
    render(<Reservar />)
    await buscar()
    fireEvent.click((await screen.findAllByRole('button', { name: 'Elegir' }))[0])
    escribir('Número de documento', '1234567890'); escribir('Nombres', 'Ana'); escribir('Apellidos', 'Pérez')
    escribir('Correo', 'ana@correo.com')
    fireEvent.click(screen.getByRole('button', { name: /Confirmar reserva/ }))
    expect(await screen.findByText('La habitación ya está reservada en esas fechas.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByText('¡Reserva confirmada!')).not.toBeInTheDocument())
  })

  test('sin habitaciones libres lo dice y deja cambiar las fechas', async () => {
    fetchFalso.mockResolvedValue(ok([]))
    render(<Reservar />)
    await buscar()
    expect(await screen.findByText(/No hay habitaciones disponibles/)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Cambiar fechas' }))
    expect(screen.getByRole('button', { name: 'Ver disponibilidad' })).toBeInTheDocument()
  })
})
