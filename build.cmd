@echo off
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [X] csc.exe not found
  exit /b 1
)
echo Compiler: %CSC%
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
  /out:"%~dp0PunctGuard.exe" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  "%~dp0src\PunctGuard.cs"
if errorlevel 1 (
  echo.
  echo [X] BUILD FAILED
  exit /b 1
)
echo.
echo [OK] BUILD SUCCEEDED
endlocal
