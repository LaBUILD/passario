# Monta PassarIO.zip a partir de Programa-PassarIO, sem arquivos de depuração nem logs.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'Programa-PassarIO'
$stage = Join-Path $env:TEMP 'PassarIO-zip'
$dest = Join-Path $stage 'PassarIO'
$zip = Join-Path $root 'PassarIO.zip'

if (-not (Test-Path (Join-Path $src 'PassarIO.exe'))) { throw 'Compile primeiro (Programa-PassarIO\PassarIO.exe não existe).' }
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path $dest | Out-Null

# o programa já sai num único PassarIO.exe; ao lado dele só vão a pasta ShazamIO e o LEIA-ME
# (por garantia, tira qualquer sobra de depuração, bibliotecas de link e o erro.txt local)
Copy-Item -Path (Join-Path $src '*') -Destination $dest -Recurse
Get-ChildItem -Path $dest -Recurse -File |
    Where-Object { $_.Extension -in '.pdb', '.lib' -or $_.Name -like 'DirectML.Debug*' -or $_.Name -eq 'erro.txt' } |
    Remove-Item -Force

$readme = @"
PASSARIO - descobre a música que está tocando no PC

1. Extraia a pasta inteira (não rode de dentro do zip) e abra PassarIO.exe.
   Deixe a pasta ShazamIO ao lado dele: o PassarIO precisa dela.
2. Se o Windows avisar "O Windows protegeu o computador", clique em
   "Mais informações" e depois em "Executar assim mesmo" (o app não é assinado).
3. Na primeira vez, o PassarIO oferece instalar o ShazamIO. Aceite: ele baixa um
   Python portátil só para ele (uns 60 MB, nada é instalado no Windows).
   Quando a janela preta disser "Pronto!", é só tocar no passarinho.
4. Na primeira escuta com diálogo, ele baixa um modelo de IA de 66 MB, uma vez só.

Usa o ShazamIO (github.com/shazamio/ShazamIO), uma biblioteca não oficial do Shazam: pode ficar fora do ar ou
limitar as consultas de vez em quando.

Se der erro, mande o arquivo erro.txt da pasta do programa (ou de %APPDATA%\PassarIO).
"@
Set-Content -Path (Join-Path $dest 'LEIA-ME.txt') -Value $readme -Encoding UTF8
$ingles = @"
PassarIO: find out which song is playing on your PC

1. Extract the whole folder (don't run it from inside the zip) and open PassarIO.exe.
   Keep the ShazamIO folder next to it: PassarIO needs it.
2. If Windows shows "Windows protected your PC", click "More info" and then
   "Run anyway" (the app isn't signed).
3. The first time, PassarIO offers to install ShazamIO. Accept: it downloads a
   portable Python just for itself (about 60 MB, nothing is installed in Windows).
   When the black window says "Done", click the bird to start listening.
4. The first time there's talking over the music, it downloads a 66 MB AI model, only once.

The app follows the Windows language. To change it: Settings > Appearance > Language.

It uses ShazamIO (github.com/shazamio/ShazamIO), an unofficial Shazam library: it may go offline or limit
requests from time to time.

If something fails, send the erro.txt file from the app folder (or from %APPDATA%\PassarIO).
"@
Set-Content -Path (Join-Path $dest 'README.txt') -Value $ingles -Encoding UTF8

# a GPL pede a licença junto do programa
foreach ($f in @{ 'LICENSE' = 'LICENSE.txt'; 'LICENSE-EXCEPTION.md' = 'LICENSE-EXCEPTION.txt'; 'THIRD_PARTY_LICENSES.txt' = 'THIRD_PARTY_LICENSES.txt'; 'THIRD_PARTY_NOTICES.md' = 'THIRD_PARTY_NOTICES.txt'; 'SOURCE.txt' = 'SOURCE.txt' }.GetEnumerator()) {
    Copy-Item (Join-Path $root $f.Key) (Join-Path $dest $f.Value)
}
$fontes = New-Item -ItemType Directory (Join-Path $dest 'fontes-licencas')
Copy-Item (Join-Path $root 'src\Passarinho.App\Assets\Fonts\LICENCA-*.txt') $fontes
if (Test-Path $zip) { Remove-Item $zip -Force }
# avisa se sobrou algo além do esperado (o zip deve ter só o exe, os textos, as licenças e a pasta ShazamIO)
$extra = Get-ChildItem -Path $dest | Where-Object { $_.Name -notin 'PassarIO.exe', 'LEIA-ME.txt', 'README.txt', 'ShazamIO', 'LICENSE.txt', 'LICENSE-EXCEPTION.txt', 'THIRD_PARTY_LICENSES.txt', 'THIRD_PARTY_NOTICES.txt', 'SOURCE.txt', 'fontes-licencas' }
if ($extra) { Write-Host (' Aviso: arquivos extras no zip: ' + (($extra | ForEach-Object Name) -join ', ')) }
Compress-Archive -Path $dest -DestinationPath $zip -CompressionLevel Optimal
Remove-Item $stage -Recurse -Force
$mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host " PassarIO.zip: $mb MB"
