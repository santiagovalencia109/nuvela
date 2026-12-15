# Nuvela · Pedidos de campaña

Prueba DS-FS-20261215-xvlu. Una asesora consulta su campaña, arma un pedido desde el celular y recibe el valor a pagar y su cupo restante.

La API está en `Api/` y el cliente en `Cliente/`. [DECISIONES.md](DECISIONES.md) recoge las decisiones técnicas, las pruebas ejecutadas y sus limitaciones.

## Parte 3 · Cierre de la zona Norte

- [Incidente del piloto](INCIDENTE.md) reconstruye la demora y los reintentos con claves distintas.
- [Riesgos](RIESGOS.md) prioriza controles y explica cómo verificarlos.
- [Guía de extensión](GUIA-EXTENSION.md) describe la anulación futura sin modificar la API actual.

## Preparación local

Instala el SDK de .NET 10, Docker con Compose, Node.js 24 o 25 y pnpm 11. Compose descarga SQL Server 2022 Express. Para comprobar las herramientas desde PowerShell se pueden ejecutar estos comandos.

```powershell
dotnet --list-sdks
docker compose version
docker info
node --version
pnpm --version
```

## Arranque automático en Windows

Con los prerrequisitos instalados y Docker Desktop abierto en modo Linux, abre PowerShell en la raíz del proyecto y ejecuta:

```powershell
.\iniciar.ps1
```

El script comprueba los puertos, restaura NuGet, compila la API, instala las dependencias de pnpm y levanta SQL Server Express con Compose. Si no has definido MSSQL_SA_PASSWORD, te solicita la clave sin mostrarla. En el primer arranque elige una clave fuerte y consérvala para el volumen existente. El script no la escribe en el repositorio. La API inicializa la base y el script verifica el resumen a través de Vite antes de abrir el navegador.

Para probar únicamente el frontend con datos ficticios basta con Node y pnpm. Ejecuta `.\iniciar.ps1 -Simulador`. También puedes pulsar **Simular pruebas** encima del resumen en desarrollo. Agrega `-SinNavegador` para omitir la apertura automática.

| Servicio | Dirección local |
|---|---|
| Interfaz | http://127.0.0.1:5173/ |
| API | http://127.0.0.1:5080/ |
| SQL Server Express | 127.0.0.1,14333 |

Mantén abierta la terminal si el script inició procesos. Ctrl+C detiene únicamente la API y Vite iniciados por el script. Los servicios existentes se reutilizan. Para detener SQL sin perder datos, define MSSQL_SA_PASSWORD como se indica abajo y ejecuta `docker compose stop sql`. Para volver a iniciar ejecuta `.\iniciar.ps1`.

Si el puerto está ocupado por otra aplicación, ciérrala antes de reintentar. Si falla SQL, revisa `docker compose logs --tail 30 sql` con la variable definida. Cambiar la clave al reiniciar no cambia la contraseña de un volumen inicializado. El script indica las rutas de los registros de API y Vite en la carpeta temporal.

## Instalación manual, ejecución y pruebas

Desde la raíz del repositorio con .NET 10 y Docker Desktop en modo Linux, define una contraseña local para SQL Server de al menos 12 caracteres con mayúsculas, minúsculas, números y símbolos. Usa la misma en las siguientes sesiones mientras conserves el volumen. No la guardes en Git.

```powershell
$env:MSSQL_SA_PASSWORD = [System.Net.NetworkCredential]::new('', (Read-Host 'Clave SQL local' -AsSecureString)).Password
docker compose up -d --wait
dotnet restore Tests
dotnet test Tests
dotnet run --project Api --no-launch-profile --urls http://127.0.0.1:5080
```

Con SQL disponible, **dotnet test Tests** ejecuta las pruebas del servidor. La prueba SQL crea y elimina una base NuvelaTest con sufijo aleatorio. La API crea Nuvela y carga las cuatro asesoras y los tres pedidos una sola vez. En desarrollo se usa sa para crear la base en el contenedor local. En producción se separarían las credenciales de migración y ejecución.

En otra terminal prueba el resumen.

```powershell
Invoke-RestMethod 'http://127.0.0.1:5080/api/v1/asesoras/ASE-1043/campana-vigente' -Headers @{'X-Asesora-Id'='ASE-1043'}
```

Sin Docker usa `dotnet test Tests --filter "Categoria!=Sql"`. Si solo están en caché las dependencias de la API, `dotnet run --project Verificar -p:NuGetAudit=false` ejecuta las mismas comprobaciones de dominio y manejadores HTTP en memoria. Agrega `-- --sql` para incluir la integración. El servidor usa la hora real y rechazará pedidos a partir del cierre. Las pruebas inyectan un reloj controlado.

## Cliente de pedidos

Usa Node 24 o 25, pnpm 11, Chrome y Edge. Con la API en http://127.0.0.1:5080, abre una segunda terminal en la raíz.

```powershell
pnpm --dir Cliente install --frozen-lockfile
pnpm --dir Cliente dev
```

Abre http://127.0.0.1:5173. Vite reenvía /api a ASP.NET Core. Por defecto se simula ASE-1043. Para el ejemplo de aceptación ejecuta `$env:VITE_ASESORA='ASE-4518'` antes de iniciar Vite. Esta identidad es exclusiva de desarrollo. En producción la pasarela debe reemplazar el encabezado.

Con las dependencias instaladas, SQL saludable y MSSQL_SA_PASSWORD en la terminal, ejecuta **todas las pruebas** desde la raíz con `.\probar.ps1`. Para el cliente aislado usa `pnpm --dir Cliente run verificar`. Incluye compilación, pruebas de reglas, simulación de respuesta perdida y axe-core con datos sintéticos en Chrome y Edge. El script de instalación de esbuild está desactivado. El binario de plataforma funcionó en Windows.

