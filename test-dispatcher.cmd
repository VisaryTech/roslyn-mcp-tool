@echo off
echo Starting MCP Roslyn Dispatcher...
echo Logs will appear in stderr (this console).
echo MCP protocol on stdout (invisible).
echo Press Ctrl+C to stop.
echo.
set DOTNET_ROOT=C:\Program Files\dotnet
set ROSLYN_MCP_LOG_LEVEL=Debug
dotnet exec "%~dp0src\RoslynMcp.Dispatcher\bin\Debug\net9.0\RoslynMcp.Dispatcher.dll"
