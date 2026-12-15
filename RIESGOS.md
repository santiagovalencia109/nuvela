# Riesgos del registro de pedidos

La probabilidad estima la exposición en el próximo cierre antes de aplicar o verificar los controles. Alta indica un patrón observado o repetible en el piloto, media requiere una condición plausible y baja requiere una combinación excepcional. El impacto es alto si afecta cobros, privacidad o disponibilidad general y medio si permite recuperación individual.

| Riesgo | Probabilidad | Impacto | Mitigación y prueba de aceptación |
|---|---|---|---|
| Una respuesta perdida provoca dos pedidos | Alta | Alto | Guardar UUID y líneas antes de transmitir. Cortar la respuesta después del commit y reintentar tras recargar. Exigir mismo ID, una fila y un solo descuento de cupo. |
| El refresco periódico agota las conexiones | Alta | Alto | Mantener la actualización por eventos. Observar dos minutos en reposo con pestañas visibles y ocultas. Debe haber cero consultas periódicas tras la carga inicial. |
| La lectura recorre toda la campaña | Alta | Alto | Verificar el índice en la base desplegada y comparar planes y lecturas con 200.000 pedidos. A 100 solicitudes concurrentes exigir p95 GET ≤ 250 ms y POST ≤ 600 ms, reportando también fallos. |
| Dos altas consumen el mismo cupo | Media | Alto | Bloquear la asesora antes de calcular con una transacción corta. Ejecutar dos altas que caben por separado. En ASE-2210 debe quedar una sola alta nueva y $77.065 disponibles. |
| Dos pestañas envían el mismo borrador con UUID distintos | Media | Alto | La comprobación local actual no es atómica. Coordinar la asignación de clave entre pestañas, por ejemplo con Web Locks, y releer el borrador dentro del bloqueo. Probar dos clics simultáneos y exigir una sola alta por intención. |
| Se suplanta la identidad por encabezado | Media | Alto | Antes de exponer la API, restringir el acceso directo y hacer que la pasarela descarte el encabezado del navegador y lo sustituya por la identidad autenticada. Intentar consultar y registrar para otra cuenta sin obtener datos ni crear filas. |
| Quedan datos personales o financieros en el dispositivo o los registros | Media | Alto | Conservar solo cuatro dígitos del documento y omitir celular. Revisar respuestas, almacenamiento, caché y logs después de éxito, error y recarga. El borrador no debe incluir nombre, documento, teléfono, cupo ni cartera. |
| La cuenta envía fuera de plazo por una diferencia horaria | Media | Alto | Decidir en el servidor con el cierre de la zona. Probar Norte justo antes y a las 23:00 UTC del 18 de diciembre. Centro sigue abierto hasta la misma hora UTC del día siguiente. Reintentar un pedido confirmado debe recuperar el recibo. |
| El catálogo del cliente y el cálculo del servidor divergen | Media | Alto | Comparar los ocho precios y ofertas en cada cambio de campaña. Validar los umbrales de $400.000 y $900.000 y comprobar que una oferta suma al mínimo sin aumentar la base de ganancia. |
| El almacenamiento local está bloqueado o se elimina | Media | Medio | Simular escritura fallida y verificar que se informe el problema sin enviar. Si se perdió una clave ya transmitida, revisar el historial antes de repetir la compra. El borrado externo impide garantizar recuperación local. |
| Una asesora no puede terminar el flujo en móvil | Media | Medio | Revisar a 360 px con teclado y lector de pantalla, incluyendo alerta, reintento y confirmación. Ejecutar axe-core en Chrome, Edge y Firefox. Verificar foco visible, orden lógico y ausencia de desplazamiento horizontal. |

## Prioridad antes del cierre

Primero verificaría la integridad de los cobros y el aislamiento entre cuentas. Después reproduciría el pico descrito en [INCIDENTE.md](INCIDENTE.md). La simulación local de la pasarela y la cuenta SQL de administración son exclusivas de desarrollo. En producción se requieren identidad validada y credenciales de ejecución independientes de las migraciones. Los resultados obtenidos y pendientes están en [DECISIONES.md](DECISIONES.md).
