@echo off
chcp 65001 >nul
title Compilando o PassarIO
cd /d "%~dp0"

echo.
echo  === PassarIO: compilando ===
echo.

where dotnet >nul 2>nul
if errorlevel 1 goto instalar
dotnet --list-sdks | findstr /r /c:"^8\." /c:"^9\." /c:"^10\." >nul
if errorlevel 1 goto instalar
goto compilar

:instalar
echo  O .NET 8 SDK nao foi encontrado. Vou instalar pelo winget (precisa de internet).
echo.
winget install --id Microsoft.DotNet.SDK.8 -e --accept-source-agreements --accept-package-agreements
if errorlevel 1 (
  echo.
  echo  Nao consegui instalar automaticamente.
  echo  Baixe e instale o ".NET 8 SDK" em https://dotnet.microsoft.com/download/dotnet/8.0
  echo  e rode este arquivo de novo.
  pause
  exit /b 1
)
set "PATH=%PATH%;%ProgramFiles%\dotnet"

:compilar
echo  Compilando (a primeira vez demora um pouco)...
echo.
rem --self-contained: o .NET vai junto, quem receber nao precisa instalar nada
rem PublishSingleFile: tudo dentro do PassarIO.exe; ao lado dele so fica a pasta ShazamIO
if exist "Programa-PassarIO" rmdir /s /q "Programa-PassarIO"
dotnet publish "src\Passarinho.App\Passarinho.App.csproj" -c Release -o "Programa-PassarIO" --nologo --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if errorlevel 1 (
  echo.
  echo  Deu erro na compilacao. Copie as mensagens acima e guarde para diagnostico.
  pause
  exit /b 1
)

echo.
echo  Montando PassarIO.zip para enviar (so o necessario)...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0empacotar-passario.ps1"
if errorlevel 1 echo  Nao consegui montar o zip, mas o programa compilou.

echo.
echo  Pronto! O programa esta em: %cd%\Programa-PassarIO\PassarIO.exe
echo  Para enviar a alguem: %cd%\PassarIO.zip
echo.
start "" "%cd%\Programa-PassarIO\PassarIO.exe"
pause
