@echo off
setlocal
cd /d "%~dp0"
if exist node_modules\esbuild\package.json (
  call npm.cmd run build
  if errorlevel 1 exit /b 1
)
set "TARGET=Proxy Browser.exe"
if /i "%~1"=="release" (
  if not exist dist mkdir dist
  set "TARGET=dist\Proxy Browser.exe"
)
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 1
"%CSC%" /nologo /nowarn:0649 /codepage:65001 /target:winexe /win32icon:assets\proxy-browser.ico /resource:assets\proxy-browser.ico,proxy-browser.ico /optimize+ /out:"%TARGET%" /r:System.Web.Extensions.dll /r:System.Web.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /resource:src\index.html,index.html /resource:src\style.css,style.css /resource:src\app.js,app.js /resource:src\inspect.html,inspect.html src\*.cs
exit /b %errorlevel%


