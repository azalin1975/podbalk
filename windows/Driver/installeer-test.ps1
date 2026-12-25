#Requires -RunAsAdministrator
# Installeert de TESTversie van de Podbalk-driver. Alleen bedoeld voor een virtuele machine of testcomputer.
# Dit script zet zelf geen beveiliging uit; het stopt als Windows de testhandtekening niet zou accepteren.
$ErrorActionPreference = 'Stop'
$map = Split-Path -Parent $MyInvocation.MyCommand.Path
if ((bcdedit /enum '{current}' | Out-String) -notmatch '(?m)^testsigning\s+(Yes|Ja)') {
    Write-Host 'Deze Windows staat niet in de testmodus en zal de driver niet laden. Er is niets veranderd.' -ForegroundColor Yellow
    exit 1
}
foreach ($winkel in 'Root', 'TrustedPublisher') {
    certutil -addstore $winkel "$map\podbalk-test.cer" | Out-Null
    if ($LASTEXITCODE) { throw 'Het testcertificaat kon niet worden toegevoegd.' }
}
pnputil /add-driver "$map\podbalkaap.inf" /install
Write-Host ''
Write-Host 'Onderdelen van de AirPods waar de driver bij hoort:'
Get-PnpDevice | Where-Object InstanceId -like 'BTHENUM\{74EC2172*' | Format-List FriendlyName, Status, Problem, InstanceId
