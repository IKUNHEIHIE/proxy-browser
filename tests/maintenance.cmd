@echo off
setlocal
cd /d "%~dp0.."
if not exist .work mkdir .work
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /nowarn:0649 /codepage:65001 /target:exe /main:Maintenance /out:.work\maintenance.exe /r:System.Web.Extensions.dll /r:System.Web.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs tests\Maintenance.cs
if errorlevel 1 exit /b 1
.work\maintenance.exe ".work\maintenance-%RANDOM%-%RANDOM%" %1
exit /b %errorlevel%
