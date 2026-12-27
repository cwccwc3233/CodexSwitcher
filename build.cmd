@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 2
if not exist dist mkdir dist
"%CSC%" /nologo /optimize+ /debug- /target:winexe /r:System.Management.dll /resource:sync.py,sync.py /out:dist\CodexSwitcher.exe Switcher.cs
exit /b %errorlevel%
