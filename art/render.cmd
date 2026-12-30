@echo off
setlocal
pushd "%~dp0.."
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "MD=%SystemRoot%\System32\WinMetadata"
if not exist dist mkdir dist
"%FX%\csc.exe" /nologo /target:exe /main:Showcase /platform:x64 /optimize+ /codepage:65001 ^
 /out:dist\Showcase.exe /resource:src\Interpolation.hlsl,Interpolation.hlsl ^
 /r:"%FX%\System.Runtime.WindowsRuntime.dll" /r:"%FX%\System.Runtime.dll" ^
 /r:"%MD%\Windows.Graphics.winmd" /r:"%MD%\Windows.Foundation.winmd" ^
 /r:"%MD%\Windows.System.winmd" src\*.cs tests\*.cs art\Showcase.cs
if errorlevel 1 exit /b 1
dist\Showcase.exe
if errorlevel 1 exit /b 1
popd
