# Registro de decisiones - DS-FS-20261215-xvlu

Inicio: 11:00 · Fin de la Parte 1: 12:47 (implementación) · Fin: 14:18

15 de diciembre de 2026, hora de Colombia (UTC−5).

| Etapa | Hora local | Hito |
|---|---|---|
| Parte 1 | 12:47 | Fin de la implementación de la API. |
| Parte 2 | 12:58–13:06 aprox. | Primera versión de la interfaz y pruebas iniciales. |
| Parte 3 | 13:46–13:47 | Se guardaron el análisis del incidente, la matriz de riesgos y la guía de extensión. |
| Ajustes posteriores | 14:07–14:15 | Se incorporaron el simulador, sus pruebas, el acceso desde la interfaz y el script de arranque. |
| Cierre | 14:18 | Fin registrado de la prueba. |

Los horarios de las partes 2 y 3 se reconstruyeron a partir de los archivos. Indican hitos de implementación y escritura. El análisis previo y las revisiones no tienen un registro separado de duración.

Abrí el enunciado a las 11:00. Dediqué buena parte del tiempo inicial a analizar las reglas de negocio y a decidir cómo manejar la persistencia, la concurrencia y los reintentos. La implementación de la Parte 1 me tomó aproximadamente 40 minutos. La primera ejecución completa de las pruebas con SQL Server fue posterior a las 12:47.

Durante la prueba hice una pausa de 30 minutos para almorzar. Desde la apertura hasta el cierre transcurrieron 3 h 18 min. Al descontar el almuerzo, el tiempo efectivo fue de 2 h 48 min. El enunciado fija 120 minutos desde la apertura.

## Supuestos

| # | Supuesto | Por qué lo asumí | Qué cambiaría si es falso |
|---|---|---|---|
| 1 | El cierre excluye el instante exacto indicado. | En ese instante la zona deja de recibir pedidos. | Cambiar la comparación y la prueba de frontera. |
| 2 | La pasarela valida la identidad y sustituye X-Asesora-Id. | El contrato atribuye ese encabezado a la pasarela. | Habría que validar la identidad antes de confiar en el encabezado. |

## Decisiones

### D-01 Un solo despliegue modular

- **Tema:** arquitectura
- **Contexto:** El cupo y el pedido deben confirmarse juntos.
- **Alternativas consideradas:** Separar crédito y pedidos permite desplegarlos por separado, pero complica revertir un fallo parcial. Un monolito modular comparte una transacción, aunque escala como unidad.
- **Decisión:** Elegí un monolito modular para confirmar los cambios en una transacción local.
- **Por qué:** La operación debe quedar completa o revertirse entera.
- **Consecuencias y trade-offs:** Los módulos se despliegan juntos. Mantendré límites explícitos entre responsabilidades.
- **Dónde se ve:** Arquitectura del README.

### D-02 Clean Architecture

- **Tema:** diseño
- **Contexto:** La ganancia debe poder probarse sin servidor ni base de datos.
- **Alternativas consideradas:** Un servicio con SQL y cálculo juntos requiere menos archivos, pero dificulta las pruebas aisladas. Separar el dominio añade estructura y permite probar las reglas en memoria.
- **Decisión:** Separar API, aplicación, dominio e infraestructura. El dominio calcula la ganancia y desconoce HTTP y SQL.
- **Por qué:** Las reglas de escala tienen límites precisos que se pueden verificar sin infraestructura.
- **Consecuencias y trade-offs:** Habrá más archivos. La futura anulación podrá reutilizar las reglas pertinentes.
- **Dónde se ve:** Api/Dominio.cs y Api/Aplicacion.cs.

### D-03 Motor relacional

