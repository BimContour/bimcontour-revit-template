namespace BimContour.Revit.Host.Dashboard;

/// <summary>Localized labels of the developer dashboard (Revit session language).</summary>
internal sealed class DeveloperDashboardText
{
    private readonly bool _russian;

    public DeveloperDashboardText(bool russian)
    {
        _russian = russian;
    }

    private string T(string russian, string english) => _russian ? russian : english;

    public string WindowTitle => T("Панель разработчика", "Developer dashboard");
    public string Refresh => T("Обновить", "Refresh");
    public string Subtitle => T("Загруженные сборки, горячая перезагрузка и диагностика текущего сеанса Revit.",
        "Loaded builds, hot reload and diagnostics of the current Revit session.");

    public string TabOverview => T("Обзор", "Overview");
    public string TabModules => T("Модули", "Modules");
    public string TabFailures => T("Ошибки загрузки", "Load failures");
    public string TabWindows => T("Окна", "Windows");
    public string TabLogs => T("Журналы", "Logs");

    public string HostSection => T("Сборка хоста", "Host build");
    public string TimingSection => T("Время запуска", "Startup timing");
    public string ReloadSection => T("Горячая перезагрузка", "Hot reload");
    public string RestartSection => T("Когда нужен перезапуск Revit", "When Revit must be restarted");

    public string HostVersion => T("Версия", "Version");
    public string HostAssemblyVersion => T("Версия сборки", "Assembly version");
    public string HostLocation => T("Расположение", "Location");
    public string HostStarted => T("Запуск хоста", "Host started");
    public string PluginsDiscovered => T("Модули обнаружены", "Plugin assemblies scanned");
    public string RibbonReady => T("Лента хоста готова", "Host ribbon ready");
    public string UiDelivered => T("UIApplication передан модулям", "UIApplication delivered");
    public string StartupCompleted => T("Запуск завершён", "Startup completed");
    public string NotYet => T("ожидается", "pending");
    public string DeployMode => T("Режим развёртывания", "Deployment");
    public string VersionedMode => T("Отладочная сборка с версиями (горячая перезагрузка включена)",
        "Versioned Debug deploy (hot reload enabled)");
    public string FlatMode => T("Плоская сборка Release или локальная сборка (горячая перезагрузка недоступна)",
        "Flat Release or local build (hot reload unavailable)");
    public string DeployRoot => T("Корень развёртываний", "Deploy root");
    public string LoadedFrom => T("Запущенная папка", "Running host folder");
    public string NewestDeployment => T("Более новое развёртывание", "Newer deployment");
    public string LoadedModules => T("Загружено модулей", "Loaded modules");
    public string OpenWindows => T("Открыто окон", "Registered windows");
    public string RecordedFailures => T("Записано ошибок", "Recorded failures");
    public string NoNewerDeployment => T("нет", "none");
    public string None => "—";

    public string RestartHintVersioned =>
        T("Переоткройте модуль его кнопкой на ленте — загрузится самая свежая сборка из папки развёртывания. Перезапустите Revit после изменения хоста, Platform, Abstractions, HotReload.Core, регистрации существующей кнопки ленты или файлов сборки (props, targets, csproj, slnx). Неудачная сборка не заменяет работающую: продолжайте пользоваться прежней версией.",
            "Reopen a module from its ribbon button to load the newest build from the deploy folder. Restart Revit after changing the host, Platform, Abstractions, HotReload.Core, an existing ribbon registration or build files (props, targets, csproj, slnx). A failed build never replaces the working one: keep using the previous build until it is fixed.");
    public string RestartHintNewer =>
        T("В дереве развёртываний есть папка новее запущенного хоста. Код модулей подхватывается при повторном открытии с ленты; если менялись хост, Platform, Abstractions, HotReload.Core или регистрация существующей кнопки — перезапустите Revit.",
            "A deploy folder newer than the running host exists. Module code is picked up when reopened from its ribbon button; restart Revit if the host, Platform, Abstractions, HotReload.Core or an existing ribbon registration changed.");
    public string RestartHintRelease =>
        T("Это плоская сборка без горячей перезагрузки. Чтобы загрузить новую версию, закройте Revit, разверните или установите её и запустите Revit снова.",
            "This is a flat build without hot reload. Close Revit, deploy or install the new build and start Revit again to load it.");

    public string ColumnModule => T("Модуль", "Module");
    public string ColumnState => T("Состояние", "State");
    public string ColumnLoadedStamp => T("Загружено", "Loaded");
    public string ColumnLatestStamp => T("Последняя", "Latest");
    public string ColumnUpdate => T("Актуальность", "Build status");
    public string ColumnAssemblyVersion => T("Версия", "Version");
    public string ColumnLocation => T("Загруженный DLL", "Loaded DLL");
    public string ColumnAction => T("Команда", "Command");
    public string RunButton => T("Запустить", "Run");

    public string StateStartup => T("Загружен при старте", "Loaded at startup");
    public string StateHotReloaded => T("Горячая перезагрузка", "Hot-reloaded");
    public string StateNewModule => T("Новый модуль сеанса", "Loaded as new module");
    public string StatePending => T("Ожидает загрузки", "Pending load");
    public string StateStartupFailed => T("Сбой запуска", "Startup failed");

