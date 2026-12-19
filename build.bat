@echo off
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe

rem Bibliotecas de compactacao nao ficam na pasta do compilador:
rem procura nas Reference Assemblies (v4.8, v4.7.2, v4.6.2, v4.5.2, v4.5)
set REF=
for %%V in (v4.8 v4.7.2 v4.7.1 v4.7 v4.6.2 v4.6.1 v4.6 v4.5.2 v4.5.1 v4.5) do (
  if not defined REF if exist "%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\%%V\System.IO.Compression.dll" set REF=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\%%V
)
if not defined REF if exist "%ProgramFiles%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\System.IO.Compression.dll" set REF=%ProgramFiles%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8

if defined REF (
  "%CSC%" /nologo /target:winexe /optimize+ /out:ZIMPlay.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:"%REF%\System.Web.Extensions.dll" /reference:"%REF%\System.IO.Compression.dll" /reference:"%REF%\System.IO.Compression.FileSystem.dll" src\Program.cs
) else (
  "%CSC%" /nologo /target:winexe /optimize+ /out:ZIMPlay.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll src\Program.cs
)
if errorlevel 1 exit /b 1
echo ZIMPlay.exe pronto.
