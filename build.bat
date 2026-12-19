@echo off
echo === Compilando ZIM Play ===
rem O icone viaja no repositorio como texto (zimplay.ico.b64) e e
rem reconstruido aqui, antes de compilar: e ele que aparece no arquivo,
rem na barra de tarefas, no atalho e na janela.
powershell -ExecutionPolicy Bypass -Command "[IO.File]::WriteAllBytes('assets\zimplay.ico', [Convert]::FromBase64String((Get-Content 'assets\zimplay.ico.b64' -Raw)))"
if not exist assets\zimplay.ico echo AVISO: icone nao reconstruido.

set MSBUILD=
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe 2^>nul`) do set MSBUILD=%%i
if not defined MSBUILD set MSBUILD=C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe
if not exist "%MSBUILD%" set MSBUILD=C:\Program Files (x86)\Microsoft Visual Studio\2019\Enterprise\MSBuild\Current\Bin\MSBuild.exe
echo MSBUILD=%MSBUILD%
"%MSBUILD%" ZIMPlay.csproj /p:Configuration=Release /nologo /v:minimal
if errorlevel 1 exit /b 1
copy /y bin\Release\ZIMPlay.exe ZIMPlay.exe
echo ZIMPlay.exe pronto (com icone).

rem === Versao instalavel: instalador bonito com o programa embutido ===
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /out:ZIMPlay-Instalador.exe /win32icon:assets\zimplay.ico /resource:ZIMPlay.exe,ZIMPlay.exe /resource:assets\zimplay.ico,zimplay.ico /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll src\Instalador.cs
if errorlevel 1 echo AVISO: instalador nao compilou.
if exist ZIMPlay-Instalador.exe echo ZIMPlay-Instalador.exe pronto.

rem === Versao portatil: pasta zipada, sem instalar, dados ao lado ===
if exist portatil rmdir /s /q portatil
mkdir portatil
copy /y ZIMPlay.exe portatil\ >nul
copy /y LEIA-ME-PORTATIL.txt portatil\LEIA-ME.txt >nul
echo ZIM Play portatil: mundos e ajustes ficam na pasta ZIMPlay-dados, do lado do programa.> portatil\zimplay-portatil.txt
powershell -ExecutionPolicy Bypass -Command "Compress-Archive -Path 'portatil\*' -DestinationPath 'ZIMPlay-Portatil.zip' -Force"
if exist ZIMPlay-Portatil.zip echo ZIMPlay-Portatil.zip pronto.

powershell -ExecutionPolicy Bypass -File publicar.ps1
echo ZIMPlay.exe pronto e versao publicada.
