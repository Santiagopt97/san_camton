import { useRef, useState } from 'react'
import {
  Alert, Button, Card, Carousel, Field, Input, Select, SIN_FOTO, Spinner,
  validar, requerido, entre, hoyLocal, documento, letras, email, telefono, maxLen,
} from 'hotel-ui'
import { buscarDisponibles, reservar } from './api.js'
import { cop, fechaLarga } from './formato.js'

const sumarDias = (iso, n) => {
  const d = new Date(`${iso}T00:00:00`)
  d.setDate(d.getDate() + n)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

const ESQUEMA_FECHAS = {
  entrada: [requerido('Indica la fecha de entrada'), (v) => (v < hoyLocal() ? 'No puede ser una fecha pasada' : null),
    (v) => (v > sumarDias(hoyLocal(), 365) ? 'Hasta un año de anticipación' : null)],
  salida: [
    requerido('Indica la fecha de salida'),
    (v, f) => (f.entrada && v <= f.entrada ? 'Debe ser posterior a la entrada' : null),
    (v, f) => (f.entrada && v > sumarDias(f.entrada, 30) ? 'La estadía máxima es de 30 noches' : null),
  ],
  huespedes: [requerido(), entre(1, 20, 'Entre 1 y 20 huéspedes')],
}

const ESQUEMA_HUESPED = {
  numeroDocumento: [requerido(), documento()],
  nombres: [requerido(), letras, maxLen(80)],
  apellidos: [requerido(), letras, maxLen(80)],
  email: [requerido(), email, maxLen(120)],
  telefono: [telefono],
  notas: [maxLen(500)],
}

const PASOS = ['Fechas', 'Habitación', 'Tus datos', 'Listo']
const HUESPED_VACIO = { tipoDocumento: 'CC', numeroDocumento: '', nombres: '', apellidos: '', email: '', telefono: '', notas: '' }

// Reserva sin cuenta: busca disponibilidad, elige habitación, deja sus datos y recibe el comprobante.
// `preferencia` = { tipo } cuando se llega desde la ficha de un tipo de habitación.
export default function Reservar({ preferencia }) {
  const [paso, setPaso] = useState(0)
  const [fechas, setFechas] = useState({ entrada: '', salida: '', huespedes: 1 })
  const [libres, setLibres] = useState([])
  const [elegida, setElegida] = useState(null)
  const [huesped, setHuesped] = useState(HUESPED_VACIO)
  const [comprobante, setComprobante] = useState(null)
  const [cargando, setCargando] = useState(false)
  const [error, setError] = useState('')
  const [intento, setIntento] = useState({ fechas: false, huesped: false })
  const titulo = useRef(null)

  // Al cambiar de paso, el foco va al título (lectores de pantalla y móviles: se ve dónde se está)
  const irA = (n) => { setPaso(n); setError(''); requestAnimationFrame(() => titulo.current?.focus()) }

  const errFechas = intento.fechas ? validar(fechas, ESQUEMA_FECHAS) : {}
  const errHuesped = intento.huesped ? validar(huesped, ESQUEMA_HUESPED) : {}
  const setF = (k) => (e) => setFechas({ ...fechas, [k]: e.target.value })
  const setH = (k) => (e) => setHuesped({ ...huesped, [k]: e.target.value })

  const buscar = async (e) => {
    e.preventDefault()
    setIntento((i) => ({ ...i, fechas: true }))
    if (Object.keys(validar(fechas, ESQUEMA_FECHAS)).length) return
    setCargando(true); setError('')
    try {
      const lista = await buscarDisponibles({ ...fechas, huespedes: Number(fechas.huespedes) })
      // El tipo que se estaba mirando aparece primero
      const tipo = preferencia?.tipo
      setLibres(tipo ? [...lista].sort((a, b) => (b.tipo === tipo) - (a.tipo === tipo)) : lista)
      irA(1)
    } catch (err) { setError(err.message) } finally { setCargando(false) }
  }

  const elegir = (h) => { setElegida(h); irA(2) }

  const confirmar = async (e) => {
    e.preventDefault()
    setIntento((i) => ({ ...i, huesped: true }))
    if (Object.keys(validar(huesped, ESQUEMA_HUESPED)).length) return
    setCargando(true); setError('')
    try {
      const r = await reservar({
        habitacionId: elegida.id, fechaEntrada: fechas.entrada, fechaSalida: fechas.salida,
        huespedes: Number(fechas.huespedes), ...huesped,
        email: huesped.email.trim(), telefono: huesped.telefono.trim() || null, notas: huesped.notas.trim() || null,
      })
      setComprobante(r)
      irA(3)
    } catch (err) { setError(err.message) } finally { setCargando(false) }
  }

  const otraReserva = () => {
    setFechas({ entrada: '', salida: '', huespedes: 1 }); setLibres([]); setElegida(null)
    setHuesped(HUESPED_VACIO); setComprobante(null); setIntento({ fechas: false, huesped: false }); irA(0)
  }

  return (
    <section id="reservar" className="ln-seccion ln-reservar" aria-labelledby="titulo-reservar">
      <h2 id="titulo-reservar">Reserva tu estadía</h2>
      <p className="ln-subtitulo">Sin crear cuenta: elige tus fechas, tu habitación y listo.</p>

      <ol className="ln-pasos" aria-label="Pasos de la reserva">
        {PASOS.map((p, i) => (
          <li key={p} className={i === paso ? 'actual' : i < paso ? 'hecho' : ''} aria-current={i === paso ? 'step' : undefined}>
            <span className="ln-paso-num">{i < paso ? '✓' : i + 1}</span><span className="ln-paso-txt">{p}</span>
          </li>
        ))}
      </ol>

      <Card className="ln-reserva-panel">
        <h3 ref={titulo} tabIndex={-1} className="sr-only">Paso {paso + 1}: {PASOS[paso]}</h3>
        <Alert>{error}</Alert>

        {paso === 0 && (
          <form className="ln-form-fechas" onSubmit={buscar} noValidate>
            <Field label="Entrada" error={errFechas.entrada}>
              <Input type="date" min={hoyLocal()} value={fechas.entrada} onChange={setF('entrada')} required />
            </Field>
            <Field label="Salida" error={errFechas.salida}>
              <Input type="date" min={fechas.entrada ? sumarDias(fechas.entrada, 1) : hoyLocal()} value={fechas.salida} onChange={setF('salida')} required />
            </Field>
            <Field label="Huéspedes" error={errFechas.huespedes}>
              <Input type="number" inputMode="numeric" min="1" max="20" value={fechas.huespedes} onChange={setF('huespedes')} required />
            </Field>
            <Button disabled={cargando}>{cargando ? 'Buscando…' : 'Ver disponibilidad'}</Button>
          </form>
        )}

        {paso === 1 && (
          <>
            <Resumen fechas={fechas} onCambiar={() => irA(0)} />
            {libres.length === 0
              ? <p className="ln-vacio">No hay habitaciones disponibles para esas fechas. Prueba con otras.</p>
              : (
                <div className="ln-disponibles">
                  {libres.map((h) => (
                    <article key={h.id} className={`ln-disponible ${h.tipo === preferencia?.tipo ? 'preferida' : ''}`}>
                      <Carousel images={h.imagenes} alt={`Habitación ${h.tipo}`} fallback={SIN_FOTO} />
                      <div className="ln-disponible-info">
                        <h4>{h.tipo} <small>· N.º {h.numero}</small></h4>
                        <p>Hasta {h.capacidad} {h.capacidad === 1 ? 'persona' : 'personas'} · {cop(h.precioNoche)} / noche</p>
                        <p className="ln-total">{h.noches} {h.noches === 1 ? 'noche' : 'noches'}: <strong>{cop(h.total)}</strong></p>
                        <Button type="button" onClick={() => elegir(h)}>Elegir</Button>
                      </div>
                    </article>
                  ))}
                </div>
              )}
          </>
        )}

        {paso === 2 && elegida && (
          <form onSubmit={confirmar} noValidate>
            <Resumen fechas={fechas} habitacion={elegida} onCambiar={() => irA(1)} textoCambiar="Cambiar habitación" />
            <div className="grid">
              <Field label="Tipo de documento">
                <Select value={huesped.tipoDocumento} onChange={setH('tipoDocumento')}
                  options={[{ value: 'CC', label: 'Cédula de ciudadanía' }, { value: 'CE', label: 'Cédula de extranjería' },
                    { value: 'TI', label: 'Tarjeta de identidad' }, { value: 'PA', label: 'Pasaporte' }]} />
              </Field>
              <Field label="Número de documento" error={errHuesped.numeroDocumento}>
                <Input value={huesped.numeroDocumento} onChange={setH('numeroDocumento')} autoComplete="off"
                  inputMode={huesped.tipoDocumento === 'PA' ? 'text' : 'numeric'} />
              </Field>
              <Field label="Nombres" error={errHuesped.nombres}><Input value={huesped.nombres} onChange={setH('nombres')} autoComplete="given-name" /></Field>
              <Field label="Apellidos" error={errHuesped.apellidos}><Input value={huesped.apellidos} onChange={setH('apellidos')} autoComplete="family-name" /></Field>
              <Field label="Correo" error={errHuesped.email}><Input type="email" inputMode="email" value={huesped.email} onChange={setH('email')} autoComplete="email" /></Field>
              <Field label="Teléfono (opcional)" error={errHuesped.telefono}><Input type="tel" inputMode="tel" value={huesped.telefono} onChange={setH('telefono')} autoComplete="tel" /></Field>
              <Field label="Comentarios (opcional)" full error={errHuesped.notas}><Input maxLength={500} value={huesped.notas} onChange={setH('notas')} placeholder="Hora de llegada, peticiones especiales…" /></Field>
            </div>
            <div className="ln-form-acciones">
              <Button type="button" variant="ghost" onClick={() => irA(1)}>Atrás</Button>
              <Button disabled={cargando}>{cargando ? 'Reservando…' : `Confirmar reserva · ${cop(elegida.total)}`}</Button>
            </div>
          </form>
        )}

        {paso === 3 && comprobante && (
          <div className="ln-comprobante" role="status">
            <p className="ln-ok" aria-hidden="true">✓</p>
            <h4>¡Reserva confirmada!</h4>
            <p>Guarda tu código de reserva; recepción lo pedirá al llegar.</p>
            <p className="ln-codigo">{comprobante.codigo.slice(0, 8).toUpperCase()}</p>
            <dl>
              <dt>Habitación</dt><dd>{comprobante.tipo} · N.º {comprobante.habitacion}</dd>
              <dt>Entrada</dt><dd>{fechaLarga(comprobante.fechaEntrada)}</dd>
              <dt>Salida</dt><dd>{fechaLarga(comprobante.fechaSalida)}</dd>
              <dt>Huéspedes</dt><dd>{comprobante.huespedes}</dd>
              <dt>Total ({comprobante.noches} {comprobante.noches === 1 ? 'noche' : 'noches'})</dt><dd><strong>{cop(comprobante.total)}</strong></dd>
            </dl>
            <Button type="button" variant="ghost" onClick={otraReserva}>Hacer otra reserva</Button>
          </div>
        )}
        {cargando && <Spinner />}
      </Card>
    </section>
  )
}

function Resumen({ fechas, habitacion, onCambiar, textoCambiar = 'Cambiar fechas' }) {
  return (
    <div className="ln-resumen">
      <span>{fechaLarga(fechas.entrada)} → {fechaLarga(fechas.salida)} · {fechas.huespedes} {Number(fechas.huespedes) === 1 ? 'huésped' : 'huéspedes'}</span>
      {habitacion && <span>{habitacion.tipo} N.º {habitacion.numero} · <strong>{cop(habitacion.total)}</strong></span>}
      <button type="button" className="link" onClick={onCambiar}>{textoCambiar}</button>
    </div>
  )
}
