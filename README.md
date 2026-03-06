# RoslynMcpTool

MCP-сервер для AI-ассистентов (Claude Code, Claude Desktop, Codex), предоставляющий полный доступ к возможностям Microsoft Roslyn: анализ, навигация, рефакторинг и миграция .NET проектов.

Ключевая особенность — **одновременная работа с проектами разных версий .NET** (от .NET Core 2.2 до .NET 10) через мультипроцессную архитектуру с изоляцией SDK.

## Возможности

### Управление Solution
- **Загрузка Solution/Project** — открытие `.sln` и `.csproj` файлов через MSBuildWorkspace
- **Список проектов** — просмотр всех проектов с TFM, зависимостями и NuGet-пакетами
- **Статус SDK** — информация об установленных .NET SDK и запущенных Worker-процессах

### Анализ кода
- **Диагностика** — ошибки и предупреждения компиляции (Roslyn Diagnostics)
- **Валидация файла** — проверка отдельного `.cs` файла на ошибки

### Навигация по коду
- **Find References** — поиск всех использований символа по всему Solution
- **Go to Definition** — переход к определению типа/метода/свойства
- **Find Implementations** — поиск реализаций интерфейса или переопределений метода
- **Get Members** — список всех членов типа (методы, свойства, поля)
- **Search Symbols** — поиск символов по имени с поддержкой wildcard-паттернов

### Рефакторинг
- **Rename** — переименование символа по всему Solution с обновлением всех ссылок

### Миграция между версиями .NET
- **Analyze Portability** — анализ совместимости типа при переносе между проектами разных версий
- **Transfer Code** — перенос типа с автоматическим понижением синтаксиса C#
- **Downgrade Syntax** — понижение версии синтаксиса C# (C# 13 -> C# 8):
  - `record` -> `class` с конструктором и свойствами
  - `init` accessor -> `set`
  - File-scoped namespace -> блочный namespace
  - Primary constructor -> явный конструктор с полями
  - `is not null` -> `!= null`
  - `global using` -> обычный `using`
  - Raw string literals -> verbatim strings
- **API Compatibility Check** — проверка использования API, отсутствующих в целевой версии .NET

## Архитектура

```
                    stdio (JSON-RPC)
  Claude Code  <=====================>  Dispatcher (net9.0)
  Claude Desktop                         |
  Codex                                  |   Named Pipes (IPC)
                                         |
                          +--------------+---------------+
                          |              |               |
                       Worker         Worker          Worker
                       SDK 9          SDK 3.1         SDK 10
                      (net9.0)       (net9.0)        (net9.0)
                          |              |               |
                      MSBuild        MSBuild          MSBuild
                      Roslyn         Roslyn           Roslyn
                      Workspace      Workspace        Workspace
```

### Почему мультипроцессная архитектура?

`MSBuildLocator.RegisterInstance()` блокирует версию SDK на весь процесс.
Если загрузить SDK 9.0 — загрузить SDK 3.1 в том же процессе уже невозможно.

Решение: каждая версия SDK работает в отдельном Worker-процессе.
Dispatcher управляет пулом Worker-процессов и маршрутизирует команды.

### Компоненты

