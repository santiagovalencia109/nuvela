public record Registro(string Id, string Estado, int ValorCatalogo, int Ganancia,
    int ValorAPagar, int AcumuladoCampana, int CupoDisponible);
public record Resultado(Registro? Pedido, string? Error)
{
    public static Resultado Fallo(string codigo) => new(null, codigo);
}
public record Historial(Asesora Asesora, Pedido[] Pedidos, Resumen Saldo);
public record Reintento(string Cuerpo, Registro Original);

public interface IRepositorio
{
    Task<Historial?> Consultar(string codigo);
    Task<Resultado> Registrar(string codigo, Guid clave, Solicitud solicitud,
        Func<Asesora, Resumen, Reintento?, Resultado> decidir);
}

public class Pedidos(IRepositorio datos, TimeProvider reloj)
{
    public Task<Resultado> Enviar(string codigo, Guid clave, Solicitud solicitud)
    {
        return datos.Registrar(codigo, clave, solicitud, (asesora, saldo, previo) =>
        {
            if (previo != null)
                return previo.Cuerpo == System.Text.Json.JsonSerializer.Serialize(solicitud)
                    ? new Resultado(previo.Original, null)
                    : Resultado.Fallo("IDEMPOTENCIA_CONFLICTO");

            var calculo = Comercial.Cotizar(solicitud.Lineas, saldo.Acumulado);
            if (calculo == null) return Resultado.Fallo("DATOS_INVALIDOS");
            var error = Comercial.Rechazo(asesora, saldo, calculo, solicitud.Campana, reloj.GetUtcNow());
            if (error != null) return Resultado.Fallo(error);
            return new(new Registro(string.Empty, "REGISTRADO", calculo.ValorCatalogo,
                calculo.Ganancia, calculo.ValorAPagar, saldo.Acumulado + calculo.BaseGanable,
                saldo.Disponible - calculo.ValorAPagar), null);
        });
    }
}