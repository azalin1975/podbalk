#Requires -RunAsAdministrator
# Installeert de TESTversie van de Podbalk-driver. Alleen bedoeld voor een virtuele machine of testcomputer.
# Dit script zet zelf geen beveiliging uit; het stopt als Windows de testhandtekening niet zou accepteren.
$ErrorActionPreference = 'Stop'
$map = Split-Path -Parent $MyInvocation.MyCommand.Path
if ((bcdedit /enum '{current}' | Out-String) -notmatch '(?m)^testsigning\s+(Yes|Ja)') {
    Write-Host 'Deze Windows staat niet in de testmodus en zal de driver niet laden. Er is niets veranderd.' -ForegroundColor Yellow
    exit 1
}
foreach ($bestand in 'podbalk-test.cer', 'podbalkaap.inf', 'podbalkaap.sys', 'podbalkaap.cat') {
    if (-not (Test-Path "$map\$bestand")) {
        Write-Host "$bestand ontbreekt in $map. Pak de zip eerst helemaal uit en start dit script in die map." -ForegroundColor Yellow
        exit 1
    }
}
$certificaat = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList "$map\podbalk-test.cer"
foreach ($naam in 'Root', 'TrustedPublisher') {
    $winkel = New-Object System.Security.Cryptography.X509Certificates.X509Store -ArgumentList $naam, 'LocalMachine'
    $winkel.Open('ReadWrite')
    $winkel.Add($certificaat)
    $winkel.Close()
    if (-not (Test-Path "Cert:\LocalMachine\$naam\$($certificaat.Thumbprint)")) { throw "Het testcertificaat staat niet in $naam." }
    Write-Host "Testcertificaat toegevoegd aan $naam."
}
pnputil /add-driver "$map\podbalkaap.inf" /install
Write-Host "pnputil: code $LASTEXITCODE"
Write-Host ''
Write-Host 'Onderdelen van de AirPods waar de driver bij hoort:'
Get-PnpDevice | Where-Object InstanceId -like 'BTHENUM\{74EC2172*' | Format-List FriendlyName, Status, Problem, InstanceId