```
RoslynMcpTool.sln
│
├── src/
│   ├── RoslynMcp.Contracts/          # netstandard2.0
│   │   ├── IPC/                      # Протокол обмена
│   │   │   ├── IpcMessage.cs         # Конверт сообщения (Ping/Pong/Request/Response)
│   │   │   ├── IpcProtocol.cs        # Length-prefixed binary framing
│   │   │   ├── WorkerRequest.cs      # DTO запроса к Worker
│   │   │   └── WorkerResponse.cs     # DTO ответа от Worker
│   │   ├── Models/                   # Модели данных
│   │   │   ├── CodeFragment.cs       # Фрагмент кода для миграции
│   │   │   ├── DiagnosticInfo.cs     # Ошибка/предупреждение компиляции
│   │   │   ├── PortabilityReport.cs  # Отчёт совместимости
│   │   │   ├── ProjectInfo.cs        # Информация о проекте
│   │   │   ├── SolutionMetadata.cs   # Метаданные Solution
│   │   │   ├── SymbolInfo.cs         # Информация о символе
│   │   │   ├── MemberInfo.cs         # Член типа
│   │   │   └── FilePosition.cs       # Позиция в файле
│   │   └── Constants/
│   │       ├── WorkerCommands.cs     # 20 команд Worker'а
│   │       └── ToolNames.cs          # 15 имён MCP-инструментов
│   │
│   ├── RoslynMcp.Worker/             # net9.0, Exe
│   │   ├── Program.cs               # Точка входа, парсинг аргументов
│   │   ├── SdkBootstrapper.cs        # MSBuildLocator initialization
│   │   ├── WorkerHost.cs            # Named Pipe сервер, message loop
│   │   ├── CommandDispatcher.cs      # Маршрутизация команд -> обработчики
│   │   ├── Services/
│   │   │   └── WorkspaceManager.cs   # MSBuildWorkspace lifecycle, кэш Compilation
│   │   ├── Handlers/
│   │   │   ├── SolutionHandler.cs    # load_solution, load_project, unload
│   │   │   ├── AnalysisHandler.cs    # get_diagnostics, validate_file
│   │   │   ├── NavigationHandler.cs  # find_references, go_to_definition, ...
│   │   │   ├── RefactoringHandler.cs # rename (Roslyn Renamer API)
│   │   │   └── MigrationHandler.cs   # extract_type, check_compatibility, downgrade
│   │   └── Migration/
│   │       ├── SyntaxDowngrader.cs    # CSharpSyntaxRewriter: C# 13 -> C# 8
│   │       ├── ApiCompatibilityChecker.cs  # База знаний .NET API совместимости
│   │       └── TypeExtractor.cs       # Извлечение типа со всеми зависимостями
│   │
│   └── RoslynMcp.Dispatcher/         # net9.0, Exe
│       ├── Program.cs               # MCP stdio сервер (ModelContextProtocol SDK)
│       ├── Config/
│       │   └── DispatcherConfig.cs    # Конфигурация (пути, таймауты)
│       ├── Routing/
│       │   ├── SdkVersionResolver.cs  # TFM -> SDK version -> путь к SDK
│       │   ├── WorkerProcessManager.cs # Пул Worker-процессов
│       │   └── WorkerProxy.cs         # Обёртка над одним Worker-процессом
│       └── McpTools/
│           ├── SolutionTools.cs       # roslyn_load_solution, list_projects, sdk_status
│           ├── AnalysisTools.cs       # roslyn_get_diagnostics, validate_file
│           ├── NavigationTools.cs     # roslyn_find_references, go_to_definition, ...
│           ├── RefactoringTools.cs    # roslyn_rename
│           └── MigrationTools.cs      # roslyn_analyze_portability, transfer_code, ...
│
└── tests/
    └── RoslynMcp.Tests/               # net9.0
        ├── IpcProtocolTests.cs        # Тесты IPC round-trip
        ├── SdkVersionResolverTests.cs # Тесты SDK discovery и TFM маппинга
        ├── SyntaxDowngraderTests.cs   # Тесты даунгрейда синтаксиса C#
        ├── WorkerIntegrationTests.cs  # Запуск реального Worker, Named Pipe
        └── RealProjectTests.cs        # Тесты на реальных .NET проектах
```

### IPC-протокол

Обмен между Dispatcher и Worker — через Named Pipes с length-prefixed binary framing:

```
[4 bytes: message length (little-endian)] [UTF-8 JSON payload]
```

Типы сообщений: `Ping`, `Pong`, `Request`, `Response`, `Error`, `Shutdown`.

### Workflow загрузки Solution

```
Claude: "Загрузи E:\Repos\yanao\vis-9-api\vis-api.sln"
  │
  ▼
Dispatcher: roslyn_load_solution
  │
  ├─ SdkVersionResolver.ParseTargetFramework("vis-api.csproj")
  │   └─ Читает <TargetFramework>net9.0</TargetFramework> из XML
  │
  ├─ SdkVersionResolver.TfmToSdkMajor("net9.0") -> "9"
  │
  ├─ WorkerProcessManager.GetWorkerAsync("net9.0")
  │   ├─ FindSdkPath("9") -> "C:\Program Files\dotnet\sdk\9.0.306"
  │   ├─ Запуск: dotnet exec Worker.dll --pipe-name "worker-9-abc" --sdk-path "..."
  │   ├─ Worker: MSBuildLocator.RegisterInstance(sdk9)
  │   └─ Dispatcher: Connect Named Pipe, Ping -> Pong
  │
  ├─ WorkerProxy.SendCommandAsync(load_solution, "vis-api.sln")
  │   ├─ Worker: MSBuildWorkspace.OpenSolutionAsync(...)
  │   └─ Worker: return { projects: [...], metadata: {...} }
  │
  └─ Claude получает список проектов с TFM, NuGet-пакетами, файлами
```

