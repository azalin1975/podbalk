#Requires -RunAsAdministrator
# Verwijdert de testdriver en het testcertificaat weer.
foreach ($pakket in Get-WindowsDriver -Online | Where-Object OriginalFileName -like '*\podbalkaap.inf') {
    pnputil /delete-driver $pakket.Driver /uninstall /force
}
foreach ($winkel in 'Root', 'TrustedPublisher') {
    Get-ChildItem "Cert:\LocalMachine\$winkel" | Where-Object Subject -eq 'CN=Podbalk TEST' | Remove-Item
}
Write-Host 'Klaar. Zet de testmodus uit met: bcdedit /set testsigning off'
