# Compila o app com o retratista e fotografa (ou usa) todas as telas, com dados de teste.
# Ex.: tests\Retrato\retratar.ps1 -Tema Horizon -Parte larga      -Parte uso clica e escuta de verdade, sem consultar serviço nenhum
param([string]$Tema = 'Waves', [ValidateSet('estreita', 'larga', 'mini', 'uso', 'apresentacao')][string]$Parte = 'estreita', [switch]$SemCompilar, [ValidateSet('pt', 'en')][string]$Idioma = 'pt')
$env:RETRATO_IDIOMA = $Idioma
$ErrorActionPreference = 'Stop'
$raiz = Split-Path (Split-Path $PSScriptRoot)
$t = Join-Path $env:TEMP 'retrato-PassarIO'
$saida = Join-Path $t ("$Tema-$Parte" + $(if ($Idioma -eq 'en') { '-en' }))
if (-not $SemCompilar) { dotnet build "$raiz\src\Passarinho.App\Passarinho.App.csproj" --nologo -v q "-p:Retrato=$PSScriptRoot\Retrato.cs" "-p:IntermediateOutputPath=$t\obj\" "-p:OutputPath=$t\app\"
if ($LASTEXITCODE) { throw 'Não compilou.' } }
Remove-Item (Join-Path $saida 'retrato.txt') -ErrorAction SilentlyContinue
Start-Process "$t\app\PassarIO.exe" -ArgumentList '--retrato', "`"$saida`"", $Tema, $Parte -Wait
Get-Content (Join-Path $saida 'retrato.txt') -Encoding UTF8
Write-Host "Imagens em $saida"
