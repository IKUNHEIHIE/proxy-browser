@echo off
setlocal
cd /d "%~dp0.."
if not exist .work mkdir .work
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /nowarn:0649 /codepage:65001 /target:exe /main:Privacy19 /out:.work\privacy19.exe /r:System.Web.Extensions.dll /r:System.Web.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs tests\Privacy19.cs
if errorlevel 1 exit /b 1
.work\privacy19.exe %*
exit /b %errorlevel%
