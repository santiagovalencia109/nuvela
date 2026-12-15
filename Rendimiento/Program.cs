using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Contains("--diagnostico"))
{
    using var local = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5080") };
    Console.WriteLine("Diagnostico GET de la demo, sin datos masivos. No acredita el objetivo.");
    var demo = await Medir(local, false, 100, 1043);
    Console.WriteLine(demo.Fila);
    return demo.Errores == 0 ? 0 : 1;
}
var clave = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
if (string.IsNullOrWhiteSpace(clave)) throw new InvalidOperationException("Define MSSQL_SA_PASSWORD o usa rendimiento.ps1");
var nombre = "NuvelaCarga_" + Guid.NewGuid().ToString("N");
var cs = new SqlConnectionStringBuilder {
    DataSource="127.0.0.1,14333", InitialCatalog="master", UserID="sa",
    Password=clave, TrustServerCertificate=true, MaxPoolSize=100
};
await using var master = new SqlConnection(cs.ConnectionString);
await master.OpenAsync();
// Solo se elimina la base si este proceso logro crearla. El nombre no viene del usuario.
await master.ExecuteAsync($"CREATE DATABASE [{nombre}]", commandTimeout:120);
try
{
    Console.WriteLine($"Preparando {nombre}");
    cs.InitialCatalog=nombre;
    await using var app = Servidor.Crear(["--Logging:LogLevel:Default=Warning"], reloj:new RelojCarga());
    app.Configuration["ConnectionStrings:Nuvela"]=cs.ConnectionString;
    await app.Services.GetRequiredService<RepositorioSql>().Inicializar();
    await using var db = new SqlConnection(cs.ConnectionString);
    await db.OpenAsync();
    await db.ExecuteAsync("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DELETE FROM dbo.Pedidos;
        DELETE FROM dbo.Asesoras;
        ;WITH digito(n) AS (SELECT n FROM (VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) AS d(n))
        SELECT TOP(200000) CAST(ROW_NUMBER() OVER(ORDER BY (SELECT NULL))-1 AS int) AS n
        INTO #numeros FROM digito a CROSS JOIN digito b CROSS JOIN digito c
        CROSS JOIN digito d CROSS JOIN digito e CROSS JOIN digito f;
        SELECT n, CONCAT(CASE WHEN n<10000 THEN 'ASE-' ELSE 'SYN-' END,RIGHT('0000'+CONVERT(varchar(5),n%10000),4)) AS codigo
        INTO #personas FROM #numeros WHERE n<18000;
        INSERT dbo.Asesoras(Codigo,Nombre,Ultimos,Zona,Estado,Cupo,Cartera)
        SELECT codigo,'Prueba','0000','NORTE','ACTIVA',5000000,0 FROM #personas;
        INSERT dbo.Pedidos(Asesora,Campana,Fecha,Estado,ValorCatalogo,BaseGanable,Ganancia,ValorAPagar,Cuerpo,Clave,AcumuladoCampana,CupoDisponible)
        SELECT p.codigo,'C18-2026',DATEADD(minute,n.n/18000,CAST('2026-12-12T10:00:00-05:00' AS datetimeoffset)),
          'REGISTRADO',154900,154900,t.tasa,154900*(100-t.tasa)/100,
          '{"Campana":"C18-2026","Lineas":[{"Producto":"P-2077","Cantidad":1}]}',NEWID(),
          k.orden*154900,5000000-CASE WHEN k.orden<=2 THEN k.orden*116175 WHEN k.orden<=5 THEN 232350+(k.orden-2)*108430
          ELSE 557640+(k.orden-5)*100685 END
        FROM #numeros n JOIN #personas p ON p.n=n.n%18000
        CROSS APPLY (SELECT n.n/18000+1 AS orden) k
        CROSS APPLY (SELECT CASE WHEN k.orden<=2 THEN 25 WHEN k.orden<=5 THEN 30 ELSE 35 END AS tasa) t;
        COMMIT;
        UPDATE STATISTICS dbo.Pedidos WITH FULLSCAN;
        """, commandTimeout:180);
    if (await db.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT Asesora) FROM dbo.Pedidos WHERE Campana='C18-2026'")!=18000)
        throw new Exception("Distribucion incorrecta");
    app.Urls.Add("http://127.0.0.1:0");
    await app.StartAsync();
    using var cliente = new HttpClient { BaseAddress=new Uri(app.Urls.Single()), Timeout=TimeSpan.FromSeconds(30) };
    foreach(var post in new[]{false,true})
        if((await Medir(cliente,post,100)).Errores!=0) throw new Exception("Fallo el calentamiento");
    await db.ExecuteAsync("DELETE FROM dbo.Pedidos WHERE Fecha>=@fecha", new {fecha=new RelojCarga().GetUtcNow()});
    if(await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.Pedidos")!=200000) throw new Exception("Volumen incorrecto");
    Console.WriteLine("Midiendo 2000 GET y 2000 POST en fases independientes...");
    var get=await Medir(cliente,false,2000);
    var alta=await Medir(cliente,true,2000);
    await app.StopAsync();
    var total=await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.Pedidos");
    var cumple=get.Errores+alta.Errores==0 && get.P95<=250 && alta.P95<=600 && total==202000;
    var informe=$"""
        # Rendimiento local de Nuvela

        Ejecución {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC · .NET {Environment.Version} · SQL Server {db.ServerVersion} · {Environment.ProcessorCount} procesadores lógicos disponibles.

        Base temporal verificada con 200.000 pedidos y 18.000 asesoras. El formato ASE-#### admite 10.000 códigos. Otras 8.000 cuentas SYN sirven de fondo. Cada fase recorre 2.000 cuentas ASE distintas con 100 clientes concurrentes en bucle cerrado, sin pausa. Se excluyeron 100 solicitudes de calentamiento por ruta y se retiraron las altas de calentamiento.

        | Ruta | Muestras | Errores | Media ms | p95 ms | Meta ms | Solicitudes/s |
        |---|---:|---:|---:|---:|---:|---:|
        {get.Fila}
        {alta.Fila}

        Resultado conjunto **{(cumple?"CUMPLE":"NO CUMPLE")}**. Pedidos finales {total} de 202000 esperados.

        HTTP local con Kestrel y SQL reales en la misma máquina. Reloj comercial fijo antes del cierre. Se mide hasta recibir el cuerpo completo. El p95 usa rango superior sobre todos los intentos, incluidos fallos. Cualquier error invalida la aprobación. El generador comparte proceso con la API. Esta medición separada por ruta no reproduce el tráfico mixto del piloto.
        """;
    Console.WriteLine(informe);
    await File.WriteAllTextAsync("RENDIMIENTO.md",informe);
    return cumple?0:1;
}
finally
{
    SqlConnection.ClearAllPools();
    await master.ExecuteAsync($"DROP DATABASE [{nombre}]",commandTimeout:90);
}

static async Task<(string Fila,int Errores,double P95)> Medir(HttpClient http,bool post,int cantidad,int? demo=null)
{
    var tiempos=new double[cantidad];
    int errores=0, siguiente=-1;
    var inicio=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    async Task Trabajar()
    {
        await inicio.Task;
        while(true)
        {
            int i=Interlocked.Increment(ref siguiente);
            if(i>=cantidad) return;
            var codigo=$"ASE-{(demo ?? (i*7919+37)%10000):D4}";
            using var req=new HttpRequestMessage(post?HttpMethod.Post:HttpMethod.Get,
                post?"/api/v1/pedidos":$"/api/v1/asesoras/{codigo}/campana-vigente");
            req.Headers.Add("X-Asesora-Id",codigo);
            if(post)
            {
                req.Headers.Add("Idempotency-Key",Guid.NewGuid().ToString());
                req.Content=JsonContent.Create(new Solicitud(Comercial.Vigente,[new("P-2077",1)]));
            }
            var t=Stopwatch.GetTimestamp();
            try
            {
                using var resp=await http.SendAsync(req,HttpCompletionOption.ResponseContentRead);
                tiempos[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                using var json=JsonDocument.Parse(await resp.Content.ReadAsByteArrayAsync());
                var body=json.RootElement;
                if((int)resp.StatusCode!=(post?201:200) || (post
                    ?body.GetProperty("valorAPagar").GetInt32()!=100685
                    :body.GetProperty("asesora").GetString()!=codigo ||
                     (demo==null && body.GetProperty("pedidos").GetArrayLength() is not (11 or 12))))
                    throw new InvalidDataException($"HTTP {(int)resp.StatusCode} o contenido inesperado");
            }
            catch(Exception e)
            {
                if(tiempos[i]==0) tiempos[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                if(Interlocked.Increment(ref errores)<=3)Console.Error.WriteLine(e.Message);
            }
        }
    }
    var tareas=Enumerable.Range(0,100).Select(_=>Trabajar()).ToArray();
    var reloj=Stopwatch.StartNew();
    inicio.SetResult();
    await Task.WhenAll(tareas);
    reloj.Stop();
    Array.Sort(tiempos);
    var p95=tiempos[(int)Math.Ceiling(cantidad*0.95)-1];
    return ($"| {(post?"POST":"GET")} | {cantidad} | {errores} | {tiempos.Average():F2} | {p95:F2} | {(post?600:250)} | {cantidad/reloj.Elapsed.TotalSeconds:F1} |",errores,p95);
}
sealed class RelojCarga:TimeProvider
{
    public override DateTimeOffset GetUtcNow()=>new(2026,12,15,17,0,0,TimeSpan.Zero);
}
