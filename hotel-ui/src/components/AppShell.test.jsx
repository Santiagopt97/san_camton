import { fireEvent, render, screen } from '@testing-library/react'
import AppShell from './AppShell.jsx'

const nav = <><a href="#a">Listado</a><a href="#b">Nueva</a></>

describe('AppShell adaptativo', () => {
  test('el botón de menú abre y cierra la navegación', () => {
    render(<AppShell section="Clientes" nav={nav} user="Ana" onLogout={() => {}}><p>x</p></AppShell>)
    const boton = screen.getByRole('button', { name: 'Menú' })
    expect(boton).toHaveAttribute('aria-expanded', 'false')
    fireEvent.click(boton)
    expect(boton).toHaveAttribute('aria-expanded', 'true')
    fireEvent.click(boton)
    expect(boton).toHaveAttribute('aria-expanded', 'false')
  })

  test('pulsar un enlace de la navegación cierra el menú', () => {
    render(<AppShell section="Clientes" nav={nav} user="Ana" onLogout={() => {}}><p>x</p></AppShell>)
    const boton = screen.getByRole('button', { name: 'Menú' })
    fireEvent.click(boton)
    expect(boton).toHaveAttribute('aria-expanded', 'true')
    fireEvent.click(screen.getByText('Nueva'))
    expect(boton).toHaveAttribute('aria-expanded', 'false')
  })

  test('sigue mostrando sección, usuario, acciones y Salir', () => {
    const onLogout = vi.fn()
    render(<AppShell section="Reservas" nav={nav} user="Ana" acciones={<span>campana</span>} onLogout={onLogout}><p>x</p></AppShell>)
    expect(screen.getByText('· Reservas')).toBeInTheDocument()
    expect(document.querySelector('.user')).toHaveTextContent('Ana')
    expect(screen.getByText('campana')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Salir' }))
    expect(onLogout).toHaveBeenCalledTimes(1)
  })
})
