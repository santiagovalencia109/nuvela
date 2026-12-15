using Dapper;
using Microsoft.Data.SqlClient;
using System.Text.Json;

public class RepositorioSql(IConfiguration config, TimeProvider reloj) : IRepositorio
{
    readonly string conexion = config.GetConnectionString("Nuvela") ?? new SqlConnectionStringBuilder {
        DataSource = "127.0.0.1,14333", InitialCatalog = "Nuvela", UserID = "sa",
        Password = config["MSSQL_SA_PASSWORD"] ?? throw new InvalidOperationException("Define MSSQL_SA_PASSWORD"),
        TrustServerCertificate = true
    }.ConnectionString;

    public async Task Inicializar()
    {
        var master = new SqlConnectionStringBuilder(conexion);
        var nombre = master.InitialCatalog;
        master.InitialCatalog = "master";
        await using var db = new SqlConnection(master.ConnectionString);
        await db.OpenAsync();
        await db.ExecuteAsync("""
            IF DB_ID(@nombre) IS NULL
            BEGIN
                DECLARE @sql nvarchar(300) = N'CREATE DATABASE ' + QUOTENAME(@nombre);
                EXEC (@sql);
            END
            """, new { nombre });
        db.ChangeDatabase(nombre);
        await using var tx = await db.BeginTransactionAsync();
        await db.ExecuteAsync("""
            IF OBJECT_ID('dbo.Asesoras') IS NULL
            BEGIN
                CREATE TABLE dbo.Asesoras(
                    Codigo nvarchar(8) PRIMARY KEY, Nombre nvarchar(100) NOT NULL,
                    Ultimos nvarchar(4) NOT NULL, Zona nvarchar(10) NOT NULL,
                    Estado nvarchar(12) NOT NULL, Cupo int NOT NULL, Cartera int NOT NULL);
                CREATE TABLE dbo.Pedidos(
                    Numero int IDENTITY(50003,1) PRIMARY KEY,
                    Asesora nvarchar(8) NOT NULL REFERENCES dbo.Asesoras(Codigo),
                    Campana nvarchar(10) NOT NULL, Fecha datetimeoffset NOT NULL,
                    Estado nvarchar(12) NOT NULL, ValorCatalogo int NOT NULL,
                    BaseGanable int NOT NULL, Ganancia int NOT NULL, ValorAPagar int NOT NULL,
                    Cuerpo nvarchar(max) NOT NULL CHECK(ISJSON(Cuerpo)=1),
                    Clave uniqueidentifier NULL, AcumuladoCampana int NULL, CupoDisponible int NULL);
                CREATE INDEX IX_Historial ON dbo.Pedidos(Asesora,Campana,Numero)
                    INCLUDE(Fecha,Estado,ValorCatalogo,BaseGanable,Ganancia,ValorAPagar);
                CREATE UNIQUE INDEX UX_Clave ON dbo.Pedidos(Asesora,Clave) WHERE Clave IS NOT NULL;
                INSERT dbo.Asesoras VALUES
                    ('ASE-1043',N'Luz Marina Ocampo','2880','NORTE','ACTIVA',1200000,178275),
                    ('ASE-2210',N'Yeimy Patricia Rojas','8214','NORTE','ACTIVA',600000,0),
                    ('ASE-3377',N'Gloria Inés Mejía','0417','CENTRO','SUSPENDIDA',800000,95000),
                    ('ASE-4518',N'Daniela Ospina Cárdenas','9031','NORTE','ACTIVA',900000,0);
                SET IDENTITY_INSERT dbo.Pedidos ON;
                INSERT dbo.Pedidos(Numero,Asesora,Campana,Fecha,Estado,ValorCatalogo,BaseGanable,Ganancia,ValorAPagar,Cuerpo) VALUES
                (48812,'ASE-1043','C17-2026','2026-11-20T09:05:00-05:00','FACTURADO',237700,237700,25,178275,
                '{"Campana":"C17-2026","Lineas":[{"Producto":"P-2034","Cantidad":1},{"Producto":"P-4002","Cantidad":1},{"Producto":"P-1021","Cantidad":1}]}'),
                (50001,'ASE-1043','C18-2026','2026-12-12T10:20:00-05:00','REGISTRADO',382600,292700,25,279425,
                '{"Campana":"C18-2026","Lineas":[{"Producto":"P-2034","Cantidad":2},{"Producto":"P-1021","Cantidad":1},{"Producto":"P-3105","Cantidad":1}]}'),
                (50002,'ASE-2210','C18-2026','2026-12-13T16:45:00-05:00','REGISTRADO',421500,221700,25,306075,
                '{"Campana":"C18-2026","Lineas":[{"Producto":"P-4150","Cantidad":2},{"Producto":"P-2034","Cantidad":1},{"Producto":"P-1188","Cantidad":2}]}');
                SET IDENTITY_INSERT dbo.Pedidos OFF;
            END
            """, transaction: tx);
        await tx.CommitAsync();
    }

