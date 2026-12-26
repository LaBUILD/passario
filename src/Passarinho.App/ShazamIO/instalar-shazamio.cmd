@echo off
setlocal DisableDelayedExpansion
chcp 65001 >nul
cd /d "%~dp0"
rem o app passa "en" quando esta em ingles
if /i "%~1"=="en" goto ingles
set "TIT=Instalar ShazamIO"
set "M0==== Instalando o ShazamIO (Python portatil) ==="
set "M1=Pasta"
set "M2=Baixando o Python portatil (cerca de 11 MB)..."
set "M3=Preparando o instalador de bibliotecas (pip)..."
set "M4=Instalando o ShazamIO..."
set "M5=Conferindo..."
set "M6=Pronto! Volte ao programa e toque em Atualizar status (ou ja pode escutar)."
set "M7=Esta janela fecha sozinha em 10 segundos."
set "M8=Nao deu certo. Confira a internet e as mensagens acima, e rode de novo (botao Instalar/Reparar nas configuracoes)."
set "M9=Se continuar, apague esta pasta e tente outra vez"
goto textos
:ingles
set "TIT=Install ShazamIO"
set "M0==== Installing ShazamIO (portable Python) ==="
set "M1=Folder"
set "M2=Downloading portable Python (about 11 MB)..."
set "M3=Setting up the library installer (pip)..."
set "M4=Installing ShazamIO..."
set "M5=Checking..."
set "M6=Done. Go back to the app and click Refresh status (or just start listening)."
set "M7=This window closes by itself in 10 seconds."
set "M8=It did not work. Check your internet and the messages above, then run it again (Install/Repair button in Settings)."
set "M9=If it keeps failing, delete this folder and try again"
:textos
title %TIT%

rem Python portatil so para o Passarinho/PassarIO: nao instala nada no Windows e nao mexe no Python que voce ja tiver.
set "PYVER=3.12.10"
set "DEST=%LOCALAPPDATA%\Passarinho\shazamio-python"
set "PY=%DEST%\python.exe"
set "TMPZIP=%TEMP%\passarinho-python-%PYVER%.zip"
set "GETPIP=%TEMP%\passarinho-get-pip.py"

echo.
echo  %M0%
echo  %M1%: %DEST%
echo.

if exist "%DEST%\ready-0.9.0" del /q "%DEST%\ready-0.9.0"

if exist "%PY%" goto pip

echo  1/4  %M2%
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; Invoke-WebRequest -UseBasicParsing 'https://www.python.org/ftp/python/%PYVER%/python-%PYVER%-embed-amd64.zip' -OutFile '%TMPZIP%'"
if errorlevel 1 goto failed
if not exist "%TMPZIP%" goto failed
powershell -NoProfile -ExecutionPolicy Bypass -Command "Expand-Archive -LiteralPath '%TMPZIP%' -DestinationPath '%DEST%' -Force"
if errorlevel 1 goto failed
del /q "%TMPZIP%" >nul 2>nul
rem liga o "import site" do Python portatil, para ele enxergar as bibliotecas instaladas
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -LiteralPath '%DEST%' -Filter 'python*._pth' | ForEach-Object { $t = Get-Content -LiteralPath $_.FullName; $t = $t -replace '^#\s*import site','import site'; if (-not ($t -contains 'Lib\site-packages')) { $t += 'Lib\site-packages' }; Set-Content -LiteralPath $_.FullName -Value $t -Encoding ASCII }"
if errorlevel 1 goto failed
if not exist "%PY%" goto failed

:pip
"%PY%" -m pip --version >nul 2>nul
if not errorlevel 1 goto libs
echo  2/4  %M3%
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; Invoke-WebRequest -UseBasicParsing 'https://bootstrap.pypa.io/get-pip.py' -OutFile '%GETPIP%'"
if errorlevel 1 goto failed
"%PY%" "%GETPIP%" --no-warn-script-location --disable-pip-version-check
if errorlevel 1 goto failed
del /q "%GETPIP%" >nul 2>nul

:libs
echo  3/4  %M4%
"%PY%" -m pip install --disable-pip-version-check --no-warn-script-location --prefer-binary -r "%~dp0requirements.txt"
if errorlevel 1 goto failed

echo  4/4  %M5%
"%PY%" "%~dp0recognize.py" --check
if errorlevel 1 goto failed
>"%DEST%\ready-0.9.0" echo ready
if errorlevel 1 goto failed

echo.
echo  %M6%
echo  %M7%
timeout /t 10 >nul
exit /b 0

:failed
echo.
echo  %M8%
echo  %M9%: %DEST%
pause
exit /b 1