- **Tema:** stack
- **Contexto:** Dos pedidos de la misma asesora pueden llegar al mismo tiempo.
- **Alternativas consideradas:** SQLite facilita el arranque, pero limita las escrituras concurrentes. SQL Server Express permite coordinar escrituras por clave y exige levantar un contenedor.
- **Decisión:** Usar SQL Server 2022 Express en Docker por el control de concurrencia y la experiencia con el motor.
- **Por qué:** El registro debe soportar pedidos simultáneos de distintas asesoras.
- **Consecuencias y trade-offs:** Se requiere Docker. Falta medir el rendimiento de Express bajo carga.
- **Dónde se ve:** compose.yaml.

### D-04 Dapper y SQL parametrizado

- **Tema:** datos
- **Contexto:** El contrato requiere dos operaciones con consultas conocidas.
- **Alternativas consideradas:** EF Core facilita migraciones y relaciones, con configuración adicional. Dapper mapea resultados y deja el SQL explícito, pero exige mantener el esquema por separado.
- **Decisión:** Elegí Dapper por experiencia previa y control directo de consultas y transacciones.
- **Por qué:** Con dos entidades, el trabajo de mapeo manual que ahorra Dapper cubre lo necesario.
- **Consecuencias y trade-offs:** Mantendré scripts de esquema y pruebas de integración para detectar errores SQL.
- **Dónde se ve:** Api/RepositorioSql.cs.

### D-05 Consultas desde C#

- **Tema:** datos
- **Contexto:** El registro combina varias lecturas y una escritura.
- **Alternativas consideradas:** Los procedimientos almacenados pueden agrupar operaciones en un viaje, pero requieren desplegar cambios en la base. SQL en C# se versiona con la API, aunque puede implicar más viajes.
- **Decisión:** Mantener las consultas parametrizadas en infraestructura y los cálculos en dominio para poder revisarlos junto al código.
- **Por qué:** El alcance permite mantener el SQL cerca del caso de uso.
- **Consecuencias y trade-offs:** Mediré la duración de la transacción. Los valores recibidos se enviarán como parámetros.
- **Dónde se ve:** Api/RepositorioSql.cs.

### D-06 Coordinar pedidos por asesora

- **Tema:** patrón
- **Contexto:** Dos solicitudes podrían aprobarse con el mismo cupo o aplicar una escala incorrecta.
- **Alternativas consideradas:** ROWVERSION permite detectar conflictos, pero insertar pedidos exige actualizar también la fila versionada y recalcular al reintentar. UPDLOCK permite esperar antes de calcular, a costa de retener un bloqueo.
- **Decisión:** Usar READ COMMITTED y leer la asesora por clave con UPDLOCK antes de consultar pedidos. La fila existe incluso en el primer pedido.
- **Por qué:** El segundo pedido necesita leer el resultado confirmado del primero.
- **Consecuencias y trade-offs:** Cada operación que afecte el cupo debe seguir el mismo protocolo. Usar una conexión y transacción cortas. Probar esperas y conflictos con conexiones independientes.
- **Dónde se ve:** RepositorioSql.Registrar.

### D-07 Calcular acumulados al consultar

- **Tema:** rendimiento
- **Contexto:** El escenario de carga promedia 11,1 pedidos por asesora. La distribución real puede variar.
- **Alternativas consideradas:** Una tabla resumen abarata lecturas, pero exige sincronizar altas y anulaciones. Sumar pedidos indexados evita duplicar saldos y cuesta más para historiales grandes.
- **Decisión:** Calcular al vuelo con un índice por asesora y campaña. Sumar para el cupo todos los pedidos registrados y para la escala solo productos sin oferta de la campaña vigente.
- **Por qué:** El volumen medio justifica medir primero el costo de la suma indexada.
- **Consecuencias y trade-offs:** Revisaré planes y p95 con datos sintéticos antes de añadir precálculos.
- **Dónde se ve:** RepositorioSql.Consultar y Totales.

### D-08 Reintentos por asesora

