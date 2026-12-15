using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Text;
using System.Text.Json;

public static class Casos
{
    public sealed class Reloj : TimeProvider
    {
        public DateTimeOffset Ahora = Comercial.Cierre("NORTE").AddSeconds(-1);
        public override DateTimeOffset GetUtcNow() => Ahora;
    }

    static void Verificar(bool cumple, string caso)
    {
        if (!cumple) throw new Exception(caso);
    }

    public static void Bordes()
    {
        foreach (var (importe, tasa) in new[] { (399999,25),(400000,30),(899999,30),(900000,35) })
            Verificar(Comercial.Escala(importe)==tasa, $"Escala {importe}");
        var a = new Asesora("ASE-4518","Daniela","9031","NORTE","ACTIVA",900000,0);
        var cierre = Comercial.Cierre(a.Zona);
        var antes = cierre.AddTicks(-1);
        var r = new Resumen(0,112500,0);
        var c = new Calculo(150000,150000,25,112500);
        string? Evaluar(Resumen saldo, Calculo calculo) => Comercial.Rechazo(a,saldo,calculo,Comercial.Vigente,antes);
        Verificar(Evaluar(r,c)==null,"Igualdad cupo y mínimo");
        Verificar(Evaluar(r,c with {ValorCatalogo=149999})=="PEDIDO_MINIMO","Mínimo");
        Verificar(Evaluar(r with {Cantidad=1},c with {ValorCatalogo=149999})==null,"Segundo pedido");
        Verificar(Evaluar(r with {Disponible=112499},c)=="CUPO_INSUFICIENTE","Cupo por un peso");
        Verificar(Comercial.Rechazo(a,r,c,Comercial.Vigente,cierre)=="CAMPANA_CERRADA","Cierre exacto");
        Verificar(Comercial.Rechazo(a with {Zona="CENTRO"},r,c,Comercial.Vigente,cierre)==null,"Centro");
        Verificar(Comercial.Cotizar([new("P-3105",2)],0)==new Calculo(179800,0,25,119800),"Ofertas");
        Verificar(Comercial.Cotizar([new("P-2034",1),new("P-4150",1)],292700)==new Calculo(229800,129900,30,160830),"Cruce escala");
        Verificar(Comercial.Cotizar([new("P-3310",12)],0)!=null,"12 unidades");
    }

    const string Pedido = """{"campana":"C18-2026","lineas":[{"producto":"P-2034","cantidad":1},{"producto":"P-1188","cantidad":1}]}""";
    const string Grande = """{"campana":"C18-2026","lineas":[{"producto":"P-2077","cantidad":5}]}""";

