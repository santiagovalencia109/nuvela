Casos.Bordes();
await Casos.Contrato();
Console.WriteLine("OK dominio y contrato HTTP en memoria");
if (args.Contains("--sql"))
{
    await Integracion.Ejecutar();
    Console.WriteLine("OK persistencia y concurrencia SQL");
}