- **Tema:** datos
- **Contexto:** Un timeout puede ocurrir después del commit.
- **Alternativas consideradas:** Una caché evita lecturas pero pierde claves al reiniciar. Guardarlas en el pedido añade espacio y comparte la transacción.
- **Decisión:** Índice único por asesora y UUID. Comparar el cuerpo deserializado y serializado de forma estable, conservando el orden de líneas. Devolver los importes originales antes de validar el cierre.
- **Por qué:** Otro pedido puede cambiar el cupo entre intentos.
- **Consecuencias y trade-offs:** El cliente debe reutilizar la clave. Otra clave representa otra compra. Las líneas en JSON facilitan reconstruir la solicitud y dificultan informes por producto.
- **Dónde se ve:** Aplicacion.cs y RepositorioSql.cs.

### D-09 Datos mínimos y catálogo fijo

- **Tema:** seguridad
- **Contexto:** Solo se necesita mostrar el documento enmascarado.
- **Alternativas consideradas:** Guardar todos los datos facilita otros flujos pero aumenta la exposición. Guardar cuatro dígitos limita el uso posterior.
- **Decisión:** Persistir solo los últimos cuatro dígitos, omitir celular, usar no-store y rechazar identidades desconocidas con 403. Mantener catálogo y cierres en dominio para esta campaña.
- **Por qué:** El corte solo necesita dos entidades y una campaña vigente.
- **Consecuencias y trade-offs:** Cambiar de campaña exige desplegar. La pasarela debe impedir suplantar el encabezado.
- **Dónde se ve:** Program.cs, Dominio.cs y semilla SQL.

### D-10 Pruebas reproducibles

- **Tema:** pruebas
- **Contexto:** El cierre es fijo y la concurrencia depende del motor.
- **Alternativas consideradas:** Probar todo en SQL reproduce bloqueos pero requiere Docker. Un doble permite validar reglas sin infraestructura pero no demuestra exclusión mutua.
- **Decisión:** Combinar xUnit, reloj inyectado, manejadores en memoria y prueba sobre una base SQL temporal.
- **Por qué:** El mismo contrato puede ejecutarse después del cierre y con ambos repositorios.
- **Consecuencias y trade-offs:** Verificar comparte casos sin requerir xUnit. Los delegados no prueban el transporte ni el enrutamiento completo.
- **Dónde se ve:** Tests y Verificar.

### D-11 Parche de criptografía

- **Tema:** seguridad
- **Contexto:** SqlClient 6.1.3 resolvió Pkcs 9.0.4 con NU1902 y NU1903.
- **Alternativas consideradas:** Actualizar el controlador podría arrastrar otros cambios. Fijar directamente el parche mantiene el controlador y añade una referencia que hay que revisar.
- **Decisión:** Usar System.Security.Cryptography.Pkcs 9.0.21.
- **Por qué:** Corrige GHSA-2fmv-rv2c-59x7 y GHSA-846f-f764-76mx en la misma rama.
- **Consecuencias y trade-offs:** Repetir restauración y pruebas. Retirar la referencia cuando SqlClient aporte una versión corregida.
- **Dónde se ve:** Api/Api.csproj.

### D-12 Vue 3, TypeScript y catálogo local

- **Tema:** stack
- **Contexto:** Una pantalla para celulares y solo dos rutas disponibles.
- **Alternativas consideradas:** JavaScript directo reduce dependencias y exige sincronizar la vista a mano. Vue añade descarga y mantiene cantidades y totales reactivos.
- **Decisión:** Vue con Vite y TypeScript, sin router, con ilustraciones SVG locales, buscador y controles de cantidad. Cargar el resumen al entrar, tras enviar y a petición de la asesora.
- **Por qué:** El catálogo fijo permite editar sin consultar precios por línea y evita el sondeo del piloto.
- **Consecuencias y trade-offs:** Las estimaciones duplican reglas y deben mantenerse alineadas. El servidor decide el precio definitivo. Un cambio externo de cupo requiere actualizar el resumen.
- **Dónde se ve:** Cliente/index.html, main.ts y pedido.ts.

