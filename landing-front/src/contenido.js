// Textos de la landing. Son de ejemplo: reemplazar por los datos reales del hotel.
export const HOTEL = {
  nombre: 'Hotel',
  eslogan: 'Descansa como en casa',
  descripcion: 'Habitaciones cómodas, atención cercana y todo lo que necesitas para disfrutar tu estadía.',
}

export const SERVICIOS = [
  { titulo: 'Desayuno incluido', texto: 'Empieza el día con un desayuno variado, servido cada mañana.' },
  { titulo: 'Wi-Fi gratuito', texto: 'Conexión rápida en todas las habitaciones y zonas comunes.' },
  { titulo: 'Recepción 24 horas', texto: 'Siempre hay alguien para ayudarte, a cualquier hora.' },
  { titulo: 'Parqueadero', texto: 'Espacio para tu vehículo dentro del hotel.' },
]

export const CONTACTO = {
  direccion: 'Calle 00 # 00-00, Ciudad',
  telefono: '+57 000 000 0000',
  correo: 'reservas@hotel.example',
  horario: 'Recepción 24 horas',
}
// Detalle por tipo de habitación (textos de ejemplo; la clave es el tipo que devuelve la API)
export const DETALLE_TIPOS = {
  Sencilla: {
    descripcion: 'Ideal para viajes de trabajo o escapadas individuales: cómoda, silenciosa y bien equipada.',
    incluye: ['Cama sencilla', 'Baño privado', 'Wi-Fi gratuito', 'Escritorio de trabajo', 'Aire acondicionado'],
  },
  Doble: {
    descripcion: 'Espacio amplio para dos personas, con cama doble y todo lo necesario para una estadía tranquila.',
    incluye: ['Cama doble', 'Baño privado', 'Wi-Fi gratuito', 'TV por cable', 'Aire acondicionado'],
  },
  Familiar: {
    descripcion: 'Pensada para viajar en familia, con espacio extra y camas para todos.',
    incluye: ['Varias camas', 'Baño privado', 'Wi-Fi gratuito', 'TV por cable', 'Aire acondicionado'],
  },
  Suite: {
    descripcion: 'Nuestra opción más completa: más espacio, mejores vistas y comodidades adicionales.',
    incluye: ['Cama king', 'Sala de estar', 'Baño con tina', 'Wi-Fi gratuito', 'Minibar', 'Aire acondicionado'],
  },
}

// Para tipos nuevos que todavía no tengan texto propio
export const DETALLE_GENERICO = {
  descripcion: 'Habitación cómoda y bien equipada para tu estadía.',
  incluye: ['Baño privado', 'Wi-Fi gratuito', 'Aire acondicionado'],
}