### Workflow миграции кода

```
Claude: "Перенеси OrderService из vis-9-api в vis-4-yanao"
  │
  ▼
Dispatcher: roslyn_transfer_code
  │
  ├─ 1. extract_type_with_deps (Worker SDK 9)
  │   ├─ Загружает vis-9-api в MSBuildWorkspace
  │   ├─ Находит OrderService через SemanticModel
  │   ├─ Извлекает исходный код + зависимости + using'и
  │   └─ Обнаруживает C# фичи: record, init, file-scoped namespace
  │
  ├─ 2. downgrade_syntax (Worker SDK 9)
  │   ├─ SyntaxDowngrader (CSharpSyntaxRewriter)
  │   ├─ record OrderDto -> class OrderDto { get; set; ctor; }
  │   ├─ init -> set
  │   ├─ file-scoped namespace -> block namespace
  │   └─ is not null -> != null
  │
  └─ 3. Claude получает адаптированный код C# 8 для вставки в vis-4-yanao
```

## Установка с нуля

### Предварительные требования

- **Windows 10/11** (Named Pipes — Windows API)
- **.NET SDK 9.0+** — для сборки Dispatcher и Worker
- **Git** — для клонирования репозитория

Дополнительные SDK (для анализа проектов на этих версиях):
- .NET SDK 3.1 — для анализа проектов netcoreapp3.1
- .NET SDK 5.0, 6.0, 7.0 — опционально

### Шаг 1. Установка .NET SDK

Скачайте и установите нужные SDK с https://dotnet.microsoft.com/download

```powershell
# Проверка установленных SDK
dotnet --list-sdks
```

Минимально необходимо: **SDK 9.0.x** (для сборки и запуска).
Для анализа проектов на старых версиях .NET установите соответствующие SDK.

### Шаг 2. Клонирование и сборка

```bash
git clone <repository-url> E:\Repos\mcp\roslyn
cd E:\Repos\mcp\roslyn

# Сборка всего Solution
dotnet build RoslynMcpTool.sln

# Запуск тестов
dotnet test
```

После сборки появятся:
- `src/RoslynMcp.Dispatcher/bin/Debug/net9.0/RoslynMcp.Dispatcher.dll`
- `src/RoslynMcp.Worker/bin/Debug/net9.0/RoslynMcp.Worker.dll`

### Шаг 3. Проверка работоспособности

```bash
# Ручной запуск Dispatcher (Ctrl+C для остановки)
test-dispatcher.cmd
```

В консоли должно появиться:
```
[Dispatcher] Starting MCP Roslyn Tool...
[Dispatcher] Worker DLL: ...\RoslynMcp.Worker.dll
[Dispatcher] Found N SDKs:
  - 3.1.426
  - 8.0.202
  - 9.0.306
[Dispatcher] MCP server starting on stdio...
```

## Подключение к Claude Code

### Вариант A: Конфигурация для конкретного проекта

Создайте файл `.mcp.json` в корне вашего рабочего каталога:

```json
{
  "mcpServers": {
    "roslyn-mcp": {
      "command": "dotnet",
      "args": [
        "exec",
        "E:\\Repos\\mcp\\roslyn\\src\\RoslynMcp.Dispatcher\\bin\\Debug\\net9.0\\RoslynMcp.Dispatcher.dll"
      ],
      "env": {
        "DOTNET_ROOT": "C:\\Program Files\\dotnet"
      }
    }
  }
}
```

Claude Code автоматически подхватит MCP-сервер при работе в этом каталоге.

### Вариант B: Глобальная конфигурация Claude Code

Добавьте MCP-сервер в глобальные настройки Claude Code:

```bash
claude mcp add roslyn-mcp -- dotnet exec "E:\Repos\mcp\roslyn\src\RoslynMcp.Dispatcher\bin\Debug\net9.0\RoslynMcp.Dispatcher.dll"
```

Или вручную отредактируйте `~/.claude/settings.json`:

```json
{
  "mcpServers": {
    "roslyn-mcp": {
      "command": "dotnet",
      "args": [
        "exec",
        "E:\\Repos\\mcp\\roslyn\\src\\RoslynMcp.Dispatcher\\bin\\Debug\\net9.0\\RoslynMcp.Dispatcher.dll"
      ],
      "env": {
        "DOTNET_ROOT": "C:\\Program Files\\dotnet"
      }
    }
  }
}
```

### Проверка подключения в Claude Code

После настройки в Claude Code появятся MCP-инструменты. Проверьте:

```
> /mcp
```

Должен отобразиться сервер `roslyn-mcp` со списком инструментов.

## Подключение к Claude Desktop

Отредактируйте файл конфигурации Claude Desktop:

**Путь (стандартная установка):**
```
%APPDATA%\Claude\claude_desktop_config.json
```

**Путь (MSIX-установка):**
```
%LOCALAPPDATA%\Packages\Claude_<id>\LocalCache\Roaming\Claude\claude_desktop_config.json
```

Добавьте секцию `mcpServers`:

```json
{
  "mcpServers": {
    "roslyn-mcp": {
      "command": "dotnet",
      "args": [
        "exec",
        "E:\\Repos\\mcp\\roslyn\\src\\RoslynMcp.Dispatcher\\bin\\Debug\\net9.0\\RoslynMcp.Dispatcher.dll"
      ],
      "env": {
        "DOTNET_ROOT": "C:\\Program Files\\dotnet",
        "ROSLYN_MCP_LOG_LEVEL": "Information",
        "ROSLYN_MCP_WORKER_TIMEOUT": "120000"
      }
    }
  }
}
```

После сохранения **перезапустите Claude Desktop** (закройте через трей -> Exit, подождите 5 секунд, запустите заново).

## Подключение к Codex (OpenAI)

Codex CLI поддерживает MCP-серверы через конфигурацию `~/.codex/config.json` (или `codex.json` в проекте).

### Вариант A: Глобальная конфигурация Codex

Создайте или отредактируйте `~/.codex/config.json`:

```json
{
  "mcpServers": {
    "roslyn-mcp": {
      "command": "dotnet",
      "args": [
        "exec",
        "E:\\Repos\\mcp\\roslyn\\src\\RoslynMcp.Dispatcher\\bin\\Debug\\net9.0\\RoslynMcp.Dispatcher.dll"
      ],
      "env": {
        "DOTNET_ROOT": "C:\\Program Files\\dotnet"
      }
    }
  }
}
```

### Вариант B: Конфигурация для проекта

Создайте `codex.json` в корне рабочего проекта:

```json
{
  "mcpServers": {
    "roslyn-mcp": {
      "command": "dotnet",
      "args": [
        "exec",
        "E:\\Repos\\mcp\\roslyn\\src\\RoslynMcp.Dispatcher\\bin\\Debug\\net9.0\\RoslynMcp.Dispatcher.dll"
      ],
      "env": {
        "DOTNET_ROOT": "C:\\Program Files\\dotnet"
      }
    }
  }
}
```

> **Примечание:** Codex поддерживает MCP stdio-серверы так же, как Claude Code. Конфигурация идентична — меняется только расположение файла настроек. Формат конфигурации MCP-серверов стандартизирован и одинаков для всех клиентов.

## MCP-инструменты

| Инструмент | Описание |
|---|---|
| `roslyn_load_solution` | Загрузить `.sln` или `.csproj` |
| `roslyn_list_projects` | Список проектов в загруженном Solution |
| `roslyn_sdk_status` | Установленные SDK и запущенные Worker-процессы |
| `roslyn_get_diagnostics` | Ошибки и предупреждения компиляции |
| `roslyn_validate_file` | Проверить отдельный `.cs` файл |
| `roslyn_find_references` | Найти все использования символа |
| `roslyn_go_to_definition` | Перейти к определению символа |
| `roslyn_find_implementations` | Найти реализации интерфейса/метода |
| `roslyn_get_members` | Получить список членов типа |
| `roslyn_search_symbols` | Поиск символов по имени (wildcard) |
| `roslyn_rename` | Переименовать символ по всему Solution |
| `roslyn_analyze_portability` | Анализ совместимости при миграции |
| `roslyn_transfer_code` | Перенос типа с адаптацией синтаксиса |
| `roslyn_downgrade_syntax` | Понижение версии синтаксиса C# |

## Как Claude использует MCP-инструменты