    public string UpdateCurrent => T("Актуальная", "Current");
    public string UpdateReady => T("Доступно обновление — откройте модуль с ленты", "Update ready — reopen from the ribbon");
    public string UpdateDisabled => T("Горячая перезагрузка отключена", "Hot reload is off");
    public string UpdatePending => T("Ещё не загружен", "Not loaded yet");
    public string UpdateStartupFailed => T("Сначала исправьте ошибку запуска", "Resolve the startup failure");

    public string StampRelease => T("release", "release");
    public string StampLocal => T("локальная", "local");
    public string StampPending => T("—", "—");

    public string RunHintEligible => T("Выполнить команду модуля в контексте Revit API. Используется та же точка входа HotCommand, что и у кнопки на ленте.",
        "Run the module command in a valid Revit API context. It uses the same HotCommand entry point as the ribbon button.");
    public string RunHintPending => T("Модуль ещё не загружен.", "The module is not loaded yet.");
    public string RunHintStartupFailed => T("Запуск модуля завершился ошибкой; команда недоступна.", "The module's startup failed, so its command is unavailable.");
    public string RunHintNoCommand => T("В сборке нет команды HotCommand.", "The assembly has no HotCommand entry point.");
    public string RunHintNoConstructor => T("У команды нет открытого конструктора без параметров.", "The command has no public parameterless constructor.");
    public string CommandStarted => T("Команда «{0}» выполнена. Открывшиеся окна должны быть видны на вкладке «Окна» после обновления.",
        "Command '{0}' has run. Any windows it opened appear on the Windows tab after refresh.");
    public string CommandUnavailable => T("Команда «{0}» сейчас недоступна по проверке IExternalCommandAvailability.",
        "Command '{0}' is currently unavailable according to IExternalCommandAvailability.");
    public string CommandFailed => T("Команда «{0}» завершилась ошибкой: {1}", "Command '{0}' failed: {1}");
    public string CommandQueued => T("Запуск команды «{0}»…", "Running command '{0}'…");

    public string ColumnTime => T("Время", "Time");
    public string ColumnFailureModule => T("Модуль", "Module");
    public string ColumnStage => T("Этап", "Stage");
    public string ColumnMessage => T("Сообщение", "Message");
    public string NoFailures => T("В этом сеансе ошибок загрузки и запуска не зафиксировано.",
        "No load or startup failures have been recorded in this session.");

    public string ColumnWindowTitle => T("Заголовок", "Title");
    public string ColumnWindowModule => T("Модуль", "Module");
    public string ColumnWindowAssembly => T("Сборка", "Assembly");
    public string ColumnWindowVersion => T("Версия", "Version");
    public string ColumnWindowVisibility => T("Видимость", "Visibility");
    public string ColumnWindowType => T("Тип окна", "Window type");
    public string WindowVisible => T("Открыто", "Visible");
    public string WindowHidden => T("Скрыто (можно открыть снова)", "Hidden (can be reopened)");
    public string NoWindows => T("Зарегистрированных модельных окон нет.", "No registered modeless windows.");

    public string ColumnLog => T("Журнал", "Log");
    public string ColumnLogPath => T("Путь", "Path");
    public string ColumnLogSize => T("Размер", "Size");
    public string ColumnLogModified => T("Изменён", "Modified");
    public string ColumnLogAction => T("Открыть", "Open");
    public string LogHostName => T("Хост", "Host");
    public string LogHotReloadName => T("Горячая перезагрузка", "Hot reload");
    public string LogExceptionsName => T("Исключения", "Exceptions");
    public string LogNotCreated => T("ещё не создан", "not created yet");
    public string OpenLogButton => T("Открыть", "Open");
    public string OpenLogsFolder => T("Папка журналов", "Logs folder");
    public string LogMissing => T("Журнал «{0}» ещё не создан.", "Log '{0}' has not been created yet.");
    public string OpenLogFailed => T("Не удалось открыть журнал: {0}", "Could not open the log: {0}");
    public string OpenFolderFailed => T("Не удалось открыть папку журналов: {0}", "Could not open the logs folder: {0}");

    public string UpdatedAt => T("Обновлено в {0:HH:mm:ss}", "Updated at {0:HH:mm:ss}");
    public string StageScan => T("Сканирование развёртывания", "Deployment scan");
    public string StageHotLoad => T("Горячая загрузка", "Hot load");
    public string StageNewModule => T("Загрузка нового модуля", "New module load");
    public string StageStartup => T("Запуск модуля", "Module startup");
    public string StageLoad => T("Загрузка сборки", "Assembly load");
    public string StageCreate => T("Создание экземпляра", "Plugin creation");
    public string StageReflection => T("Чтение типов", "Type reflection");
    public string StageRibbon => T("Создание ленты", "Ribbon creation");
    public string StageUiDelivery => T("Передача UIApplication", "UIApplication delivery");
    public string StageOther => T("Другое", "Other");

    public string TranslateStage(string stage) => stage switch
    {
        "scan" => StageScan,
        "hot-load" => StageHotLoad,
        "new-module" => StageNewModule,
        "startup" => StageStartup,
        "load" => StageLoad,
        "create" => StageCreate,
        "reflection" => StageReflection,
        "ribbon" => StageRibbon,
        "ui-delivery" => StageUiDelivery,
        _ => StageOther
    };
}
