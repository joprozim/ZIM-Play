@echo off
echo === Diagnostico ZIM Play ===
echo WINDIR=%WINDIR%
set PF86=%ProgramFiles(x86)%
echo PF86=%PF86%
dir "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
dir "%PF86%\Reference Assemblies\Microsoft\Framework\.NETFramework"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
echo CSC=%CSC%
set REF=
for %%V in (v4.8 v4.7.2 v4.7.1 v4.7 v4.6.2 v4.6.1 v4.6 v4.5.2 v4.5.1 v4.5) do call :testar_ref %%V
echo REF=%REF%
if defined REF goto compilar_ref
"%CSC%" /nologo /target:winexe /optimize+ /out:ZIMPlay.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll src\Program.cs
goto fim
:compilar_ref
"%CSC%" /nologo /target:winexe /optimize+ /out:ZIMPlay.exe /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:"%REF%\System.Web.Extensions.dll" /reference:"%REF%\System.IO.Compression.dll" /reference:"%REF%\System.IO.Compression.FileSystem.dll" src\Program.cs
:fim
if errorlevel 1 exit /b 1
echo ZIMPlay.exe pronto.
exit /b 0
:testar_ref
if defined REF goto :eof
if exist "%PF86%\Reference Assemblies\Microsoft\Framework\.NETFramework\%1\System.IO.Compression.dll" set REF=%PF86%\Reference Assemblies\Microsoft\Framework\.NETFramework\%1
goto :eof
