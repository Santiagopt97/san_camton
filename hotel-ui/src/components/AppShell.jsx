import { useState } from 'react'
import Button from './Button.jsx'

// Barra superior + contenedor. `nav` recibe los NavLink del front.
// En móvil (≤640 px) la navegación se pliega tras un botón de menú; en tablet y escritorio se ve siempre (lo decide el CSS).
export default function AppShell({ section, nav, user, onLogout, acciones, children }) {
  const [menuAbierto, setMenuAbierto] = useState(false)
  // Pulsar un enlace del menú lo cierra (en escritorio no tiene efecto visible)
  const alPulsarNav = (e) => { if (e.target.closest('a')) setMenuAbierto(false) }
  return (
    <>
      <header className="topbar">
        <h1>Hotel <span>· {section}</span></h1>
        <button type="button" className="menu-boton" aria-label="Menú" aria-expanded={menuAbierto}
          onClick={() => setMenuAbierto((v) => !v)}>☰</button>
        <nav className={menuAbierto ? 'abierto' : ''} onClick={alPulsarNav}>{nav}</nav>
        {acciones && <div className="acciones">{acciones}</div>}
        <div className="user">{user} <Button variant="link" onClick={onLogout}>Salir</Button></div>
      </header>
      <main>{children}</main>
    </>
  )
}
