using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Dapper;

public static class Integracion
{
    public static async Task Ejecutar()
    {
        var nombre = "NuvelaTest_" + Guid.NewGuid().ToString("N");
        var cs = new SqlConnectionStringBuilder {
            DataSource="127.0.0.1,14333", InitialCatalog=nombre, UserID="sa", Pooling=false,
            Password=Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD")
                ?? throw new InvalidOperationException("Define MSSQL_SA_PASSWORD y levanta compose"),
            TrustServerCertificate=true
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["ConnectionStrings:Nuvela"]=cs.ConnectionString
        }).Build();
        var reloj=new Casos.Reloj();
        var repo=new RepositorioSql(config,reloj);
        cs.InitialCatalog="master";
        await using var master=new SqlConnection(cs.ConnectionString);
        await master.OpenAsync();
        try
        {
            await repo.Inicializar();
            await repo.Inicializar();
            var servicio=new Pedidos(repo,reloj);
            // ASE-2210 dispone de 293925. Cada pedido cuesta 216860.
            var solicitud=new Solicitud(Comercial.Vigente,[new("P-2077",2)]);
            Task<Resultado> Enviar()=>servicio.Enviar("ASE-2210",Guid.NewGuid(),solicitud);
            var resultados=await Task.WhenAll(Enviar(),Enviar());
            var h=await repo.Consultar("ASE-2210");
            if(resultados.Count(r=>r.Pedido!=null)!=1 ||
                resultados.Count(r=>r.Error=="CUPO_INSUFICIENTE")!=1 ||
                h?.Saldo.Disponible!=77065 || h.Pedidos.Length!=2)
                throw new Exception("Conflicto de cupo");
            await Casos.Contrato(repo,reloj);
            if((await repo.Consultar("ASE-4518"))?.Pedidos.Length!=2)
                throw new Exception("Se duplicó el reintento");
        }
        finally
        {
            // El identificador se genera localmente y nunca procede de una solicitud.
            await master.ExecuteAsync($"DROP DATABASE IF EXISTS [{nombre}]");
        }
    }
}