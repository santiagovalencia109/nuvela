import { createApp,ref,computed,onMounted,onUnmounted,nextTick } from 'vue'
import { catalogo,leer,calcular,motivo,preparar,cuerpo,type Resumen,type Recibo,type Borrador } from './pedido.ts'
import './estilo.css'
import { crearSimulador } from './simulador.ts'

const asesora=import.meta.env.VITE_ASESORA || 'ASE-1043'
const sim=import.meta.env.DEV && new URLSearchParams(location.search).get('simular')==='1' ? crearSimulador() : null
const llave=sim?'nuvela:simulador:borrador':'nuvela:C18-2026:'+asesora
const almacen=()=>sim?sessionStorage:localStorage
const solicitar=sim?sim.solicitar:window.fetch.bind(window)
const hora=()=>sim?Date.parse('2026-12-15T12:00:00-05:00'):Date.now()
const headers={'X-Asesora-Id':asesora}
const formato=new Intl.NumberFormat('es-CO',{style:'currency',currency:'COP',maximumFractionDigits:0})
const fechas=new Intl.DateTimeFormat('es-CO',{timeZone:'America/Bogota',day:'numeric',month:'short',hour:'numeric',minute:'2-digit'})

createApp({
  setup(){
    const resumen=ref<Resumen>(), recibo=ref<Recibo>(), borrador=ref<Borrador>(leer(null))
    const error=ref(''), aviso=ref(''), falloGet=ref(''), ocupado=ref(false), cargando=ref(false)
    const bloqueo=ref(false), buscar=ref(''), filtro=ref(false), ahora=ref(Date.now())
    const totales=computed(()=>calcular(borrador.value.lineas,resumen.value?.acumuladoCampana??0))
    const impedimento=computed(()=>resumen.value?motivo(borrador.value,resumen.value,ahora.value):'Necesitamos consultar tu campaña para enviar.')
    const fijo=computed(()=>!!borrador.value.clave || ocupado.value || bloqueo.value)
    const normal=(s:string)=>s.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLowerCase()
    const productos=computed(()=>catalogo.filter(p=>(!filtro.value || p.oferta) &&
      normal(p.nombre+' '+p.id).includes(normal(buscar.value.trim()))))
    const producto=(id:string)=>catalogo.find(p=>p.id===id)!
    const cantidad=(id:string)=>borrador.value.lineas.find(l=>l.producto===id)?.cantidad??0
    let ultima:string|null=null
    function recuperar(){
      try {
        ultima=almacen().getItem(llave)
        borrador.value=leer(ultima)
        aviso.value=ultima?'Recuperamos tu pedido en este dispositivo.':''
      } catch {
        bloqueo.value=true
        error.value='No pudimos recuperar tu borrador. Comprueba el almacenamiento del navegador antes de enviar.'
      }
    }
    function guardar(b:Borrador){
      try {
        if(almacen().getItem(llave)!==ultima) {
          recuperar()
          error.value='El pedido cambió en otra pestaña. Revísalo antes de continuar.'
          return false
        }
        const texto=b.lineas.length?JSON.stringify(b):null
        if(texto) almacen().setItem(llave,texto)
        else almacen().removeItem(llave)
        ultima=texto
        borrador.value=b
        return true
      } catch {
        error.value='No se pudo guardar el pedido. Habilita el almacenamiento local y vuelve a intentar.'
        return false
      }
    }
    function cambiar(id:string,n:number,desdePedido=false){
      if(fijo.value || !Number.isInteger(n) || n<0 || n>12) return
      const anterior=cantidad(id)
      const lineas=borrador.value.lineas.filter(l=>l.producto!==id)
      if(n) lineas.push({producto:id,cantidad:n})
      lineas.sort((a,b)=>a.producto.localeCompare(b.producto))
      if(guardar({...borrador.value,lineas})) {
        recibo.value=undefined
        error.value=''
        aviso.value=n?producto(id).nombre+' × '+n:'Quitaste '+producto(id).nombre
        nextTick(()=>{
          if(desdePedido) {
            (document.querySelector<HTMLElement>('.lineas button') ?? document.querySelector<HTMLElement>('.bolsa'))?.focus()
          } else if(!anterior || !n || n===12) {
            const grupo=document.getElementById(id+'-acciones')
            grupo?.querySelector<HTMLButtonElement>(n===1?'button:last-child':'button')?.focus({preventScroll:true})
          }
        })
      }
    }
    async function cargar(){
      if(cargando.value)return
      cargando.value=true
      falloGet.value=''
      try {
        const r=await solicitar('/api/v1/asesoras/'+encodeURIComponent(asesora)+'/campana-vigente',
          {headers,cache:'no-store',signal:AbortSignal.timeout(10000)})
        if(!r.ok) throw Error()
        resumen.value=await r.json()
        ahora.value=hora()
      } catch { falloGet.value='No pudimos actualizar la campaña. Revisa tu conexión.' }
      finally { cargando.value=false }
    }
    async function enviar(){
      ahora.value=hora()
      if(ocupado.value || bloqueo.value || impedimento.value || cargando.value)return
      const pendiente=preparar(borrador.value)
      if(!guardar(pendiente))return
      ocupado.value=true
      aviso.value=error.value=''
      try{
        const r=await solicitar('/api/v1/pedidos',{method:'POST',cache:'no-store',
          headers:{...headers,'Content-Type':'application/json','Idempotency-Key':pendiente.clave},
          body:cuerpo(pendiente),signal:AbortSignal.timeout(10000)})
        const data=await r.json()
        if(r.status===201 && data.id){
          recibo.value=data
          guardar(leer(null))
          await cargar()
        } else if([400,403,409,422].includes(r.status) && data.mensaje){
          error.value=data.mensaje
          if(r.status!==409) guardar({...pendiente,clave:null})
          else bloqueo.value=true
          await cargar()
        } else throw Error()
      } catch {
        error.value='No sabemos si llegó tu pedido. Reintenta para confirmar sin duplicarlo.'
      } finally {
        ocupado.value=false
        await nextTick()
        document.getElementById(recibo.value?'recibo':'error')?.focus()
      }
    }
    function sincronizar(e:StorageEvent){
      if(e.key===llave && !ocupado.value){ recuperar(); void cargar() }
    }
    onMounted(()=>{ recuperar(); void cargar(); window.addEventListener('storage',sincronizar) })
    onUnmounted(()=>window.removeEventListener('storage',sincronizar))
    return {desarrollo:import.meta.env.DEV,sim,asesora,resumen,recibo,borrador,error,aviso,falloGet,ocupado,cargando,bloqueo,buscar,filtro,totales,
      impedimento,fijo,productos,producto,cantidad,cambiar,cargar,enviar,
      pesos:(n:number)=>formato.format(n),fecha:(d:string)=>fechas.format(new Date(d))}
  }
}).mount('#app')
