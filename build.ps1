# Windows PowerShell 5.1+ or PowerShell 7 on x64 Windows.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\packaging\Compiler.ps1"

Push-Location -LiteralPath $PSScriptRoot
try {
    [System.IO.Directory]::CreateDirectory("$PSScriptRoot\dist") | Out-Null
    $sources = Get-ChildItem -LiteralPath src -Recurse -File -Filter *.cs |
        Sort-Object FullName | ForEach-Object { $_.FullName }
    $common = @('/target:winexe', '/win32icon:src\App.ico', '/resource:src\App.ico,App.ico')
    $app = $common + @(
        '/main:DeskRestore.Program', '/win32manifest:src\app.manifest',
        '/resource:src\Main.xaml,Main.xaml', '/out:dist\DeskRestore.exe'
    )
    Invoke-FrameworkCompiler -Options $app -Files $sources

    $setup = $common + @(
        '/win32manifest:packaging\setup.manifest', '/resource:packaging\Setup.xaml,Setup.xaml',
        '/resource:dist\DeskRestore.exe,Payload', '/out:dist\DeskRestore-Setup.exe'
    )
    Invoke-FrameworkCompiler -Options $setup -Files 'packaging\Setup.cs'
    Write-Host 'Built dist\DeskRestore.exe and dist\DeskRestore-Setup.exe'
}
finally { Pop-Location }
