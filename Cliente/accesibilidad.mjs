import { chromium, firefox } from 'playwright-core'
import { readFile } from 'node:fs/promises'
import { createRequire } from 'node:module'
import assert from 'node:assert/strict'
import path from 'node:path'
const axe=createRequire(import.meta.url).resolve('axe-core/axe.min.js')
const canal=process.argv[2]||'chrome'
const browser=canal==='firefox'?await firefox.launch():await chromium.launch({channel:canal})
const base='http://127.0.0.1:5173'
const resumen={asesora:'ASE-1043',nombre:'Luz Marina Ocampo',documentoEnmascarado:'••••2880',zona:'NORTE',estado:'ACTIVA',campana:'C18-2026',cierre:'2026-12-18T18:00:00-05:00',cupoDisponible:742300,acumuladoCampana:292700,gananciaActual:25,pedidos:[{id:'PED-50001',fecha:'2026-12-12T10:20:00-05:00',valorCatalogo:382600,ganancia:25,valorAPagar:279425}]}
const errores=[]
try{
 const page=await browser.newPage({viewport:{width:360,height:800}})
 page.setDefaultTimeout(4000)
 page.on('pageerror',e=>errores.push(e.message))
 await page.clock.setFixedTime(new Date('2026-12-15T17:00:00Z'))
 const envios=[]
 await page.route('**/*',async route=>{
   const req=route.request(), url=new URL(req.url())
   if(url.origin!==base)return route.abort()
   if(url.pathname.startsWith('/api/v1/asesoras/'))return route.fulfill({json:resumen})
   if(url.pathname==='/api/v1/pedidos'){
     envios.push([req.headers()['idempotency-key'],req.postData()])
     if(envios.length===1)return route.abort()
     return route.fulfill({status:201,json:{id:'PED-50003',valorCatalogo:129900,ganancia:30,valorAPagar:90930,cupoDisponible:651370}})
   }
   const file=url.pathname==='/'?'index.html':url.pathname.slice(1)
   if(!/^(index\.html|assets\/[\w.-]+)$/.test(file))return route.abort()
   return route.fulfill({path:path.resolve('dist',file)})
 })
 async function revisar(nombre){
   await page.addScriptTag({content:await readFile(axe,'utf8')})
   const fallos=await page.evaluate(async()=> (await window.axe.run(document,{runOnly:{type:'tag',values:['wcag2a','wcag2aa','wcag21a','wcag21aa','wcag22aa']}})).violations.map(v=>[v.id,v.nodes.map(n=>n.target)]))
   console.log(canal,nombre,JSON.stringify(fallos))
   errores.push(...fallos)
   assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth))
 }
 await page.goto(base)
 await page.getByText('Hola, Luz').waitFor()
 await revisar('360px')
 await page.getByRole('button',{name:'Ofertas'}).click()
 assert.equal(await page.locator('.lista li').count(),2)
 await page.getByRole('button',{name:'Ofertas'}).click()
 await page.context().setOffline(true)
 assert.equal(await page.evaluate(()=>navigator.onLine),false)
 await page.getByRole('searchbox').fill('femenino')
 await page.getByRole('button',{name:/Agregar Perfume femenino/}).press('Enter')
 assert.match(await page.evaluate(()=>document.activeElement.getAttribute('aria-label')), /Sumar una unidad/)
 assert.equal(await page.locator('.lineas li').count(),1)
 await page.context().setOffline(false)
 await page.reload()
 await page.locator('.lineas li').waitFor()
 assert.match(await page.locator('.lineas li').innerText(),/Perfume femenino/)
 await page.getByRole('button',{name:'Enviar pedido'}).click()
 await page.getByRole('alert').waitFor()
 const guardado=await page.evaluate(()=>JSON.parse(localStorage.getItem(localStorage.key(0))))
 assert.deepEqual(Object.keys(guardado).sort(),['campana','clave','lineas'])
 await revisar('fallo de red')
 await page.reload()
 await page.getByRole('button',{name:'Reintentar envío'}).click()
 await page.getByText('Pedido confirmado').waitFor()
 assert.equal(envios.length,2)
 assert.ok(envios[0][0])
 assert.deepEqual(envios[0],envios[1])
 assert.equal(await page.evaluate(()=>localStorage.length),0)
 await page.setViewportSize({width:1280,height:950})
 await revisar('confirmación 1280px')
 assert.deepEqual(errores,[])
} finally {await browser.close()}