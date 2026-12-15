public record Linea(string Producto, int Cantidad);
public record Solicitud(string Campana, Linea[] Lineas);
public record Asesora(string Codigo,string Nombre,string Ultimos,string Zona,string Estado,int Cupo,int Cartera);
public record Pedido(string Id, DateTimeOffset Fecha,int ValorCatalogo,int Ganancia,int ValorAPagar);
public record Resumen(int Acumulado,int Disponible,int Cantidad);
public record Calculo(int ValorCatalogo,int BaseGanable,int Ganancia,int ValorAPagar);

public static class Comercial
{
    public const string Vigente = "C18-2026";
    public static readonly TimeSpan Colombia = TimeSpan.FromHours(-5);
    public static DateTimeOffset Cierre(string zona) => new(2026,12,zona=="NORTE"?18:19,18,0,0,Colombia);
    static readonly Dictionary<string,(int Precio,int? Oferta)> Catalogo = new()
    {
        ["P-1021"]=(32900,null), ["P-1188"]=(45900,null),
        ["P-2034"]=(129900,null), ["P-2077"]=(154900,null),
        ["P-3105"]=(89900,59900), ["P-3310"]=(21900,null),
        ["P-4002"]=(74900,null), ["P-4150"]=(99900,69900)
    };
    public static int Escala(int total) => total switch { <400000=>25, <900000=>30, _=>35 };

    public static Calculo? Cotizar(Linea[]? lineas,int previo)
    {
        if(lineas is not {Length: >=1 and <=15}) return null;
        HashSet<string> vistos = [];
        int total=0, baseGanable=0, ofertas=0;
        foreach(var l in lineas)
        {
            if(l?.Producto is null || !vistos.Add(l.Producto) || l.Cantidad is <1 or >12
                || !Catalogo.TryGetValue(l.Producto,out var p)) return null;
            total+=p.Precio*l.Cantidad;
            if(p.Oferta is int precio) ofertas+=precio*l.Cantidad;
            else baseGanable+=p.Precio*l.Cantidad;
        }
        int porcentaje=Escala(previo+baseGanable);
        return new(total,baseGanable,porcentaje,baseGanable*(100-porcentaje)/100+ofertas);
    }

    public static string? Rechazo(Asesora a,Resumen r,Calculo c,string campana,DateTimeOffset ahora)
    {
        if(campana!=Vigente || ahora>=Cierre(a.Zona)) return "CAMPANA_CERRADA";
        if(a.Estado=="SUSPENDIDA") return "ASESORA_SUSPENDIDA";
        if(r.Cantidad==0 && c.ValorCatalogo<150000) return "PEDIDO_MINIMO";
        if(c.ValorAPagar>r.Disponible) return "CUPO_INSUFICIENTE";
        return null;
    }
}
