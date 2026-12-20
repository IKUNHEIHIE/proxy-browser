@echo off
setlocal
cd /d "%~dp0.."
if not exist .work mkdir .work
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /nowarn:0649 /codepage:65001 /target:exe /main:TrayTest /out:.work\tray.exe /r:System.Web.Extensions.dll /r:System.Web.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /resource:assets\proxy-browser.ico,proxy-browser.ico /resource:src\index.html,index.html /resource:src\style.css,style.css /resource:src\app.js,app.js src\*.cs tests\Tray.cs
if errorlevel 1 exit /b 1
.work\tray.exe %1
exit /b %errorlevel%
