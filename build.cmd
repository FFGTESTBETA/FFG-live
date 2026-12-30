@echo off
setlocal
pushd "%~dp0"
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "MD=%SystemRoot%\System32\WinMetadata"
if not exist "%FX%\csc.exe" goto missing
if not exist "%MD%\Windows.Graphics.winmd" goto missing
if not exist dist mkdir dist
"%FX%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 ^
 /out:dist\FFG-Live.exe /win32manifest:src\app.manifest /win32icon:art\FFG.ico ^
 /resource:src\Interpolation.hlsl,Interpolation.hlsl ^
 /r:"%FX%\System.Runtime.WindowsRuntime.dll" /r:"%FX%\System.Runtime.dll" ^
 /r:"%MD%\Windows.Graphics.winmd" /r:"%MD%\Windows.Foundation.winmd" ^
 /r:"%MD%\Windows.System.winmd" src\*.cs tests\*.cs
if errorlevel 1 goto failed
echo Built dist\FFG-Live.exe
popd
exit /b 0
:missing
echo Requires 64-bit Windows with .NET Framework 4.8 and Windows Runtime metadata.
:failed
popd
exit /b 1
