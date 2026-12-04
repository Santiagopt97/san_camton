import { fireEvent, render, screen } from '@testing-library/react'
import Encabezado from './Encabezado.jsx'

describe('Encabezado', () => {
  // Review Focus 5: sin ningún .env los botones llevan a la aplicación por defecto
  test('«Iniciar sesión» va al portal y «Reservar» a la reserva de la landing, sin login', () => {
    render(<Encabezado />)
    expect(screen.getByRole('link', { name: 'Iniciar sesión' })).toHaveAttribute('href', 'http://localhost:5173/login')
    expect(screen.getByRole('link', { name: 'Reservar' })).toHaveAttribute('href', '#reservar')
  })

  test('el botón del menú móvil abre y cierra el menú', () => {
    render(<Encabezado />)
    const boton = screen.getByRole('button', { name: 'Abrir menú' })
    expect(boton).toHaveAttribute('aria-expanded', 'false')
    fireEvent.click(boton)
    expect(screen.getByRole('button', { name: 'Cerrar menú' })).toHaveAttribute('aria-expanded', 'true')
    fireEvent.click(screen.getByRole('link', { name: 'Servicios' }))
    expect(screen.getByRole('button', { name: 'Abrir menú' })).toHaveAttribute('aria-expanded', 'false')
  })

  test('la navegación lleva a las secciones de la página', () => {
    render(<Encabezado />)
    expect(screen.getByRole('link', { name: 'Habitaciones' })).toHaveAttribute('href', '#habitaciones')
    expect(screen.getByRole('link', { name: 'Servicios' })).toHaveAttribute('href', '#servicios')
    expect(screen.getByRole('link', { name: 'Contacto' })).toHaveAttribute('href', '#contacto')
  })
})
