import test from 'node:test'
import assert from 'node:assert/strict'
import {calcular, valido, motivo, preparar, cuerpo, leer, campana} from './pedido.ts'
const linea=(producto,cantidad=1)=>({producto,cantidad})
const pedido={campana,lineas:[linea('P-2034'),linea('P-1188')],clave:null}
const resumen={campana,estado:'ACTIVA',cierre:'2026-12-18T18:00:00-05:00',pedidos:[],acumuladoCampana:0,cupoDisponible:131850}
const cierre=Date.parse(resumen.cierre)
test('Aceptación y cupo exacto',()=>{
  assert.deepEqual(calcular(pedido.lineas,0),{total:175800,pago:131850,unidades:2,tasa:25})
  assert.equal(motivo(pedido,resumen,cierre-1),'')
  assert.match(motivo(pedido,{...resumen,cupoDisponible:131849},cierre-1),/cupo/)
})
test('Las ofertas cuentan al mínimo y no al acumulado',()=>{
  const lineas=[linea('P-3105',2)]
  assert.deepEqual(calcular(lineas,399999),{total:179800,pago:119800,unidades:2,tasa:25})
  assert.equal(motivo({...pedido,lineas},resumen,0),'')
})
test('Límites de escala',()=>{
  for (const [base,tasa] of [[399999,25],[400000,30],[899999,30],[900000,35]])
    assert.equal(calcular([linea('P-1021')],base-32900).tasa,tasa)
})
test('Líneas válidas, únicas y enteras',()=>{
  for(const n of [1,12])assert.ok(valido([linea('P-1188',n)]))
  for(const n of [0,-1,13,1.2,'1'])assert.ok(!valido([linea('P-1188',n)]))
  for(const ls of [[],[linea('X')],Array(16).fill(linea('P-1021')),[...pedido.lineas,linea('P-1188')]])assert.ok(!valido(ls))
})
test('Cierre, suspensión y mínimo solo en primer pedido',()=>{
  assert.match(motivo(pedido,resumen,cierre),/cerró/)
  assert.match(motivo(pedido,{...resumen,estado:'SUSPENDIDA'},0),/suspendida/)
  const b={...pedido,lineas:[linea('P-1021')]}
  assert.match(motivo(b,resumen,0),/150/)
  assert.equal(motivo(b,{...resumen,pedidos:[{}]},0),'')
})
test('Recuperación exacta tras cierre y rechazo de borradores corruptos',()=>{
  const enviado=preparar(pedido)
  const recuperado=preparar(leer(JSON.stringify(enviado)))
  assert.equal(recuperado.clave,enviado.clave)
  assert.equal(cuerpo(recuperado),cuerpo(pedido))
  assert.equal(motivo(recuperado,resumen,cierre),'')
  assert.throws(()=>leer('{"lineas":[]}'))
  assert.throws(()=>leer('mal'))
})