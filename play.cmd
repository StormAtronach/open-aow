@echo off
cd /d "%~dp0"
dotnet run -c Release --project src/Aow -- %*
exit /b %ERRORLEVEL%
