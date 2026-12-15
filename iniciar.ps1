[CmdletBinding()]
param([switch]$Simulador, [switch]$SinNavegador)
$ErrorActionPreference = 'Stop'
$base = 'http://127.0.0.1:5173/'
$api = 'http://127.0.0.1:5080/'
$ruta = 'api/v1/asesoras/ASE-1043/campana-vigente'
$claveAnterior = $env:MSSQL_SA_PASSWORD
$procesos = @()

function Test-NuvelaResumen([string]$Direccion) {
    try {
        $r = Invoke-RestMethod -Uri ($Direccion + $ruta) -Headers @{'X-Asesora-Id'='ASE-1043'} -TimeoutSec 4 -MaximumRedirection 0
        return ($r.asesora -eq 'ASE-1043' -and $r.campana -eq 'C18-2026')
    } catch { return $false }
}
function Test-NuvelaCliente {
    try {
        $r = Invoke-WebRequest -UseBasicParsing -Uri $base -TimeoutSec 3 -MaximumRedirection 0
        return ($r.Content.Contains('Nuvela') -and $r.Content.Contains('/@vite/client') -and $r.Content.Contains('simular=1'))
    } catch { return $false }
}
function Assert-NuvelaPuerto([int]$Puerto) {
    $tcp = New-Object System.Net.Sockets.TcpClient
    try {
        try { $tcp.Connect('127.0.0.1',$Puerto) } catch [System.Net.Sockets.SocketException] { return }
        throw "El puerto $Puerto esta ocupado y no responde como Nuvela. Revisa el proceso antes de continuar."
    } finally { $tcp.Dispose() }
}
function Start-NuvelaServicio($Nombre,$Ejecutable,$Argumentos,$Carpeta) {
    $log = Join-Path $env:TEMP "nuvela-$Nombre-$PID"
    Write-Host "Iniciando $Nombre. Registros en $log.log y $log.err"
    Start-Process -FilePath $Ejecutable -ArgumentList $Argumentos -WorkingDirectory $Carpeta -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.err"
}
function Wait-NuvelaServicio($Proceso,[scriptblock]$Comprobar) {
    $limite = (Get-Date).AddSeconds(60)
    do {
        if ($Proceso.HasExited) { throw 'El proceso termino antes de iniciar. Consulta los registros indicados.' }
        if (& $Comprobar) { return }
        Start-Sleep -Milliseconds 600
    } while ((Get-Date) -lt $limite)
    throw 'El servicio no respondio en 60 segundos. Revisa los registros indicados.'
}
Push-Location $PSScriptRoot
try {
    Remove-Item Env:MSSQL_SA_PASSWORD -ErrorAction SilentlyContinue
    $clienteListo = Test-NuvelaCliente
    $apiLista = $Simulador -or (Test-NuvelaResumen $api)
    if (!$clienteListo) {
        Assert-NuvelaPuerto 5173
        foreach ($cmd in 'node','pnpm') { if (!(Get-Command $cmd -ErrorAction SilentlyContinue)) { throw "Instala $cmd segun README.md" } }
        if ([int](node -p "process.versions.node.split('.')[0]") -lt 24) { throw 'Instala Node 24 o superior.' }
    }
    if (!$apiLista) {
        Assert-NuvelaPuerto 5080
        foreach ($cmd in 'docker','dotnet') { if (!(Get-Command $cmd -ErrorAction SilentlyContinue)) { throw "Instala $cmd segun README.md" } }
        if (!(dotnet --list-sdks | Select-String '^10\.')) { throw 'Instala el SDK de .NET 10.' }
        $motor = docker info --format '{{.OSType}}'
        if ($LASTEXITCODE -ne 0 -or $motor -ne 'linux') { throw 'Abre Docker Desktop en modo Linux y verifica el acceso al motor.' }
        docker compose version
        if ($LASTEXITCODE) { throw 'Se requiere Docker Compose.' }
        dotnet restore Tests
        if ($LASTEXITCODE) { throw 'Fallo la restauracion de NuGet.' }
        dotnet build Api --no-restore -c Debug
        if ($LASTEXITCODE) { throw 'Fallo la compilacion de la API.' }
    }
    if (!$clienteListo) {
        pnpm --dir Cliente install --frozen-lockfile
        if ($LASTEXITCODE) { throw 'Fallo la instalacion de dependencias del cliente.' }
    }
    if (!$apiLista) {
        $env:MSSQL_SA_PASSWORD = $claveAnterior
        if (!$env:MSSQL_SA_PASSWORD) {
            $env:MSSQL_SA_PASSWORD = [System.Net.NetworkCredential]::new('',(Read-Host 'Clave SQL local (usa la misma si ya existe el volumen)' -AsSecureString)).Password
        }
        $clave = $env:MSSQL_SA_PASSWORD
        $tipos = @('[A-Z]','[a-z]','[0-9]','[^a-zA-Z0-9]' | Where-Object { $clave -cmatch $_ })
        if ($clave.Length -lt 8 -or $tipos.Count -lt 3) { throw 'Clave SQL insuficiente. Usa al menos 12 caracteres combinando mayusculas, minusculas, numeros y simbolos.' }
        docker compose up -d --wait --wait-timeout 150
        if ($LASTEXITCODE) { throw 'SQL no esta listo. Revisa docker compose logs --tail 30 sql y la clave del volumen.' }
        $servidor = Start-NuvelaServicio 'api' 'dotnet' 'bin/Debug/net10.0/Api.dll --urls http://127.0.0.1:5080' (Join-Path $PSScriptRoot Api)
        $procesos += $servidor
        Remove-Item Env:MSSQL_SA_PASSWORD
        Wait-NuvelaServicio $servidor { Test-NuvelaResumen $api }
    }
    if (!$clienteListo) {
        $vite = Start-NuvelaServicio 'vite' 'node' 'node_modules/vite/bin/vite.js --strictPort' (Join-Path $PSScriptRoot Cliente)
        $procesos += $vite
        Wait-NuvelaServicio $vite { Test-NuvelaCliente }
    }
    if (!$Simulador -and !(Test-NuvelaResumen $base)) { throw 'Vite no pudo consultar el resumen de la API.' }
    $url = if ($Simulador) { $base+'?simular=1' } else { $base }
    Write-Host "Nuvela disponible en $url"
    if (!$SinNavegador) { Start-Process -FilePath $url }
    if ($procesos.Count) {
        Write-Host 'Mantiene los servicios activos. Pulsa Ctrl+C para cerrar los que inicio este script. SQL conserva sus datos.'
        while ($true) {
            Start-Sleep -Seconds 2
            foreach ($proceso in $procesos) { if ($proceso.HasExited) { throw 'Un servicio termino. Consulta sus registros.' } }
        }
    } else { Write-Host 'Se reutilizaron los servicios existentes.' }
} finally {
    foreach ($proceso in $procesos) { if (!$proceso.HasExited) { $proceso.Kill() } }
    $env:MSSQL_SA_PASSWORD = $claveAnterior
    Pop-Location
}
