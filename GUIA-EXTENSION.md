# Cómo agregar la anulación antes del cierre

Esta guía describe una extensión futura. El contrato actual conserva sus dos operaciones. Sigue primero el registro de un pedido desde [Program.cs](Api/Program.cs) hasta [RepositorioSql.cs](Api/RepositorioSql.cs). La anulación comparte con el alta la misma asesora, el mismo cupo y el mismo límite de tiempo.

## Resultado esperado

Usa ASE-1043 como ejemplo. Antes de anular PED-50001 tiene $742.300 disponibles y $292.700 acumulados. Si lo anula antes del cierre de Norte, recupera los $279.425 que iba a pagar. El cupo queda en $1.021.725, el acumulado en cero y la ganancia actual en 25 %. Los $178.275 de cartera corresponden a otra campaña y permanecen iguales. Una segunda solicitud de anulación debe dejar exactamente esos mismos valores.

## Acuerdos que debes confirmar con negocio

- Solo la propietaria puede anular un pedido REGISTRADO de la campaña vigente antes del cierre de su zona. Un FACTURADO requiere un flujo contable aparte. La regla actual de suspensión habla de altas. Confirmar si se permite a una asesora suspendida reducir su deuda futura.
- Propuesta para el mínimo: si no quedan pedidos válidos en la campaña, el siguiente debe alcanzar $150.000 de catálogo. Si quedan otros pedidos, conservarlos incluso si juntos ya no alcanzan el mínimo.
- La anulación puede reducir la escala para pedidos futuros. Los importes, descuentos y porcentajes de pedidos ya aceptados se conservan.
- Repetir una anulación ya confirmada para la misma propietaria devuelve el resultado anterior, incluso si se perdió la respuesta y la campaña cerró después. Registrar el momento y responsable con identificadores internos.

## Recorrido del cambio

1. **Entrada HTTP en [Program.cs](Api/Program.cs).** Acordar una operación específica de anulación para la siguiente versión. Tomar la identidad de la pasarela. Usar el identificador del pedido y la asesora en la búsqueda. No aceptar del navegador un importe de devolución. Dar la misma respuesta para un pedido ajeno y uno inexistente para evitar revelar compras de otras cuentas.
2. **Aplicación en [Aplicacion.cs](Api/Aplicacion.cs).** Agregar el caso de uso y ampliar el contrato del repositorio. Diferenciar una repetición de una primera anulación. Leer el reloj del servidor después de adquirir el bloqueo para que una espera que atraviese el cierre no permita anular fuera de plazo.
3. **Dominio en [Dominio.cs](Api/Dominio.cs).** Definir la transición de REGISTRADO a ANULADO y reutilizar el cierre por zona. En el instante exacto de cierre se rechaza una nueva anulación. No volver a cotizar el pedido ni aplicar las reglas de mínimo y cupo propias de una compra nueva.
4. **Persistencia en [RepositorioSql.cs](Api/RepositorioSql.cs).** En la misma transacción y conexión, tomar primero el bloqueo de actualización sobre la asesora, como en Registrar. Después leer el pedido de esa cuenta, validar el estado y actualizar únicamente si sigue registrado. Verificar una fila modificada y confirmar junto con la auditoría. Revertir si falla algún paso. El proceso de facturación debe respetar el mismo orden de bloqueo y excluir anulados. Preparar una migración para bases existentes, pues el inicializador solo crea tablas nuevas.
5. **Resumen y validación del siguiente pedido.** Revisar tanto Consultar, que arma el GET, como Totales, que alimenta el POST. Ambos descuentan del cupo solo pedidos REGISTRADO, por lo que cambiar el estado ya libera el importe. Sumarlo también al cupo asignado lo devolvería dos veces. Excluir los anulados de la suma de BaseGanable y del conteo de pedidos válidos en ambos caminos. Mantener la regla de ofertas.
6. **Historial y reintentos.** Conservar la fila, sus líneas, la clave original y el recibo de creación. Hoy Registrar reconstruye el recibo leyendo el estado actual de la fila. Separar ese estado del histórico antes de admitir anulaciones. Un reintento del alta debe recuperar el 201 original sin reactivar la compra. El resumen vigente debe reflejar la anulación. Para mantener el formato actual, excluir los anulados de la lista activa. Si negocio quiere mostrarlos, acordar una versión del contrato que incluya el estado.
7. **Interfaz en [Cliente/main.ts](Cliente/main.ts) y [Cliente/index.html](Cliente/index.html).** Mostrar el identificador y el valor a liberar antes de confirmar. Evitar el doble envío, conservar la identidad del intento si falla la red y anunciar el resultado con foco visible. Actualizar el resumen desde el servidor. Revisar en [pedido.ts](Cliente/pedido.ts) que el mínimo se base en pedidos válidos.

## Pruebas antes de integrar

| Escenario | Comprobación |
|---|---|
| Ejemplo de ASE-1043 | GET y el siguiente POST usan el mismo cupo y acumulado. Un nuevo pedido por debajo del mínimo se rechaza si se acepta el supuesto anterior. |
| Cierre y zona | Probar un instante antes, exactamente al cierre y después. Repetir con Centro, que cierra un día más tarde. |
| Autorización y estado | Pedido ajeno, inexistente, de otra campaña o facturado no produce cambios. Cubrir la decisión de suspensión. |
| Escala y ofertas | Bajar de 35 a 30 % y de 30 a 25 %. Conservar el valor de los demás pedidos. Una oferta libera solo lo cobrado y no modifica la base ganable. |
| Concurrencia SQL | Con conexiones independientes competir anulación contra anulación, alta y facturación. Verificar un único efecto, sin cupo negativo ni pedido simultáneamente anulado y facturado. |
| Fallo y repetición | Interrumpir antes de confirmar para comprobar reversión. Perder la respuesta después de confirmar y repetir. Reenviar también el alta original y verificar que el pedido siga anulado. |
| Interfaz | Completar por teclado a 360 px, recuperar una respuesta perdida y comprobar que el borrador de otra compra quede intacto. |

Agrega las reglas a [Tests/Casos.cs](Tests/Casos.cs), las carreras a [Tests/Integracion.cs](Tests/Integracion.cs) y los escenarios de navegador a [Cliente/accesibilidad.mjs](Cliente/accesibilidad.mjs). Mantén las pruebas existentes y ejecuta la suite conjunta indicada en el [README](README.md).
