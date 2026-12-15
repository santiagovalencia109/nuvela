$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
$anterior=$env:MSSQL_SA_PASSWORD
try {
    if (!$anterior) {
        $env:MSSQL_SA_PASSWORD=[System.Net.NetworkCredential]::new('',(Read-Host 'Clave SQL del contenedor de Nuvela' -AsSecureString)).Password
    }
    dotnet run --project Rendimiento -c Release --no-launch-profile
    if ($LASTEXITCODE) { throw 'La prueba fallo o no cumplio las metas. Revisa la salida.' }
} finally {
    $env:MSSQL_SA_PASSWORD=$anterior
    Pop-Location
}