### D-13 Borrador e idempotencia

- **Tema:** seguridad
- **Contexto:** Un timeout puede ocultar un alta confirmada.
- **Alternativas consideradas:** Memoria evita persistencia pero pierde el pedido al recargar. localStorage sobrevive a recargas y exige minimizar datos.
- **Decisión:** Guardar campaña, líneas y clave UUID antes del envío, con almacenamiento separado por código de asesora y campaña. Bloquear la edición ante respuesta incierta y reutilizar la clave. Liberar tras rechazo definitivo, detenerse ante conflicto y limpiar al confirmar.
- **Por qué:** Un nuevo UUID tras un timeout podría duplicar el pedido.
- **Consecuencias y trade-offs:** No se guardan nombre, documento, teléfono, cupo ni cartera. El navegador debe permitir almacenamiento. Borrar datos del sitio elimina la recuperación. No se garantiza abrir la aplicación por primera vez sin red.
- **Dónde se ve:** Cliente/main.ts y pedido.ts.

### D-14 Pruebas de interfaz

- **Tema:** pruebas
- **Contexto:** Reproducir un corte de conexión, comprobar teclado y revisar accesibilidad a 360 px.
- **Alternativas consideradas:** Las pruebas manuales detectan problemas visuales pero son difíciles de repetir. Playwright y axe automatizan escenarios con coste de instalar navegadores.
- **Decisión:** Combinar pruebas de Node con navegador real y respuestas HTTP controladas.
- **Por qué:** Se puede perder la primera respuesta y comparar la clave y el cuerpo del reintento de forma determinista.
- **Consecuencias y trade-offs:** Se requiere una comprobación separada con SQL y revisión manual de accesibilidad.
- **Dónde se ve:** Cliente/pruebas.mjs y Cliente/accesibilidad.mjs.

### D-15 Reducir la carga antes de ampliar infraestructura

- **Tema:** rendimiento y operación
- **Contexto:** En el piloto se agotaron las 100 conexiones y hubo 41 pares sospechosos.
- **Alternativas consideradas:** Ampliar el servidor podría reducir la duración de las consultas si se saturara un recurso, pero mantiene el tráfico de fondo. Reducir el sondeo y optimizar el acceso por asesora ahorra trabajo y requiere comprobar la vigencia del resumen.
- **Decisión:** Priorizar la consulta por eventos, el acceso indexado y la reutilización de la clave cuando se desconoce el resultado.
- **Por qué:** Las 6.300 sesiones explican unas 420 consultas por segundo. Acelerar la consulta no impide que una clave nueva registre otra compra.
- **Consecuencias y trade-offs:** El resumen puede quedar desactualizado entre operaciones. El servidor revalida el cupo. La decisión de ampliar capacidad queda sujeta a métricas de cola, lecturas y latencia.
- **Dónde se ve:** [Incidente](INCIDENTE.md) y [riesgos](RIESGOS.md).

### D-16 Simular fallos sin generar compras

- **Tema:** pruebas
- **Contexto:** Una desconexión antes de transmitir y una respuesta perdida tras confirmar requieren resultados diferentes.
- **Alternativas consideradas:** Desconectar el navegador reproduce una caída real pero no controla en qué punto se interrumpe el servidor. Simular el transporte permite escoger el punto de fallo, aunque no prueba el commit de SQL.
- **Decisión:** Usar ambas técnicas. El panel de desarrollo sustituye el transporte y separa su almacenamiento por pestaña.
- **Por qué:** Se puede observar el número de intentos y altas sin consumir cupo real.
- **Consecuencias y trade-offs:** El simulador representa solo los casos indicados. La validación completa requiere probar contra la API y SQL.
- **Dónde se ve:** Cliente/simulador.ts, Cliente/simulacion.mjs y Cliente/accesibilidad.mjs.

### D-17 Medir por ruta con una base temporal

