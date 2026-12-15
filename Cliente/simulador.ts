import { reactive } from 'vue'
import { calcular, catalogo, campana, type Linea, type Resumen } from './pedido.ts'

const prefijo='nuvela:simulador:'
type Alta={clave:string, cuerpo:string}
const opciones:Record<string,string>={
  normal:'Envío normal',
  sinRed:'Sin conexión',
  perdida:'Perder respuesta después de guardar',
  error:'Error 500 antes de guardar',
  demora:'Respuesta lenta (3 segundos)',
  cupo:'Cupo insuficiente',
  cerrada:'Campaña cerrada',
  suspendida:'Asesora suspendida'
}

export function crearSimulador(){
  const altas:Alta[]=JSON.parse(sessionStorage.getItem(prefijo+'altas')??'[]')
  const sim=reactive({
    opciones, caso:'normal', intentos:Number(sessionStorage.getItem(prefijo+'intentos')??0),
    registros:altas.length, ultima:sessionStorage.getItem(prefijo+'ultima')??'',
    reiniciar(){
      for(const k of ['altas','intentos','ultima','borrador']) sessionStorage.removeItem(prefijo+k)
      location.reload()
    },
    async solicitar(_url:string, init:RequestInit){
      const caso=sim.caso
      const post=init.method==='POST'
      const clave=new Headers(init.headers).get('Idempotency-Key')??''
      if(post){
        sim.intentos++
        sim.ultima=clave
        sessionStorage.setItem(prefijo+'intentos',String(sim.intentos))
        sessionStorage.setItem(prefijo+'ultima',clave)
      }
      if(caso==='sinRed')throw Error('Red simulada')
      if(post && caso==='demora') await new Promise(resolve=>setTimeout(resolve,3000))
      const r:Resumen={nombre:'Demo Nuvela',documentoEnmascarado:'••••0000',zona:'NORTE',
        estado:'ACTIVA',campana,cierre:'2026-12-18T18:00:00-05:00',cupoDisponible:900000,
        acumuladoCampana:0,gananciaActual:25,pedidos:[]}
      function registrar(texto:string){
        const lineas:Linea[]=JSON.parse(texto).lineas
        const t=calcular(lineas,r.acumuladoCampana)
        const p={id:'SIM-'+(r.pedidos.length+1),fecha:'2026-12-15T12:00:00-05:00',
          ganancia:t.tasa,valorCatalogo:t.total,valorAPagar:t.pago}
        r.pedidos.push(p)
        r.cupoDisponible-=t.pago
        r.gananciaActual=t.tasa
        for(const l of lineas) {
          const producto=catalogo.find(p=>p.id===l.producto)!
          if(!producto.oferta) r.acumuladoCampana+=producto.precio*l.cantidad
        }
        return Response.json({...p,estado:'REGISTRADO',acumuladoCampana:r.acumuladoCampana,cupoDisponible:r.cupoDisponible},{status:201})
      }
      for(const alta of altas){
        const respuesta=registrar(alta.cuerpo)
        if(post && alta.clave===clave) return alta.cuerpo===init.body ? respuesta :
          Response.json({mensaje:'Esta clave pertenece a otro pedido.'},{status:409})
      }
      if(!post)return Response.json(r)
      if(caso==='error')return Response.json({mensaje:'Error simulado'},{status:500})
      const rechazos:Record<string,string>={cupo:'El valor a pagar supera tu cupo disponible.',
        cerrada:'Esta campaña ya no recibe pedidos en tu zona.',suspendida:'Tu cuenta está suspendida.'}
      if(rechazos[caso])return Response.json({mensaje:rechazos[caso]},{status:422})
      const cuerpo=String(init.body)
      const respuesta=registrar(cuerpo)
      altas.push({clave,cuerpo})
      sessionStorage.setItem(prefijo+'altas',JSON.stringify(altas))
      sim.registros=altas.length
      if(caso==='perdida')throw Error('Respuesta perdida')
      return respuesta
    }
  })
  return sim
}