Para Firefox, desde Cliente y con acceso a internet, instala el navegador de pruebas con `node node_modules/playwright-core/cli.js install firefox` y ejecuta `node accesibilidad.mjs firefox` tras compilar. La auditoría automática no certifica conformidad WCAG.

## Simular una caída de conexión

Con Vite en desarrollo, abre [Pruebas de pedidos](http://127.0.0.1:5173/?simular=1). Comprueba que aparezca el panel antes de empezar. Esta pestaña usa datos ficticios y una fecha fija anterior al cierre. No necesita SQL ni envía pedidos a la API. Usa Reiniciar simulación antes de cada caso.

1. Elige **Sin conexión** y agrega un perfume femenino y una crema corporal. Recarga la pestaña. La simulación vuelve al modo normal y conserva ambos productos.
2. Elige **Perder respuesta después de guardar** y envía. Debes ver un intento y un pedido guardado. Recarga y pulsa **Reintentar envío**. Debes ver dos intentos, una misma clave, un solo pedido y $131.850 a pagar.
3. Prueba el error 500 o la desconexión antes de guardar. El contador de pedidos debe permanecer en cero hasta reintentar en modo normal. La demora bloquea el botón durante tres segundos. Los otros escenarios simulan rechazos del servidor por cupo, cierre o suspensión.

El simulador usa sessionStorage y se descarta al cerrar la pestaña. El formulario normal guarda las líneas y la clave en localStorage por asesora y campaña. Si la página ya está abierta, se puede editar sin red. Para volver a cargar la aplicación hace falta conexión. El modo de pruebas solo está disponible con el servidor de desarrollo.

## Arquitectura

Un monolito modular en ASP.NET Core expone dos operaciones. La API recibe las solicitudes, aplicación coordina los casos de uso, dominio calcula las reglas comerciales e infraestructura ejecuta SQL parametrizado con Dapper. El cliente usa Vue 3 y TypeScript.

| Operación | Encabezados | Resultado esperado |
|---|---|---|
| `GET /api/v1/asesoras/{codigo}/campana-vigente` | `X-Asesora-Id` | 200 con resumen y pedidos. 403 si la identidad difiere. |
| `POST /api/v1/pedidos` | `X-Asesora-Id` e `Idempotency-Key` UUID | 201 con pedido, ganancia, acumulado y cupo. |

En local se simula la pasarela con `X-Asesora-Id: ASE-1043`. Los importes se expresan en pesos enteros. Los cierres se interpretan en hora de Colombia.

## Caso de aceptación

Con los datos iniciales de ASE-4518, enviar este cuerpo con una clave nueva.

```json
{"campana":"C18-2026","lineas":[{"producto":"P-2034","cantidad":1},{"producto":"P-1188","cantidad":1}]}
```

Se esperan $175.800 de catálogo, 25 % de ganancia, $131.850 a pagar y $768.150 disponibles. Repetir la misma solicitud debe devolver la respuesta original. Cambiar el contenido conservando la clave debe producir HTTP 409.

## Prueba de rendimiento

Con SQL Server Express activo en 127.0.0.1,14333, ejecuta desde la raíz en PowerShell:

```powershell
.\rendimiento.ps1
```

Usa la contraseña del contenedor si la terminal aún no tiene MSSQL_SA_PASSWORD. El programa compila en Release, abre la API en un puerto local temporal y crea una base exclusiva NuvelaCarga con sufijo aleatorio. Carga 200.000 pedidos entre 18.000 asesoras y comprueba los conteos. El contrato admite 10.000 identificadores ASE de cuatro dígitos. Otras 8.000 asesoras sintéticas aportan filas de fondo con prefijo SYN. La carga HTTP usa exclusivamente identificadores válidos.

Tras calentar cada ruta con 100 solicitudes, se eliminan los pedidos de calentamiento y se miden dos fases sucesivas de 2.000 solicitudes con 100 clientes simultáneos. Cada POST usa un UUID nuevo. Un reloj fijo mantiene abierta la campaña. El archivo RENDIMIENTO.md se genera al completar las fases y se reemplaza en la siguiente ejecución. Incluye errores, media, p95, solicitudes por segundo y conteo final. La prueba falla si hay errores, si se incumple una meta o si el total final difiere de 202.000 pedidos. La base temporal se elimina al finalizar, incluso ante excepciones controladas.

## Estado de la verificación

| Área | Resultado | Pendiente |
|---|---|---|
| API | Pasaron las tres pruebas xUnit con SQL Server Express antes del parche de Pkcs. Después pasaron las dos que no requieren SQL. | Repetir la suite conjunta con el parche y SQL mediante `.\probar.ps1`. |
| Cliente | Pasaron seis pruebas de reglas y recuperación. En Chrome y Edge se simuló la pérdida de respuesta al enviar. | Verificar el flujo completo de compra con SQL real. |
| Accesibilidad | axe-core no detectó infracciones en los estados evaluados en Chrome y Edge. | Completar el recorrido con teclado y lector de pantalla. Firefox se revisó manualmente. |
| Rendimiento | [Informe local](RENDIMIENTO.md) con 100 clientes, 200.000 pedidos y 18.000 asesoras. GET p95 35,50 ms y POST p95 176,82 ms. Cero errores en 4.000 solicitudes. | Las dos rutas se midieron por separado. Queda reproducir el tráfico mixto del piloto. |