- **Tema:** rendimiento
- **Contexto:** El requisito fija un p95 diferente para cada ruta con 100 solicitudes concurrentes.
- **Alternativas consideradas:** Una prueba externa reproduce mejor la separación de recursos, pero requiere configurar otra herramienta y coordinar la limpieza. HttpClient con Kestrel en el mismo proceso permite reproducir el volumen con el SDK disponible y comparte CPU con la API.
- **Decisión:** Medir GET y POST por separado tras calentar, con 100 clientes y 2.000 solicitudes por fase. Mantener los identificadores públicos de cuatro dígitos y usar 8.000 cuentas adicionales de fondo para completar 18.000.
- **Por qué:** Aislar las escrituras permite validar 2.000 altas sin alterar la demostración. Un reloj controlado hace reproducible el cierre.
- **Consecuencias y trade-offs:** El p95 incluye la recepción del cuerpo HTTP y se calcula por rango superior. Las fases no reproducen una mezcla de tráfico de producción. La medición es posterior al cierre registrado de la prueba.
- **Dónde se ve:** Rendimiento/Program.cs y rendimiento.ps1.

## Verificación

Diagnóstico inicial posterior al cierre con 100 GET concurrentes sobre ASE-1043 en la demo local, sin calentamiento ni datos masivos. Cero errores, media de 236,65 ms y p95 de 267,08 ms. Esta muestra supera 250 ms en p95 y no corresponde al escenario de aceptación.

Chrome y Edge conservaron la selección al editar con el navegador sin conexión y recargar tras reconectar. En Chrome el simulador registró dos intentos con el mismo UUID, una sola alta y cero llamadas a la API. La prueba distingue errores antes y después del registro ficticio.

Compiló la API con .NET 10. Pasaron Casos.Bordes y Casos.Contrato en memoria mediante Verificar. En PowerShell local, con SQL Server Express saludable, pasaron 3 de 3 pruebas xUnit en 3,2 s, sin omisiones. Incluyen la creación de la base temporal, el contrato y dos pedidos simultáneos que compiten por cupo. La ejecución fue anterior al parche de Pkcs. Falta repetir la suite SQL completa con el parche. Tras actualizar Pkcs pasaron las dos pruebas sin SQL.

Parte 2. Compilación correcta y seis pruebas Node aprobadas. Chrome y Edge sin infracciones detectadas por axe-core en vista inicial y fallo de red a 360 px y confirmación a 1280 px. Probado reintento tras recarga. En Chrome se probó además un envío por teclado vía Vite y ASP.NET Core con repositorio temporal en memoria (200, 201, 200). La revisión manual en Firefox fue satisfactoria. La auditoría automática se ejecutó solo en Chrome y Edge. Queda verificar el flujo completo con SQL real y lector de pantalla.

**Medición complementaria del 15 de diciembre a las 14:24, hora de Colombia.** Después del cierre registrado a las 14:18 ejecuté [la prueba con SQL Server](RENDIMIENTO.md). Con 100 clientes, GET obtuvo 35,50 ms de p95 frente a una meta de 250 ms. POST obtuvo 176,82 ms frente a 600 ms. Hubo 2.000 solicitudes por fase, cero errores y 202.000 pedidos finales. Mantendría el cálculo al consultar para esta distribución. Los resultados no aíslan el efecto del índice ni demuestran el comportamiento con tráfico mixto.

## Lo que dejé fuera y por qué

La anulación se documentó como extensión futura para respetar las dos operaciones del contrato. El análisis del piloto se basa en los registros entregados. No se reprodujo el entorno original. La prueba de rendimiento midió fases independientes y no incluyó el perfil mixto del piloto. El alcance excluye autenticación real, despliegue en nube y endpoints adicionales.

## Si tuviera más tiempo

Probaría una distribución desigual de pedidos y compararía las consultas con una tabla resumen por asesora y campaña si la medición revela un cuello de botella.
