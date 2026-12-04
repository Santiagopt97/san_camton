import { useState } from 'react'
import Encabezado from './Encabezado.jsx'
import Portada from './Portada.jsx'
import Habitaciones from './Habitaciones.jsx'
import Reservar from './Reservar.jsx'
import Servicios from './Servicios.jsx'
import Contacto from './Contacto.jsx'
import Pie from './Pie.jsx'

export default function App() {
  // Tipo de habitación que se estaba mirando al pulsar «Reservar» en su ficha: sale primero en la búsqueda
  const [preferencia, setPreferencia] = useState(null)
  const irAReservar = (tipo) => {
    setPreferencia({ tipo: tipo.tipo })
    document.getElementById('reservar')?.scrollIntoView?.({ behavior: 'smooth', block: 'start' })
  }

  return (
    <>
      <a className="ln-saltar" href="#reservar">Ir a reservar</a>
      <Encabezado />
      <main className="ln-main">
        <Portada />
        <Habitaciones onReservar={irAReservar} />
        <Reservar preferencia={preferencia} />
        <Servicios />
        <Contacto />
      </main>
      <Pie />
      <a className="ln-cta-movil" href="#reservar">Reservar ahora</a>
    </>
  )
}
