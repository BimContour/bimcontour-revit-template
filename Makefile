REVIT ?= 22

# Счётчик dev-сборок (файл .devstamp, gitignored): каждая Debug-сборка получает уникальный
# AssemblyVersion (см. Directory.Build.props), поэтому свежезагруженная через Addin Manager DLL
# имеет другую identity, чем уже загруженная в процесс Revit — итерироваться можно без рестарта
# Revit. Release/CI штамп не использует. Инкремент — на этапе разбора Makefile, одной
# PowerShell-командой без $-переменных: рецепты тогда свободны от shell-синтаксиса и работают
# одинаково из sh и из cmd (PowerShell).
DEV_STAMP := $(shell powershell -NoProfile -Command "Set-Content .devstamp (((Get-Content .devstamp -Raw -ErrorAction SilentlyContinue) -as [int]) % 65534 + 1); (Get-Content .devstamp -Raw).Trim()")

SLN = BimContour.Revit.slnx
ICON_SERVICE = tooling/icon-service/IconService.csproj
REVIT_TESTS = tests/BimContour.Revit.Sample.Tests/BimContour.Revit.Sample.Tests.csproj
XAML_LINT = node tooling/xaml-pack-uri-lint/xaml-pack-uri-lint.mjs
CJK_LINT = node tooling/cjk-lint/cjk-lint.mjs

.DEFAULT_GOAL := build
.PHONY: build deploy seal test test-revit icons format format-check lint-xaml lint-cjk

test: ## Run the platform and MCP Core tests
	dotnet test tests/BimContour.Revit.Mcp.Core.Tests/BimContour.Revit.Mcp.Core.Tests.csproj -c Debug
	dotnet test tests/BimContour.Revit.ParameterChecker.Core.Tests/BimContour.Revit.ParameterChecker.Core.Tests.csproj -c Debug
	dotnet test tests/BimContour.Revit.Sample.Core.Tests/BimContour.Revit.Sample.Core.Tests.csproj -c Debug
	dotnet test tests/BimContour.Revit.Ui.Core.Tests/BimContour.Revit.Ui.Core.Tests.csproj -c Debug

build: ## Собрать солюшен без деплоя и запуска Revit
	dotnet build $(SLN) -c Debug.R$(REVIT) -p:PublishAddin=false -p:LaunchRevit=false -p:DevStamp=$(DEV_STAMP)

deploy: ## Собрать и задеплоить host в Addins (версионный деплой, без запуска Revit)
	dotnet build $(SLN) -c Debug.R$(REVIT) -p:LaunchRevit=false -p:DevStamp=$(DEV_STAMP)

seal: ## Запечатать модули в единые DLL (Release-сборка + ILRepack, как шаг CI)
	dotnet build src/BimContour.Revit.Host/BimContour.Revit.Host.csproj -c Release.R$(REVIT) -p:LaunchRevit=false -p:DeployAddin=false
	powershell -NoProfile -ExecutionPolicy Bypass -File tooling/seal/seal-modules.ps1 \
		-PublishDir "src/BimContour.Revit.Host/bin/Release.R$(REVIT)/publish/BimContour.Revit.Host" \
		-RevitVersion "20$(REVIT)"

test-revit: ## Тесты внутри Revit
	dotnet test $(REVIT_TESTS) -c Debug.R$(REVIT)

icons: ## Найти/сгенерировать иконки плагинов из open-source набора (mdi), лениво
	dotnet run --project $(ICON_SERVICE) -- --root .

format: ## Отформатировать код (dotnet format: whitespace + style + analyzers)
	dotnet format $(SLN)

format-check: ## Проверить, что код отформатирован (гейт CI)
	dotnet format $(SLN) --verify-no-changes --no-restore

lint-xaml: ## Проверить XAML/CS: нет абсолютных pack-URI на сборки модулей
	$(XAML_LINT)

lint-cjk: ## Проверить src: нет китайских строковых литералов (портированный код MCP)
	$(CJK_LINT)
