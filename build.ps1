$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet run --project ChequeNegar.Checks -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Core checks failed.' }
    dotnet publish ChequeNegar.App -c Release -r win-x64 --self-contained true -o artifacts/windows
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    $p = Start-Process artifacts/windows/ChequeNegar.exe -ArgumentList '--self-test','artifacts/smoke' -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw 'Windows smoke checks failed. See artifacts/smoke/result.txt.' }
    Get-FileHash artifacts/windows/ChequeNegar.exe -Algorithm SHA256
} finally { Pop-Location }
