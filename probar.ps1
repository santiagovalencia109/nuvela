$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet test Tests
    if ($LASTEXITCODE) { throw 'Falló la suite del servidor' }
    pnpm --dir Cliente run verificar
    if ($LASTEXITCODE) { throw 'Falló la suite del cliente' }
} finally {
    Pop-Location
}
