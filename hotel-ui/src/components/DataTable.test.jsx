import { render, screen } from '@testing-library/react'
import DataTable from './DataTable.jsx'

const columns = [
  { header: 'Nombre', cell: (r) => r.nombre },
  { header: 'Estado', cell: (r) => r.estado },
  { header: '', cell: () => <button>Editar</button> },
]
const rows = [{ id: 1, nombre: 'Ana', estado: 'Activa' }]

describe('DataTable adaptativa', () => {
  test('las celdas llevan data-label con el encabezado de su columna', () => {
    render(<DataTable columns={columns} rows={rows} />)
    expect(screen.getByText('Ana')).toHaveAttribute('data-label', 'Nombre')
    expect(screen.getByText('Activa')).toHaveAttribute('data-label', 'Estado')
  })

  test('una columna sin encabezado no lleva data-label', () => {
    render(<DataTable columns={columns} rows={rows} />)
    const celdaAcciones = screen.getByRole('button', { name: 'Editar' }).closest('td')
    expect(celdaAcciones).not.toHaveAttribute('data-label')
  })

  test('el estado vacío y la carga siguen ocupando todas las columnas', () => {
    const { container, rerender } = render(<DataTable columns={columns} rows={[]} empty="Nada" />)
    expect(container.querySelector('td.empty')).toHaveAttribute('colspan', '3')
    rerender(<DataTable columns={columns} rows={[]} loading />)
    expect(container.querySelector('td.loading-row')).toHaveAttribute('colspan', '3')
  })
})
