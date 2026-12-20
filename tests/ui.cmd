@echo off
setlocal
cd /d "%~dp0.."
if exist node_modules\esbuild\package.json (
  call npm.cmd run build
  if errorlevel 1 exit /b 1
)
if not exist .work mkdir .work
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /nowarn:0649 /codepage:65001 /target:exe /main:UiTest /out:.work\ui.exe /r:System.Web.Extensions.dll /r:System.Web.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /resource:assets\proxy-browser.ico,proxy-browser.ico /resource:src\index.html,index.html /resource:src\style.css,style.css /resource:src\app.js,app.js src\*.cs tests\UI.cs
if errorlevel 1 exit /b 1
.work\ui.exe %1
exit /b %errorlevel%
