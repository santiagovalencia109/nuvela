# Rendimiento local de Nuvela

Ejecución 2026-12-15 19:24:38 UTC · .NET 10.0.9 · SQL Server 16.00.4335 · 24 procesadores lógicos disponibles.

Base temporal verificada con 200.000 pedidos y 18.000 asesoras. El formato ASE-#### admite 10.000 códigos. Otras 8.000 cuentas SYN sirven de fondo. Cada fase recorre 2.000 cuentas ASE distintas con 100 clientes concurrentes en bucle cerrado, sin pausa. Se excluyeron 100 solicitudes de calentamiento por ruta y se retiraron las altas de calentamiento.

| Ruta | Muestras | Errores | Media ms | p95 ms | Meta ms | Solicitudes/s |
|---|---:|---:|---:|---:|---:|---:|
| GET | 2000 | 0 | 9.48 | 35.50 | 250 | 9757.1 |
| POST | 2000 | 0 | 105.91 | 176.82 | 600 | 929.9 |

Resultado conjunto **CUMPLE**. Pedidos finales 202000 de 202000 esperados.

HTTP local con Kestrel y SQL reales en la misma máquina. Reloj comercial fijo antes del cierre. Se mide hasta recibir el cuerpo completo. El p95 usa rango superior sobre todos los intentos, incluidos fallos. Cualquier error invalida la aprobación. El generador comparte proceso con la API. Esta medición separada por ruta no reproduce el tráfico mixto del piloto.