    // Ejecuta el delegado HTTP real con los servicios de cada solicitud, sin abrir puertos.
    public static async Task Contrato(IRepositorio? repo = null, Reloj? reloj = null)
    {
        reloj ??= new();
        await using var app = Servidor.Crear([],repo ?? new Memoria(),reloj);
        var rutas = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d=>d.Endpoints).OfType<RouteEndpoint>().ToArray();
        async Task<JsonElement> Llamar(int estado, string? error=null, string? cuerpo=Pedido,
            string id="ASE-4518", string? ruta=null, string? clave=null)
        {
            await using var scope = app.Services.CreateAsyncScope();
            var ctx = new DefaultHttpContext { RequestServices=scope.ServiceProvider };
            var req = ctx.Request;
            req.Method = cuerpo==null ? "GET":"POST";
            req.Headers["X-Asesora-Id"]=id;
            req.RouteValues["codigo"]=ruta??id;
            if (cuerpo!=null)
            {
                req.ContentType="application/json";
                req.Body=new MemoryStream(Encoding.UTF8.GetBytes(cuerpo));
                if (clave!="") req.Headers["Idempotency-Key"]=clave??Guid.NewGuid().ToString();
            }
            using var salida = new MemoryStream();
            ctx.Response.Body=salida;
            var patron = cuerpo==null ? "/api/v1/asesoras/{codigo}/campana-vigente" : "/api/v1/pedidos";
            var endpoint = rutas.Single(e=>e.RoutePattern.RawText==patron && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(req.Method));
            await endpoint.RequestDelegate!(ctx);
            var json=JsonSerializer.Deserialize<JsonElement>(salida.ToArray());
            Verificar(ctx.Response.StatusCode==estado,$"Se esperaba {estado}, llegó {json}");
            if(error!=null) Verificar(json.GetProperty("codigo").GetString()==error &&
                json.GetProperty("mensaje").GetString()!.Length>0,error);
            return json;
        }
        await Llamar(403,"ACCESO_DENEGADO",null,ruta:"ASE-1043");
        var h=await Llamar(200,cuerpo:null,id:"ASE-1043");
        Verificar(h.GetProperty("documentoEnmascarado").GetString()=="••••2880" &&
            h.GetProperty("cupoDisponible").GetInt32()==742300 && h.GetProperty("acumuladoCampana").GetInt32()==292700 &&
            h.GetProperty("pedidos").GetArrayLength()==1 && !h.TryGetProperty("celular",out _),"Resumen");
        foreach (var clave in new[]{"","invalida"}) await Llamar(400,"DATOS_INVALIDOS",clave:clave);
        foreach (var cantidad in new[]{"0","13","1.2","\"1\""})
            await Llamar(400,"DATOS_INVALIDOS",Pedido.Replace(":1}",":"+cantidad+"}"));
        foreach (var invalido in new[]{"{","null",Pedido.Replace("P-2034","P-1188"),Pedido.Replace("P-2034","X"),
            JsonSerializer.Serialize(new {campana=Comercial.Vigente,lineas=Array.Empty<Linea>()}),
            JsonSerializer.Serialize(new {campana=Comercial.Vigente,lineas=Enumerable.Repeat(new {producto="P-1188",cantidad=1},16)})})
            await Llamar(400,"DATOS_INVALIDOS",invalido);
        await Llamar(422,"ASESORA_SUSPENDIDA",id:"ASE-3377");
        await Llamar(422,"CAMPANA_CERRADA",Pedido.Replace("C18","C17"));
        await Llamar(422,"PEDIDO_MINIMO",Pedido.Replace("P-2034","P-1021"));
        await Llamar(422,"CUPO_INSUFICIENTE",Grande.Replace(":5",":12"));
        var clavePedido=Guid.NewGuid().ToString();
        var original=await Llamar(201,clave:clavePedido);
        Verificar(original.GetProperty("valorAPagar").GetInt32()==131850 &&
            original.GetProperty("cupoDisponible").GetInt32()==768150 &&
            original.GetProperty("valorCatalogo").GetInt32()==175800 &&
            original.GetProperty("ganancia").GetInt32()==25 &&
            original.GetProperty("acumuladoCampana").GetInt32()==175800,"Aceptación");
        await Llamar(409,"IDEMPOTENCIA_CONFLICTO",Grande,clave:clavePedido);
        await Llamar(201,cuerpo:Grande);
        reloj.Ahora=Comercial.Cierre("NORTE");
        await Llamar(422,"CAMPANA_CERRADA");
        Verificar((await Llamar(201,clave:clavePedido)).GetRawText()==original.GetRawText(),"Reintento tras cierre");
    }

    class Memoria : IRepositorio
    {
        readonly Dictionary<(string,Guid), Reintento> guardados = [];
        Resumen saldo=new(0,900000,0);
        static Asesora Cuenta(string id)=>new(id,"Ejemplo","2880","NORTE",id=="ASE-3377"?"SUSPENDIDA":"ACTIVA",900000,0);
        public Task<Historial?> Consultar(string codigo)=>Task.FromResult<Historial?>(new(Cuenta(codigo),
            [new("PED-50001",Comercial.Cierre("NORTE").AddDays(-6),382600,25,279425)],new(292700,742300,1)));
        public Task<Resultado> Registrar(string codigo,Guid clave,Solicitud solicitud,Func<Asesora,Resumen,Reintento?,Resultado> decidir)
        {
            var previo=guardados.GetValueOrDefault((codigo,clave));
            var r=decidir(Cuenta(codigo),saldo,previo);
            if(previo==null && r.Pedido is Registro p)
            {
                p=p with {Id=$"PED-{50003+saldo.Cantidad}"};
                guardados.Add((codigo,clave),new(JsonSerializer.Serialize(solicitud),p));
                saldo=new(p.AcumuladoCampana,p.CupoDisponible,saldo.Cantidad+1);
                r=new(p,null);
            }
            return Task.FromResult(r);
        }
    }
}