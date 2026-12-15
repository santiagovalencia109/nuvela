public class PruebasPedidos
{
    [Fact] public void LimitesComerciales() => Casos.Bordes();
    [Fact] public Task ContratoHttp() => Casos.Contrato();
    [Fact, Trait("Categoria","Sql")] public Task PersistenciaYConcurrencia() => Integracion.Ejecutar();
}