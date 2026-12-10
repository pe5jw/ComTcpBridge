@echo off
rem Builds ComTcpBridge.exe (requires the .NET SDK on Windows; the project targets .NET 8)
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
if errorlevel 1 (
  echo.
  echo Build FAILED.
  echo If the error says access to publish\ComTcpBridge.exe is denied, ComTcpBridge is still running:
  echo exit it from the tray menu first ^(or run: Stop-Process -Name ComTcpBridge -Force in an admin PowerShell^).
  pause
  exit /b 1
)
echo.
echo Done: publish\ComTcpBridge.exe
pause
