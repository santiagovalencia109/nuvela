export type Linea = { producto: string, cantidad: number }
export type Borrador = { campana: string, lineas: Linea[], clave: string | null }
export type Resumen = {
  nombre: string, documentoEnmascarado: string, zona: string, estado: string,
  campana: string, cierre: string, cupoDisponible: number, gananciaActual: number,
  acumuladoCampana: number, pedidos: {id:string, fecha:string, valorCatalogo:number, valorAPagar:number, ganancia:number}[]
}
export type Recibo = {id:string, valorAPagar:number, ganancia:number, cupoDisponible:number, valorCatalogo:number}
export const campana = 'C18-2026'
export const catalogo = [
  {id:'P-1021', nombre:'Labial mate larga duración', precio:32900, oferta:0, color:'#aa3355'},
  {id:'P-1188', nombre:'Crema corporal 400 ml', precio:45900, oferta:0, color:'#688679'},
  {id:'P-2034', nombre:'Perfume femenino 50 ml', precio:129900, oferta:0, color:'#c06472'},
  {id:'P-2077', nombre:'Perfume masculino 100 ml', precio:154900, oferta:0, color:'#405570'},
  {id:'P-3105', nombre:'Kit de cuidado facial', precio:89900, oferta:59900, color:'#9c7046'},
  {id:'P-3310', nombre:'Desodorante roll-on x2', precio:21900, oferta:0, color:'#5a8196'},
  {id:'P-4002', nombre:'Juego de recipientes herméticos', precio:74900, oferta:0, color:'#387873'},
  {id:'P-4150', nombre:'Set de toallas', precio:99900, oferta:69900, color:'#946486'}
]
export function valido(lineas: Linea[]) {
  return Array.isArray(lineas) && lineas.length>0 && lineas.length<=15 &&
    lineas.every(l=>catalogo.some(p=>p.id===l?.producto) && Number.isInteger(l.cantidad) &&
      l.cantidad>=1 && l.cantidad<=12) && new Set(lineas.map(l=>l.producto)).size===lineas.length
}
export function calcular(lineas: Linea[], previo:number) {
  let total=0, base=0, ofertas=0, unidades=0
  for(const l of lineas) {
    const p=catalogo.find(p=>p.id===l.producto)!
    unidades+=l.cantidad
    total+=p.precio*l.cantidad
    if(p.oferta) ofertas+=p.oferta*l.cantidad
    else base+=p.precio*l.cantidad
  }
  const tasa=previo+base>=900000 ? 35 : previo+base>=400000 ? 30 : 25
  return {total,unidades,tasa,pago:base*(100-tasa)/100+ofertas}
}
export function motivo(b:Borrador, r:Resumen, ahora:number) {
  if(b.clave) return '' // La respuesta original se recupera incluso después del cierre.
  if(r.estado==='SUSPENDIDA') return 'Tu cuenta está suspendida. Contacta a tu gerente de zona.'
  if(r.campana!==b.campana || ahora>=Date.parse(r.cierre)) return 'Esta campaña ya cerró en tu zona.'
  if(!b.lineas.length) return 'Agrega un producto para empezar.'
  if(!valido(b.lineas)) return 'Revisa los productos y las cantidades de 1 a 12.'
  const t=calcular(b.lineas,r.acumuladoCampana)
  if(!r.pedidos.length && t.total<150000) return 'El primer pedido debe sumar $150.000 a precio de catálogo.'
  if(t.pago>r.cupoDisponible) return 'El pedido supera tu cupo. Reduce las cantidades.'
  return ''
}

export function leer(texto:string|null):Borrador {
  if(!texto) return {campana,lineas:[],clave:null}
  const b=JSON.parse(texto)
  if(b?.campana!==campana || !valido(b.lineas) ||
    !(b.clave===null || (typeof b.clave==='string' && /^[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(b.clave))))
    throw Error('Borrador inválido')
  return {campana,lineas:b.lineas.map(({producto,cantidad}:Linea)=>({producto,cantidad})),clave:b.clave}
}

export function preparar(b:Borrador) {
  if(!valido(b.lineas)) throw Error('Pedido inválido')
  return {...b,clave:b.clave ?? crypto.randomUUID()}
}
export function cuerpo(b:Borrador) {
  return JSON.stringify({campana:b.campana,lineas:b.lineas})
}