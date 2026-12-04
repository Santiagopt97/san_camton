import { Button, Carousel, Modal, SIN_FOTO } from 'hotel-ui'
import { DETALLE_GENERICO, DETALLE_TIPOS } from './contenido.js'
import { cop } from './formato.js'

// Detalle de un tipo de habitación, estilo ficha de producto. «Reservar» lleva al formulario de la landing (sin login). `tipo` es un elemento de /api/publico/habitaciones; null = cerrado.
export default function DetalleHabitacion({ tipo, onClose, onReservar }) {
    const d = tipo ? (DETALLE_TIPOS[tipo.tipo] ?? DETALLE_GENERICO) : null
    return (
        <Modal
            open={!!tipo}
            title={tipo ? `Habitación ${tipo.tipo}` : ''}
            onClose={onClose}
            actions={<>
                <Button type="button" variant="ghost" onClick={onClose}>Cerrar</Button>
                <Button type="button" onClick={() => onReservar?.(tipo)}>Reservar</Button>
            </>}
        >
            {tipo && (
                <div className="ln-detalle">
                    <Carousel images={tipo.imagenes} alt={`Habitación ${tipo.tipo}`} fallback={SIN_FOTO} aspectRatio="4 / 3" />
                    <div className="ln-detalle-info">
                        <p className="ln-precio-grande">Desde <strong>{cop(tipo.precioDesde)}</strong> / noche</p>
                        <p>Hasta {tipo.capacidad} {tipo.capacidad === 1 ? 'persona' : 'personas'}</p>
                        <p>{d.descripcion}</p>
                        <h4>Incluye</h4>
                        <ul>{d.incluye.map((x) => <li key={x}>{x}</li>)}</ul>
                    </div>
                </div>
            )}
        </Modal>
    )
}