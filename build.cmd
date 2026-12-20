@echo off
setlocal
cd /d "%~dp0"
dotnet run --project Tests\Tests.csproj -c Release
if errorlevel 1 exit /b 1
dotnet publish Overspot\Overspot.csproj -r win-x64 -c Release --self-contained true -o publish
if errorlevel 1 exit /b 1
echo Created publish\Overspot.exe
