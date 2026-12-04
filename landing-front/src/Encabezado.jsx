import { useEffect, useState } from 'react'
import { Button } from 'hotel-ui'
import { APP_URL } from './api.js'
import { HOTEL } from './contenido.js'

const ENLACES = [['#habitaciones', 'Habitaciones'], ['#servicios', 'Servicios'], ['#contacto', 'Contacto']]

// En pantallas pequeñas el menú se pliega en un botón; en escritorio se ve completo
export default function Encabezado() {
  const [abierto, setAbierto] = useState(false)
  const cerrar = () => setAbierto(false)

  useEffect(() => {
    if (!abierto) return
    const h = (e) => e.key === 'Escape' && cerrar()
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [abierto])

  return (
    <header className={`ln-encabezado ${abierto ? 'abierto' : ''}`}>
      <a className="ln-marca" href="#inicio" onClick={cerrar}>{HOTEL.nombre}</a>
      <button type="button" className="ln-menu-boton" aria-expanded={abierto} aria-controls="ln-menu"
        aria-label={abierto ? 'Cerrar menú' : 'Abrir menú'} onClick={() => setAbierto(!abierto)}>
        <span aria-hidden="true" />
      </button>
      <div id="ln-menu" className="ln-menu">
        <nav aria-label="Secciones">
          {ENLACES.map(([href, texto]) => <a key={href} href={href} onClick={cerrar}>{texto}</a>)}
        </nav>
        <div className="ln-acciones">
          <Button as="a" variant="ghost" href={`${APP_URL}/login`}>Iniciar sesión</Button>
          <Button as="a" href="#reservar" onClick={cerrar}>Reservar</Button>
        </div>
      </div>
    </header>
  )
}
