# Cierre de C17-2026 · Zona Norte

**Recomendación a la gerente de zona.** Antes de ampliar la base de datos, eliminaría las consultas automáticas cada 15 segundos, revisaría el acceso a pedidos por asesora y corregiría el reintento. Una base más potente podría reducir la espera, pero seguiría aceptando como nuevo un pedido reenviado con otra clave.

## Qué pasó al pulsar Enviar

El 27 de noviembre de 2026, el cliente dejó de esperar una respuesta que el servidor todavía estaba procesando. La siguiente secuencia corresponde a ASE-2871. Las horas de la tabla son de Colombia, cinco horas menos que los registros UTC del piloto de la sección 4.1.

| Hora local | Hecho | Consecuencia |
|---|---|---|
| 15:06:40 | La API recibe seis líneas con clave abreviada `7c1e40d2`. | Comienza el primer intento. |
| 15:06:49 | El servidor registra 9,4 s de espera por una conexión. | Ya consumió casi todo el margen de 10 s del navegador. |
| 15:06:50 | El cliente muestra «No pudimos enviar tu pedido». | Presenta como fallo definitivo un resultado todavía desconocido. |
| 15:06:51 | La API responde 201 para PED-61877 tras 10,6 s. | La espera por conexión explica aproximadamente el 89 % de esa duración. |
| 15:06:58 | La asesora reintenta con `a90f13b7`. | El servidor recibe una identidad de operación distinta. |
| 15:07:02 | La API responde 201 para PED-61878. | Hay dos altas para la secuencia de envío y reintento. |

**Causa de la duplicación en el cliente.** Se generó una clave por intento de red en vez de conservar una por pedido. Una restricción única sobre la clave acepta ambas solicitudes porque sus claves son distintas. Tampoco conviene deduplicar por contenido y cercanía temporal. Una asesora puede pedir dos veces los mismos productos legítimamente.

A las 17:00 se reportaron 214 sesiones con el mensaje de error en la última hora. Tras el cierre se encontraron 41 pares sospechosos con líneas iguales y claves distintas. Son poblaciones y periodos diferentes. Para conciliar, cruzaría los IDs con el evento de reintento, la facturación y el despacho. Confirmaría los casos ambiguos con la asesora antes de reversar cobros. En ASE-3150, por ejemplo, el primer intento terminó en 500 sin obtener conexión y solo consta un 201 posterior.

## Por qué se agotaron las conexiones

**Origen del tráfico en la interfaz.** La versión web 2.3.0 del día anterior introdujo una consulta cada 15 segundos. Con 6.300 sesiones abiertas, cuatro consultas por minuto por sesión producen 25.200 consultas por minuto, equivalentes a 420 GET/s en promedio. A las 15:30 se midieron 421 GET/s y 11 POST/s. El registro de ASE-1190 confirma cuatro lecturas en un minuto y actividad en segundo plano. La API seguía en la versión del 20 de noviembre.

**Costo de cada consulta en la capa de datos.** A las 15:04 se leyeron 196.880 filas para una asesora. A las 15:40 fueron 203.115 filas en 1.120 ms, del orden del total de la campaña. El plan de las 17:10 muestra un recorrido secuencial de pedidos filtrando por asesora y campaña. Esto demuestra que el plan no aprovechó una búsqueda selectiva. El registro no permite distinguir si faltaba el índice o si el optimizador lo descartó.

**Efecto en la API.** Las lecturas costosas retuvieron conexiones del mismo grupo de 100 que necesitaban las escrituras. Con 420 GET/s bastarían unos 238 ms de ocupación **media** por lectura para consumir las 100 conexiones, incluso sin contar escrituras. Es una estimación de capacidad, no una media observada. El p95 HTTP incluye espera y no sirve para calcular directamente esa ocupación.

| Hora local | GET/s y p95 | POST/s y p95 | Conexiones en uso | Solicitudes esperando |
|---|---|---|---|---|
| 09:00 | 31 · 48 ms | 2 · 95 ms | 9/100 | Sin dato |
| 15:00 | 352 · 210 ms | 9 · 1,9 s | 88/100 | Sin dato |
| 15:30 | 421 · 1,4 s | 11 · 9,8 s | 100/100 | 212 |
| 16:30 | 418 · 1,6 s | 12 · 9,9 s | 100/100 | 240 |
| 18:01 | 12 · 40 ms | 0 · sin muestra | 4/100 | Sin dato |

La cola ya tenía 37 solicitudes a las 15:04. A las 15:12 la base reportó CPU al 64 %, memoria al 41 % e IOPS al 38 %. Una muestra aislada no descarta otros picos. La espera registrada, la cola sostenida y la recuperación al caer el tráfico respaldan priorizar la reducción de lecturas. La pausa de recolección de memoria de 180 ms tampoco explica por sí sola esperas de varios segundos.

## Corrección y comprobación

1. **Reducir solicitudes.** En [main.ts](Cliente/main.ts) se consulta al abrir, actualizar manualmente, sincronizar un cambio entre pestañas o resolver un envío. Verificar en la pestaña de red que durante 60 segundos en reposo no se repitan los cuatro GET, tanto en primer plano como en segundo plano.
2. **Reducir lecturas por solicitud.** En [RepositorioSql.cs](Api/RepositorioSql.cs), revisar el plan real y las lecturas lógicas con y sin `IX_Historial` en una copia de prueba. El índice empieza por asesora, campaña y número. La consulta también necesita los pedidos registrados de otras campañas para el cupo. Comprobar que el trabajo crezca con el historial de la asesora y no con la tabla completa. El inicializador crea el índice en bases nuevas. En una base existente se requiere una migración revisada.
3. **Preservar la intención de compra.** [pedido.ts](Cliente/pedido.ts) conserva el UUID. La interfaz guarda las líneas antes del POST y bloquea cambios si el resultado es incierto. [Aplicacion.cs](Api/Aplicacion.cs) devuelve la respuesta original antes de reevaluar el cierre. SQL aplica unicidad por asesora y clave. Forzar una desconexión después de confirmar en SQL y antes de entregar el 201. Recargar y reintentar debe devolver el mismo ID, un solo registro y un solo consumo de cupo. Cambiar el cuerpo con la misma clave debe devolver 409.
4. **Verificar bajo carga.** Preparar 200.000 pedidos de campaña para 18.000 asesoras en una base aislada. Calentar la API y medir GET y POST con 100 solicitudes concurrentes, usando claves nuevas y cupo suficiente para altas reales. Registrar éxitos, errores, p95 por ruta, tiempo de adquisición de conexión, cola y lecturas. Exigir GET ≤ 250 ms y POST ≤ 600 ms en p95. Repetir con la mezcla del pico de 421 lecturas y 11 escrituras por segundo. Si persiste la saturación, medir el recurso limitante antes de ampliar el grupo de conexiones o la infraestructura.

**Evidencia disponible.** Las pruebas existentes cubren por separado la repetición en servidor y la pérdida de respuesta simulada en el navegador. En la [medición local](RENDIMIENTO.md) con 100 clientes, GET alcanzó 35,50 ms de p95 y POST 176,82 ms en fases separadas. Siguen pendientes la desconexión posterior a una confirmación real, la inspección del plan bajo carga y la mezcla del piloto. Las cifras del piloto describen el incidente original.
