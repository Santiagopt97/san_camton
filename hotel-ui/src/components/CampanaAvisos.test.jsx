import { render, screen, act, fireEvent } from '@testing-library/react'
import CampanaAvisos from './CampanaAvisos.jsx'
import AppShell from './AppShell.jsx'

function conexionFalsa() {
  const c = { alAvisoFn: null, iniciar: vi.fn(() => Promise.resolve()), detener: vi.fn(() => Promise.resolve()), alAviso: (fn) => { c.alAvisoFn = fn } }
  return c
}

describe('CampanaAvisos', () => {
  test('sin avisos no muestra contador y la lista dice "Sin avisos"', () => {
    render(<CampanaAvisos url="http://hub" crear={() => conexionFalsa()} />)
    expect(screen.queryByTestId('contador-avisos')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: /avisos/i }))
    expect(screen.getByText('Sin avisos')).toBeInTheDocument()
  })

  test('muestra el contador, abre la lista con los textos y marca leídos', () => {
    const c = conexionFalsa()
    render(<CampanaAvisos url="http://hub" crear={() => c} />)
    act(() => c.alAvisoFn({ tipo: 'reserva.nueva', datos: { habitacion: '201', cliente: 'Ana Pérez' } }))
    act(() => c.alAvisoFn({ tipo: 'huesped.registrado', datos: { nombre: 'Luis Gómez' } }))
    expect(screen.getByTestId('contador-avisos')).toHaveTextContent('2')

    fireEvent.click(screen.getByRole('button', { name: /avisos/i }))

    expect(screen.getByText('Nueva reserva · hab. 201 · Ana Pérez')).toBeInTheDocument()
    expect(screen.getByText('Huésped registrado · Luis Gómez')).toBeInTheDocument()
    expect(screen.queryByTestId('contador-avisos')).toBeNull()
  })
})

describe('AppShell acciones', () => {
  test('pinta `acciones` cuando se da', () => {
    render(<AppShell section="X" nav={null} user="Ana" onLogout={() => {}} acciones={<span>CAMPANA</span>}>c</AppShell>)
    expect(screen.getByText('CAMPANA')).toBeInTheDocument()
  })
  test('sin `acciones` no pinta nada extra', () => {
    const { container } = render(<AppShell section="X" nav={null} user="Ana" onLogout={() => {}}>c</AppShell>)
    expect(container.querySelector('.acciones')).toBeNull()
  })
})
