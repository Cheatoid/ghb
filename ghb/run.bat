@echo off
cd /d "%~dp0"
echo Building...
dotnet build
echo.
echo Running ghb...
dotnet run -- %*