    const string Totales = """
        SELECT COALESCE(SUM(CASE WHEN Campana=@campana THEN BaseGanable ELSE 0 END),0) Acumulado,
               @disponible - COALESCE(SUM(CASE WHEN Estado='REGISTRADO' THEN ValorAPagar ELSE 0 END),0) Disponible,
               COUNT(CASE WHEN Campana=@campana THEN 1 END) Cantidad
        FROM dbo.Pedidos WHERE Asesora=@codigo;
        """;

    public async Task<Historial?> Consultar(string codigo)
    {
        await using var db = new SqlConnection(conexion);
        using var filas = await db.QueryMultipleAsync("""
            SELECT Codigo,Nombre,Ultimos,Zona,Estado,Cupo,Cartera FROM dbo.Asesoras WHERE Codigo=@codigo;
            SELECT CONCAT('PED-',Numero) Id, Fecha,ValorCatalogo,Ganancia,ValorAPagar,BaseGanable,Campana,Estado
            FROM dbo.Pedidos WHERE Asesora=@codigo AND (Campana=@campana OR Estado='REGISTRADO')
            ORDER BY Numero DESC;
            """, new { codigo, campana = Comercial.Vigente });
        var a = await filas.ReadSingleOrDefaultAsync<Asesora>();
        if (a == null) return null;
        var todos = (await filas.ReadAsync<Fila>()).ToArray();
        var actuales = todos.Where(p => p.Campana == Comercial.Vigente).ToArray();
        var disponible = a.Cupo - a.Cartera - todos.Where(p => p.Estado == "REGISTRADO").Sum(p => p.ValorAPagar);
        return new(a, actuales.Select(p => new Pedido(p.Id,p.Fecha,p.ValorCatalogo,p.Ganancia,p.ValorAPagar)).ToArray(),
            new(actuales.Sum(p => p.BaseGanable), disponible, actuales.Length));
    }

    record Fila(string Id, DateTimeOffset Fecha,int ValorCatalogo,int Ganancia,int ValorAPagar,
        int BaseGanable,string Campana,string Estado);

    public async Task<Resultado> Registrar(string codigo, Guid clave, Solicitud solicitud,
        Func<Asesora, Resumen, Reintento?, Resultado> decidir)
    {
        await using var db = new SqlConnection(conexion);
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        var a = await db.QuerySingleOrDefaultAsync<Asesora>("""
            SELECT Codigo,Nombre,Ultimos,Zona,Estado,Cupo,Cartera
            FROM dbo.Asesoras WITH(UPDLOCK) WHERE Codigo=@codigo
            """, new { codigo }, tx);
        if (a == null) return Resultado.Fallo("ACCESO_DENEGADO");
        var parametros = new { codigo, clave, campana = Comercial.Vigente, disponible = a.Cupo - a.Cartera };
        using var datos = await db.QueryMultipleAsync(Totales + """
            SELECT Cuerpo, CONCAT('PED-',Numero) Id, Estado, ValorCatalogo, Ganancia, ValorAPagar,
                AcumuladoCampana, CupoDisponible FROM dbo.Pedidos WHERE Asesora=@codigo AND Clave=@clave;
            """, parametros, tx);
        var saldo = await datos.ReadSingleAsync<Resumen>();
        var anterior = await datos.ReadSingleOrDefaultAsync();
        Reintento? previo = anterior == null ? null : new((string)anterior.Cuerpo,
            new((string)anterior.Id, (string)anterior.Estado, (int)anterior.ValorCatalogo,
                (int)anterior.Ganancia, (int)anterior.ValorAPagar, (int)anterior.AcumuladoCampana,
                (int)anterior.CupoDisponible));
        var resultado = decidir(a, saldo, previo);
        if (previo != null || resultado.Pedido is not Registro p) return resultado;
        var numero = await db.QuerySingleAsync<int>("""
            INSERT dbo.Pedidos(Asesora,Campana,Fecha,Estado,ValorCatalogo,BaseGanable,Ganancia,
                ValorAPagar,Cuerpo,Clave,AcumuladoCampana,CupoDisponible)
            OUTPUT INSERTED.Numero
            VALUES(@codigo,@Campana,@fecha,@Estado,@ValorCatalogo,@baseGanable,@Ganancia,
                @ValorAPagar,@cuerpo,@clave,@AcumuladoCampana,@CupoDisponible)
            """, new { codigo, solicitud.Campana, fecha = reloj.GetUtcNow().ToOffset(Comercial.Colombia),
                p.Estado, p.ValorCatalogo, baseGanable = p.AcumuladoCampana - saldo.Acumulado,
                p.Ganancia, p.ValorAPagar, cuerpo = JsonSerializer.Serialize(solicitud), clave,
                p.AcumuladoCampana, p.CupoDisponible }, tx);
        await tx.CommitAsync();
        return new(p with { Id = $"PED-{numero}" }, null);
    }
}