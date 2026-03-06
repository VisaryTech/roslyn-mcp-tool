# RoslynMcpTool — MCP Roslyn Server

## Что это
MCP-сервер для Claude Desktop, предоставляющий Roslyn-анализ .NET проектов.
Поддерживает .NET Core 2.2, 3.1, 5, 7, 8, 9, 10 одновременно.

## Архитектура
- **Dispatcher** (net9.0) — MCP stdio сервер, видимый Claude Desktop
- **Worker** (net9.0) — дочерний процесс с привязкой к конкретному SDK
- **Contracts** (netstandard2.0) — общие модели и IPC-протокол

Каждая версия SDK запускается в отдельном Worker-процессе (MSBuildLocator блокирует SDK на процесс).

## Сборка
```bash
dotnet build RoslynMcpTool.sln
```

## Тесты
```bash
dotnet test
```

## Конфигурация Claude Desktop
Файл: `%APPDATA%\Claude\claude_desktop_config.json`
Добавить `roslyn-mcp` в `mcpServers` с путём к Dispatcher DLL.

## Реальные проекты
- `E:\Repos\yanao\vis-9-api` — .NET 9 (источник)
- `E:\Repos\yanao\vis-4-yanao` — .NET Core 3.1 (приёмник)