Явно просить Claude использовать Roslyn MCP **не нужно**. Claude автоматически вызывает MCP-инструменты, когда считает их релевантными запросу. Решение принимается на основе описаний инструментов (атрибутов `[Description(...)]` в `McpTools/*.cs`).

### Когда Claude будет использовать Roslyn MCP

Claude видит список из 14 инструментов с их описаниями и вызовет их, если запрос семантически совпадает.

**Прямые попадания** — сработает почти наверняка:
- "Загрузи solution vis-9-api и покажи проекты"
- "Найди все использования класса OrderService"
- "Какие ошибки компиляции в проекте?"
- "Переименуй метод GetData в FetchData"
- "Покажи все члены класса UserController"
- "Проанализируй совместимость при переносе из net9 в netcoreapp3.1"

**Косвенные попадания** — скорее всего сработает:
- "Что реализует этот интерфейс?" -> `roslyn_find_implementations`
- "Где определён этот тип?" -> `roslyn_go_to_definition`
- "Проект компилируется?" -> `roslyn_get_diagnostics`

### Когда Claude не будет использовать Roslyn MCP

- **Чтение/редактирование файлов** — Claude использует встроенные инструменты (`Read`, `Edit`), а не Roslyn. Для простого "покажи файл Program.cs" MCP не нужен.
- **Вопросы общего характера** — "что такое dependency injection?" не триггерит MCP.
- **Если Solution не загружен** — большинство инструментов требуют предварительного вызова `roslyn_load_solution`. Claude может не догадаться сделать это первым шагом.

### Как повысить вероятность использования

Единственное, на что стоит обратить внимание — **первая загрузка**. Claude не знает, какой Solution открыть, пока вы не скажете. После загрузки всё работает автоматически.

Хорошая практика — начать сессию с:

```
Загрузи solution E:\Repos\yanao\vis-9-api\vis-api.sln
```

После этого запросы вроде "найди ошибки", "покажи ссылки на OrderService" будут автоматически вызывать MCP-инструменты без каких-либо подсказок.

### Как убедиться, что MCP подключен

В Claude Desktop после перезапуска вы увидите иконку MCP (молоток) рядом с полем ввода. Нажав на неё, можно увидеть список доступных инструментов от `roslyn-mcp`.

В Claude Code выполните команду `/mcp` — должен отобразиться сервер `roslyn-mcp` со списком инструментов.

## Переменные окружения

| Переменная | По умолчанию | Описание |
|---|---|---|
| `DOTNET_ROOT` | `C:\Program Files\dotnet` | Корень установки .NET |
| `ROSLYN_MCP_LOG_LEVEL` | `Information` | Уровень логирования (`Debug`, `Information`, `Warning`) |
| `ROSLYN_MCP_WORKER_TIMEOUT` | `120000` | Таймаут команды Worker в мс |

## Устранение неполадок

| Проблема | Решение |
|---|---|
| Claude не видит MCP-сервер | Проверьте JSON-синтаксис конфигурации, перезапустите клиент |
| Worker не запускается | Проверьте путь к Worker DLL: `ls src/RoslynMcp.Worker/bin/Debug/net9.0/` |
| MSBuild не находит SDK | Проверьте `dotnet --list-sdks` и переменную `DOTNET_ROOT` |
| Timeout при LoadSolution | Увеличьте `ROSLYN_MCP_WORKER_TIMEOUT` до `180000` (3 мин) |
| `Connection closed` | Запустите Dispatcher вручную через `test-dispatcher.cmd` и смотрите логи |
| Ошибки NuGet-восстановления | Добавьте `--source https://api.nuget.org/v3/index.json` к команде сборки |

### Логи

- **Claude Desktop:** `%APPDATA%\Claude\logs\`
- **Dispatcher:** stderr (видно при запуске через `test-dispatcher.cmd`)
- **Worker:** stderr (перенаправляется в Dispatcher)

## Технический стек

- **C# / .NET 9.0** — Dispatcher
- **C# / .NET 9.0** — Worker
- **.NET Standard 2.0** — Contracts (максимальная совместимость)
- **Microsoft.CodeAnalysis (Roslyn) 4.12.0** — анализ кода, SemanticModel, SyntaxRewriter
- **Microsoft.Build.Locator 1.7.8** — привязка к конкретному SDK
- **ModelContextProtocol 1.0.0** — MCP SDK для .NET
- **Named Pipes** — IPC между Dispatcher и Worker
- **xUnit 2.9.3** — тестирование

## Лицензия

MIT
