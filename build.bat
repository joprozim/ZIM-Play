@echo off
echo === Compilando ZIM Play ===
set MSBUILD=
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe 2^>nul`) do set MSBUILD=%%i
if not defined MSBUILD set MSBUILD=C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe
if not exist "%MSBUILD%" set MSBUILD=C:\Program Files (x86)\Microsoft Visual Studio\2019\Enterprise\MSBuild\Current\Bin\MSBuild.exe
echo MSBUILD=%MSBUILD%
"%MSBUILD%" ZIMPlay.csproj /p:Configuration=Release /nologo /v:minimal
if errorlevel 1 exit /b 1
copy /y bin\Release\ZIMPlay.exe ZIMPlay.exe
echo ZIMPlay.exe pronto.

powershell -ExecutionPolicy Bypass -File publicar.ps1
echo ZIMPlay.exe pronto e versao publicada.
