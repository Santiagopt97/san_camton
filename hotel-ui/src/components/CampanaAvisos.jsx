import { useState } from 'react'
import { textoAviso, useAvisos } from '../avisos.js'

// Campana con los avisos en tiempo real. `crear` solo se cambia en las pruebas.
export default function CampanaAvisos({ url, crear }) {
  const { avisos, sinLeer, marcarLeidos } = useAvisos(url, crear ? { crear } : undefined)
  const [abierta, setAbierta] = useState(false)

  const alternar = () => {
    if (!abierta) marcarLeidos()
    setAbierta(!abierta)
  }

  return (
    <div className="campana">
      <button type="button" className="campana-boton" aria-label="Avisos" aria-expanded={abierta} onClick={alternar}>
        <span aria-hidden="true">🔔</span>
        {sinLeer > 0 && <span className="campana-contador" data-testid="contador-avisos">{sinLeer}</span>}
      </button>
      {abierta && (
        <ul className="campana-lista" role="list">
          {avisos.length === 0 && <li className="vacio">Sin avisos</li>}
          {avisos.map((a, i) => <li key={`${a.fecha ?? i}-${i}`}>{textoAviso(a)}</li>)}
        </ul>
      )}
    </div>
  )
}
