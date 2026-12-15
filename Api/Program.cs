var app = Servidor.Crear(args);
await app.Services.GetRequiredService<RepositorioSql>().Inicializar();
await app.RunAsync();

public static class Servidor
{
    public static WebApplication Crear(string[] args, IRepositorio? repositorio = null, TimeProvider? reloj = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddSingleton(reloj ?? TimeProvider.System);
        if (repositorio == null)
        {
            builder.Services.AddSingleton<RepositorioSql>();
            builder.Services.AddSingleton<IRepositorio>(s => s.GetRequiredService<RepositorioSql>());
        }
        else builder.Services.AddSingleton(repositorio);
        builder.Services.AddScoped<Pedidos>();
        var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            try { await next(); }
            catch (Exception ex) when (!ctx.Response.HasStarted && !ctx.RequestAborted.IsCancellationRequested)
            {
                app.Logger.LogError("Fallo de operación {Tipo}", ex.GetType().Name);
                await Error("ERROR_INTERNO").ExecuteAsync(ctx);
            }
        });
        app.MapGet("/api/v1/asesoras/{codigo}/campana-vigente", async (string codigo, HttpRequest req, IRepositorio datos) =>
        {
            if (codigo != Identidad(req)) return Error("ACCESO_DENEGADO");
            var h = await datos.Consultar(codigo);
            if (h == null) return Error("ACCESO_DENEGADO");
            var a = h.Asesora;
            return Results.Ok(new {
                asesora = a.Codigo, a.Nombre, documentoEnmascarado = "••••" + a.Ultimos,
                a.Zona, a.Estado, campana = Comercial.Vigente, cierre = Comercial.Cierre(a.Zona),
                cupoDisponible = h.Saldo.Disponible, acumuladoCampana = h.Saldo.Acumulado,
                gananciaActual = Comercial.Escala(h.Saldo.Acumulado), h.Pedidos
            });
        });
        app.MapPost("/api/v1/pedidos", async (HttpRequest req, Pedidos pedidos) =>
        {
            if (Identidad(req) is not string codigo) return Error("ACCESO_DENEGADO");
            if (!Guid.TryParseExact(req.Headers["Idempotency-Key"].ToString(), "D", out var clave)
                || !req.HasJsonContentType()) return Error("DATOS_INVALIDOS");
            Solicitud? solicitud;
            try
            {
                solicitud = await System.Text.Json.JsonSerializer.DeserializeAsync<Solicitud>(
                    req.Body, JsonEstricto, req.HttpContext.RequestAborted);
            }
            catch (System.Text.Json.JsonException) { return Error("DATOS_INVALIDOS"); }
            if (solicitud?.Campana == null || solicitud.Lineas == null) return Error("DATOS_INVALIDOS");
            var r = await pedidos.Enviar(codigo, clave, solicitud);
            return r.Error == null ? Results.Json(r.Pedido, statusCode: 201) : Error(r.Error);
        });
        return app;
    }

    static readonly System.Text.Json.JsonSerializerOptions JsonEstricto = new() {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    static string? Identidad(HttpRequest req)
    {
        var id = req.Headers["X-Asesora-Id"].ToString();
        return System.Text.RegularExpressions.Regex.IsMatch(id, @"^ASE-[0-9]{4}$") ? id : null;
    }

    static IResult Error(string codigo)
    {
        var (estado, mensaje) = codigo switch {
            "ACCESO_DENEGADO" => (403, "No tienes acceso a esta cuenta."),
            "DATOS_INVALIDOS" => (400, "Revisa la clave, los productos y las cantidades del pedido."),
            "IDEMPOTENCIA_CONFLICTO" => (409, "Ya enviaste otro pedido con esta clave."),
            "CAMPANA_CERRADA" => (422, "Esta campaña ya no recibe pedidos en tu zona."),
            "ASESORA_SUSPENDIDA" => (422, "Tu cuenta está suspendida. Contacta a tu gerente de zona."),
            "PEDIDO_MINIMO" => (422, "Tu primer pedido debe sumar al menos $150.000 a precio de catálogo."),
            "CUPO_INSUFICIENTE" => (422, "El valor a pagar supera tu cupo disponible."),
            _ => (500, "No pudimos confirmar el pedido. Reintenta con la misma clave.")
        };
        return Results.Json(new { codigo, mensaje }, statusCode: estado);
    }
}