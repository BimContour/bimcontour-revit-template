using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     The single catalogue of the MCP tool surface: every tool's name, access kind, description and
///     argument schema. The command factory builds its command set against these names and the
///     registry refuses to start when the two drift apart, so a new tool cannot appear without the
///     metadata an AI client needs to call it correctly.
/// </summary>
/// <remarks>
///     Descriptions and argument hints are localized by the Revit interface language: a Russian
///     session must not answer the agent with English tool texts.
/// </remarks>
public static class McpToolCatalog
{
    /// <summary>Name of the built-in diagnostics tool.</summary>
    public const string BridgeStatusTool = "bridge_status";

    /// <summary>Name of the built-in command-listing tool.</summary>
    public const string ListCommandsTool = "list_commands";

    /// <summary>Name of the built-in generic invocation tool.</summary>
    public const string InvokeCommandTool = "invoke_command";

    /// <summary>Name of the built-in dry-run tool (impact estimate without execution).</summary>
    public const string PreviewCommandTool = "preview_command";

    /// <summary>Name of the server-side tool listing the live Revit bridge sessions.</summary>
    public const string ListBridgesTool = "list_bridges";

    /// <summary>Name of the server-side tool selecting the session the other tools target.</summary>
    public const string SelectBridgeTool = "select_bridge";

    /// <summary>Name of the tool executing arbitrary C# in Revit (opt-in in the plugin settings).</summary>
    public const string SendCodeTool = "send_code";

    private static readonly HashSet<string> BuiltInNames = new(StringComparer.OrdinalIgnoreCase)
    {
        BridgeStatusTool,
        ListCommandsTool,
        InvokeCommandTool,
        PreviewCommandTool,
        ListBridgesTool,
        SelectBridgeTool,
        SendCodeTool
    };

    private static readonly IReadOnlyDictionary<string, McpToolDefinition> Definitions =
        new Dictionary<string, McpToolDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            // ------------------------------------------------------------ built-in tools
            [BridgeStatusTool] = new(
                BridgeStatusTool,
                readOnly: true,
                new ToolText(
                    "Диагностика моста BimContour MCP только для чтения: работает ли слушатель, на каком порту, сколько клиентов подключено, какие команды зарегистрированы и какая ошибка случилась при запуске. Модель не затрагивает.",
                    "Read-only diagnostics of the BimContour MCP bridge: whether the listener runs, its port, connected clients, registered commands and the last startup error. Never touches the model.")),
            [ListCommandsTool] = new(
                ListCommandsTool,
                readOnly: true,
                new ToolText(
                    "Список команд, которые выполняет мост BimContour, с описаниями и признаком «только чтение». Служит для знакомства с набором инструментов этой сессии Revit.",
                    "List the commands the BimContour bridge can execute, with their descriptions and whether they are read-only. Use it to discover the tool surface of this Revit session.")),
            [InvokeCommandTool] = new(
                InvokeCommandTool,
                readOnly: false,
                new ToolText(
                    "Вызов любой зарегистрированной команды моста по имени с произвольным объектом аргументов. Для команд, у которых нет отдельного инструмента. Изменяющие команды выполняются сразу, если они разрешены в настройках плагина.",
                    "Invoke any registered bridge command by name with a free-form arguments object. Use it for commands that have no dedicated tool. Modifying commands run immediately when allowed in the plugin settings."),
                new ToolArgument[]
                {
                    new(
                        "commandName",
                        ToolArgumentType.String,
                        new ToolText(
                            "Точное имя команды моста, например get_selected_elements.",
                            "The exact bridge command name, for example get_selected_elements."),
                        required: true),
                    new(
                        "arguments",
                        ToolArgumentType.Object,
                        new ToolText(
                            "Аргументы команды — JSON-объект с именами, которые ждёт команда.",
                            "Command arguments as a JSON object with the names the command expects."),
                        allowFreeForm: true),
                    new(
                        "dryRun",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Только показать, что изменит команда, без выполнения.",
                            "Only show what the command would change, without executing it.")),
                    new(
                        "approvalToken",
                        ToolArgumentType.String,
                        new ToolText(
                            "Токен подтверждения из dry-run того же запроса (режим preview_required).",
                            "Approval token from a dry run of this exact request (preview_required mode)."))
                }),
            [PreviewCommandTool] = new(
                PreviewCommandTool,
                readOnly: true,
                new ToolText(
                    "Пробный запуск: показать, что изменит команда, не выполняя её. Для команд ядра KenLP выполняется реальный dry-run с откатом транзакции; для остальных оценка строится по аргументам и признаку «только чтение». Модель не затрагивает.",
                    "Dry run: show what a command would change without executing it. Commands of the ported kernel run a real dry-run with transaction rollback; other commands are estimated from the arguments and the read-only flag. Never touches the model."),
                new ToolArgument[]
                {
                    new(
                        "commandName",
                        ToolArgumentType.String,
                        new ToolText(
                            "Точное имя команды моста, например delete_element.",
                            "The exact bridge command name, for example delete_element."),
                        required: true),
                    new(
                        "arguments",
                        ToolArgumentType.Object,
                        new ToolText(
                            "Аргументы, с которыми команда была бы вызвана; по ним строится оценка.",
                            "The arguments the command would receive; the estimate is built from them."),
                        allowFreeForm: true)
                }),

            [ListBridgesTool] = new(
                ListBridgesTool,
                readOnly: true,
                new ToolText(
                    "Серверный инструмент: список живых сессий Revit (мостов) — id, pid, версия Revit, активный документ, порт и какая сессия выбрана. Модель не затрагивает.",
                    "Server-side tool: the live Revit sessions (bridges) — id, pid, Revit version, active document, port and which session is selected. Never touches the model.")),
            [SelectBridgeTool] = new(
                SelectBridgeTool,
                readOnly: true,
                new ToolText(
                    "Серверный инструмент: выбрать сессию Revit, в которую пойдут остальные вызовы. Аргумент bridge — id, pid или latest. Модель не затрагивает.",
                    "Server-side tool: select the Revit session the other calls go to. The bridge argument is an id, a pid or latest. Never touches the model."),
                new ToolArgument[]
                {
                    new(
                        "bridge",
                        ToolArgumentType.String,
                        new ToolText(
                            "Id сессии (например, 12345-abcdef12), pid Revit или latest.",
                            "The session id (for example 12345-abcdef12), the Revit pid or latest."),
                        required: true)
                }),

            [SendCodeTool] = new(
                SendCodeTool,
                readOnly: false,
                new ToolText(
                    "Выполнить C#-код в Revit (максимальные права): code — тело метода Execute(Document document, object[] parameters), вернуть строку. Требует включённой настройки «Разрешать выполнение кода» и запускается сразу. Код может работать с любым открытым документом через document.Application.Documents.",
                    "Run C# code in Revit (full rights): code is the body of Execute(Document document, object[] parameters) returning a string. Requires the «Allow code execution» setting and runs immediately. The code can work with any open document through document.Application.Documents."),
                new ToolArgument[]
                {
                    new(
                        "code",
                        ToolArgumentType.String,
                        new ToolText(
                            "Тело метода. Доступны using System, System.Collections.Generic, System.Linq, Autodesk.Revit.DB, Autodesk.Revit.UI; верните строку (JSON удобно собирать вручную).",
                            "The method body. Usings: System, System.Collections.Generic, System.Linq, Autodesk.Revit.DB, Autodesk.Revit.UI; return a string (JSON is convenient)."),
                        required: true),
                    new(
                        "parameters",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Значения, которые код получит в object[] parameters.",
                            "Values the code receives in object[] parameters."),
                        itemType: ToolArgumentType.Json)
                }),

            // ------------------------------------------------------------ read-only model access
            ["get_current_view_info"] = new(
                "get_current_view_info",
                readOnly: true,
                new ToolText(
                    "Только чтение: активный вид активного документа — имя, тип, масштаб, уровень детализации, является ли он шаблоном.",
                    "Read-only: the active view (name, type, scale, detail level, whether it is a template) of the active document.")),
            ["list_documents"] = new(
                "list_documents",
                readOnly: true,
                new ToolText(
                    "Только чтение: документы, открытые в Revit, — имя, путь, признак активного, «только для чтения», worksharing и семейный документ. Помогает понять, в каком документе работает агент, когда открыто несколько.",
                    "Read-only: the documents open in Revit — title, path, active, read-only, worksharing and family-document flags. Helps tell which document the agent is working in when several are open.")),
            ["activate_document"] = new(
                "activate_document",
                readOnly: true,
                new ToolText(
                    "Активировать уже открытый документ Revit — следующие команды будут работать с ним. Аргумент document — путь или заголовок из list_documents; модель не меняется, переключается фокус Revit.",
                    "Activate an already open Revit document — the following commands work with it. The document argument is a path or title from list_documents; the model is not changed, Revit focus moves."),
                new ToolArgument[]
                {
                    new(
                        "document",
                        ToolArgumentType.String,
                        new ToolText(
                            "Путь или заголовок открытого документа (см. list_documents).",
                            "Path or title of an open document (see list_documents)."),
                        required: true)
                }),
            ["get_current_view_elements"] = new(
                "get_current_view_elements",
                readOnly: true,
                new ToolText(
                    "Только чтение: элементы активного вида. Параметры: modelCategoryList, annotationCategoryList, includeHidden, limit, parameterNames, includeAllParameters.",
                    "Read-only: elements of the active view. Parameters: modelCategoryList, annotationCategoryList, includeHidden, limit, parameterNames, includeAllParameters."),
                new ToolArgument[]
                {
                    new(
                        "modelCategoryList",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Категории модели — строки BuiltInCategory (например, OST_Walls).",
                            "Model categories as BuiltInCategory strings (for example OST_Walls)."),
                        itemType: ToolArgumentType.String),
                    new(
                        "annotationCategoryList",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Категории аннотаций — строки BuiltInCategory.",
                            "Annotation categories as BuiltInCategory strings."),
                        itemType: ToolArgumentType.String),
                    new(
                        "includeHidden",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Включать элементы, скрытые в активном виде.",
                            "Include elements hidden in the active view.")),
                    new(
                        "limit",
                        ToolArgumentType.Integer,
                        new ToolText(
                            "Максимум элементов в ответе; по умолчанию 100.",
                            "Maximum number of elements in the answer; 100 by default.")),
                    new(
                        "parameterNames",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Имена параметров, которые нужно вернуть для каждого элемента.",
                            "Parameter names to return for every element."),
                        itemType: ToolArgumentType.String),
                    new(
                        "includeAllParameters",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Вернуть все параметры элемента, а не только запрошенные.",
                            "Return every element parameter, not just the requested ones."))
                }),
            ["get_selected_elements"] = new(
                "get_selected_elements",
                readOnly: true,
                new ToolText(
                    "Только чтение: элементы, выделенные в Revit прямо сейчас, с их параметрами.",
                    "Read-only: the elements currently selected in Revit, with their parameters."),
                new ToolArgument[]
                {
                    new(
                        "limit",
                        ToolArgumentType.Integer,
                        new ToolText(
                            "Максимум элементов в ответе.",
                            "Maximum number of elements in the answer."))
                }),
            ["get_available_family_types"] = new(
                "get_available_family_types",
                readOnly: true,
                new ToolText(
                    "Только чтение: типоразмеры семейств, доступные в активном проекте, — чтобы агент выбрал корректный тип до создания элемента.",
                    "Read-only: family types available in the active project, so the agent can pick a valid type before creating an element."),
                new ToolArgument[]
                {
                    new(
                        "categoryList",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Категории, типоразмеры которых нужны (строки BuiltInCategory).",
                            "Categories whose types are wanted (BuiltInCategory strings)."),
                        itemType: ToolArgumentType.String),
                    new(
                        "familyNameFilter",
                        ToolArgumentType.String,
                        new ToolText(
                            "Подстрока имени семейства для отбора.",
                            "Family name substring to filter by.")),
                    new(
                        "limit",
                        ToolArgumentType.Integer,
                        new ToolText(
                            "Максимум типоразмеров в ответе.",
                            "Maximum number of family types in the answer."))
                }),
            ["ai_element_filter"] = new(
                "ai_element_filter",
                readOnly: true,
                new ToolText(
                    "Только чтение: поиск элементов по категории, правилам параметров и фильтрам. Основной инструмент поиска для ИИ-агента; возвращает подходящие элементы с запрошенными параметрами.",
                    "Read-only: query elements by category, parameter rules and filters. The main discovery tool for an AI agent; returns matching elements with the requested parameters."),
                new ToolArgument[]
                {
                    new(
                        "data",
                        ToolArgumentType.Object,
                        new ToolText(
                            "Объект фильтра: категория, тип элемента, типоразмер, видимость в виде, габариты, правила параметров.",
                            "The filter object: category, element type, family type, view visibility, bounds, parameter rules."),
                        required: true,
                        allowFreeForm: true)
                }),
            ["analyze_model_statistics"] = new(
                "analyze_model_statistics",
                readOnly: true,
                new ToolText(
                    "Только чтение: отчёт о сложности модели — количество элементов по категориям, типам, семействам и уровням.",
                    "Read-only: model complexity report — element counts by category, type, family and level."),
                new ToolArgument[]
                {
                    new(
                        "includeDetailedTypes",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Разбить статистику по типоразмерам, а не только по категориям.",
                            "Break the report down by family type, not only by category."))
                }),
            ["get_material_quantities"] = new(
                "get_material_quantities",
                readOnly: true,
                new ToolText(
                    "Только чтение: ведомость материалов по каждому материалу с расчётом площадей и объёмов.",
                    "Read-only: material takeoff per material with area and volume calculations."),
                new ToolArgument[]
                {
                    new(
                        "categoryFilters",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Категории для ведомости; пусто — все категории.",
                            "Categories to include; empty means all categories."),
                        itemType: ToolArgumentType.String),
                    new(
                        "selectedElementsOnly",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Считать только по текущему выделению в Revit.",
                            "Calculate only from the current Revit selection."))
                }),
            ["export_room_data"] = new(
                "export_room_data",
                readOnly: true,
                new ToolText(
                    "Только чтение: все помещения с площадью, объёмом, периметром и параметрами.",
                    "Read-only: all rooms with area, volume, perimeter and parameters."),
                new ToolArgument[]
                {
                    new(
                        "includeUnplacedRooms",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Включать неразмещённые помещения.",
                            "Include unplaced rooms.")),
                    new(
                        "includeNotEnclosedRooms",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Включать помещения без замкнутого контура.",
                            "Include rooms without an enclosed boundary."))
                }),
            ["say_hello"] = new(
                "say_hello",
                readOnly: true,
                new ToolText(
                    "Показать приветственный диалог в Revit. Проверка подключения, модель не затрагивает.",
                    "Show a greeting dialog in Revit. Connection test that does not touch the model."),
                new ToolArgument[]
                {
                    new(
                        "message",
                        ToolArgumentType.String,
                        new ToolText(
                            "Текст приветствия в диалоге.",
                            "The greeting text shown in the dialog."))
                }),

            // ------------------------------------------------------------ modifying commands
            ["create_point_based_element"] = new(
                "create_point_based_element",
                readOnly: false,
                new ToolText(
                    "Создать точечный элемент (дверь, окно, мебель) типоразмера семейства в заданном месте. Изменяет модель.",
                    "Create a point-based element (door, window, furniture) from a family type at a location. Modifies the model."),
                new ToolArgument[]
                {
                    new(
                        "data",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Массив элементов: типоразмер, точка вставки, параметры.",
                            "The element array: family type, insertion point, parameters."),
                        required: true,
                        itemType: ToolArgumentType.Object)
                }),
            ["create_line_based_element"] = new(
                "create_line_based_element",
                readOnly: false,
                new ToolText(
                    "Создать линейный элемент — стену, балку или трубу — между двумя точками. Изменяет модель.",
                    "Create a line-based element such as a wall, beam or pipe between two points. Modifies the model."),
                new ToolArgument[]
                {
                    new(
                        "data",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Массив элементов: типоразмер, две точки или линия, параметры.",
                            "The element array: family type, two points or a line, parameters."),
                        required: true,
                        itemType: ToolArgumentType.Object)
                }),
            ["create_surface_based_element"] = new(
                "create_surface_based_element",
                readOnly: false,
                new ToolText(
                    "Создать поверхностный элемент — перекрытие, потолок или крышу — по контуру. Изменяет модель.",
                    "Create a surface-based element such as a floor, ceiling or roof from a boundary. Modifies the model."),
                new ToolArgument[]
                {
                    new(
                        "data",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Массив элементов: типоразмер, контур, параметры.",
                            "The element array: family type, boundary, parameters."),
                        required: true,
                        itemType: ToolArgumentType.Object)
                }),
            ["create_grid"] = new(
                "create_grid",
                readOnly: false,
                new ToolText(
                    "Создать оси с заданным шагом и буквенно-цифровой нумерацией. Изменяет модель.",
                    "Create a grid system with the given spacing and alphabetic/numeric naming. Modifies the model."),
                allowUnknownArguments: true),
            ["create_level"] = new(
                "create_level",
                readOnly: false,
                new ToolText(
                    "Создать уровни на заданных отметках и их планы этажей. Изменяет модель.",
                    "Create levels at the given elevations and their floor plan views. Modifies the model."),
                new ToolArgument[]
                {
                    new(
                        "data",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Массив уровней: имя, отметка, параметры.",
                            "The level array: name, elevation, parameters."),
                        required: true,
                        itemType: ToolArgumentType.Object)
                }),
            ["create_room"] = new(
                "create_room",
                readOnly: false,
                new ToolText(
                    "Создать и разместить помещения в заданных точках с именами, номерами и параметрами. Изменяет модель.",
                    "Create and place rooms at the given locations with names, numbers and parameters. Modifies the model."),
                new ToolArgument[]
                {
                    new(
                        "data",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Массив помещений: имя, номер, точка размещения, параметры.",
                            "The room array: name, number, placement point, parameters."),
                        required: true,
                        itemType: ToolArgumentType.Object)
                }),
            ["create_dimensions"] = new(
                "create_dimensions",
                readOnly: false,
                new ToolText(
                    "Создать размеры между элементами или точками активного вида. Изменяет вид.",
                    "Create dimension annotations between elements or points in the active view. Modifies the view."),
                new ToolArgument[]
                {
                    new(
                        "dimensions",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Массив размеров: элементы или точки, направление, отступ.",
                            "The dimension array: elements or points, direction, offset."),
                        required: true,
                        itemType: ToolArgumentType.Object)
                }),
            ["create_structural_framing_system"] = new(
                "create_structural_framing_system",
                readOnly: false,
                new ToolText(
                    "Создать систему несущих балок с настраиваемым шагом и направлением. Изменяет модель.",
                    "Create a structural beam framing system with configurable spacing and direction. Modifies the model."),
                allowUnknownArguments: true),
            ["delete_element"] = new(
                "delete_element",
                readOnly: false,
                new ToolText(
                    "Удалить элементы по id элемента. Изменяет модель.",
                    "Delete elements by element id. Modifies the model."),
                new ToolArgument[]
                {
                    new(
                        "elementIds",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Id элементов Revit; id больше int32 тоже допустимы.",
                            "Revit element ids; ids above int32 are valid too."),
                        required: true,
                        itemType: ToolArgumentType.Integer)
                }),
            ["operate_element"] = new(
                "operate_element",
                readOnly: false,
                new ToolText(
                    "Операции с элементами: выделение, задание цвета, скрытие, изоляция и другие действия над видом.",
                    "Operate on elements: select, set color, hide, isolate and similar view operations."),
                new ToolArgument[]
                {
                    new(
                        "data",
                        ToolArgumentType.Object,
                        new ToolText(
                            "Операция: action (select, hide, isolate, color, transparency, sectionBox, delete…) и elementIds.",
                            "The operation: action (select, hide, isolate, color, transparency, sectionBox, delete…) and elementIds."),
                        required: true,
                        allowFreeForm: true)
                }),
            ["color_splash"] = new(
                "color_splash",
                readOnly: false,
                new ToolText(
                    "Раскрасить элементы по значению параметра (анализ цветом). Изменяет переопределения вида.",
                    "Color elements by a parameter value (color splash analysis). Modifies the view overrides."),
                new ToolArgument[]
                {
                    new(
                        "categoryName",
                        ToolArgumentType.String,
                        new ToolText(
                            "Категория, элементы которой раскрашиваются.",
                            "The category whose elements are colored."),
                        required: true),
                    new(
                        "parameterName",
                        ToolArgumentType.String,
                        new ToolText(
                            "Параметр, по значению которого выбирается цвет.",
                            "The parameter whose value selects the color."),
                        required: true),
                    new(
                        "useGradient",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Плавный градиент между цветами; иначе дискретные цвета.",
                            "Smooth gradient between colors; otherwise discrete colors.")),
                    new(
                        "customColors",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Свои цвета: HEX-строки (#RRGGBB) или объекты цвета.",
                            "Custom colors: HEX strings (#RRGGBB) or color objects."),
                        itemType: ToolArgumentType.Json)
                }),
            ["tag_walls"] = new(
                "tag_walls",
                readOnly: false,
                new ToolText(
                    "Поставить марки всем стенам активного вида. Изменяет вид.",
                    "Tag all walls in the active view. Modifies the view."),
                new ToolArgument[]
                {
                    new(
                        "tagTypeId",
                        ToolArgumentType.String,
                        new ToolText(
                            "Id типоразмера марки; пусто — первый подходящий.",
                            "The tag family type id; empty means the first suitable one.")),
                    new(
                        "useLeader",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Ставить марку с выноской.",
                            "Place the tag with a leader."))
                }),
            ["tag_rooms"] = new(
                "tag_rooms",
                readOnly: false,
                new ToolText(
                    "Поставить марки всем помещениям активного вида с именем и номером. Изменяет вид.",
                    "Tag all rooms in the active view with name and number. Modifies the view."),
                new ToolArgument[]
                {
                    new(
                        "roomIds",
                        ToolArgumentType.Array,
                        new ToolText(
                            "Id помещений для маркировки; пусто — все помещения вида.",
                            "Room ids to tag; empty means every room of the view."),
                        itemType: ToolArgumentType.Integer),
                    new(
                        "tagTypeId",
                        ToolArgumentType.String,
                        new ToolText(
                            "Id типоразмера марки; пусто — первый подходящий.",
                            "The tag family type id; empty means the first suitable one.")),
                    new(
                        "useLeader",
                        ToolArgumentType.Boolean,
                        new ToolText(
                            "Ставить марку с выноской.",
                            "Place the tag with a leader."))
                })
        };

    /// <summary>Every tool of the bridge's own catalogue; the ported kernel has its own catalog.</summary>
    public static IReadOnlyCollection<McpToolDefinition> All { get; } = Definitions.Values.ToList();

    /// <summary>Whether the tool is implemented by the bridge itself rather than by a command.</summary>
    /// <param name="name">The tool name.</param>
    public static bool IsBuiltIn(string? name)
        => name is not null && BuiltInNames.Contains(name);

    /// <summary>Looks the tool metadata up by name.</summary>
    /// <param name="name">The tool name.</param>
    /// <param name="definition">The metadata, or <see langword="null" /> when the tool is unknown.</param>
    public static bool TryGet(string? name, out McpToolDefinition? definition)
    {
        if (name is null)
        {
            definition = null;
            return false;
        }

        return Definitions.TryGetValue(name, out definition) || PortedToolCatalog.TryGet(name, out definition);
    }

    /// <summary>The description of a tool; an unknown name gets a generic localized text.</summary>
    /// <param name="commandName">The MCP tool name, such as <c>get_selected_elements</c>.</param>
    /// <param name="isRussian">Whether Revit runs with the Russian interface.</param>
    public static string Describe(string commandName, bool isRussian)
    {
        if (TryGet(commandName, out var definition) && definition is not null)
            return definition.Description.Resolve(isRussian);

        return isRussian
            ? $"Команда моста Revit «{commandName}»."
            : $"Revit bridge command '{commandName}'.";
    }

    /// <summary>The input schema of a tool, or a permissive schema for an unknown one.</summary>
    /// <param name="commandName">The MCP tool name.</param>
    /// <param name="isRussian">Whether the descriptions are resolved for a Russian session.</param>
    public static JObject InputSchema(string commandName, bool isRussian)
    {
        if (TryGet(commandName, out var definition) && definition is not null)
            return definition.CreateInputSchema(isRussian);

        return new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject(),
            ["additionalProperties"] = true
        };
    }

    /// <summary>The note appended to a tool that changes the model or the view.</summary>
    /// <param name="isRussian">Whether Revit runs with the Russian interface.</param>
    public static string ModifyingNote(bool isRussian)
        => isRussian
            ? "Изменяющая команда: меняет модель или вид Revit."
            : "Modifying command: changes the Revit model or view.";

    /// <summary>
    ///     Verifies that the command factory and this catalogue describe the same tool surface. The
    ///     registry calls it on startup: a command without metadata, or a catalogued command that the
    ///     factory no longer creates, breaks the module start instead of silently degrading tools/list.
    /// </summary>
    /// <param name="commandNames">The names of the commands the factory created.</param>
    /// <exception cref="InvalidOperationException">The two sets differ.</exception>
    public static void EnsureComplete(IEnumerable<string> commandNames)
    {
        if (commandNames is null) throw new ArgumentNullException(nameof(commandNames));

        var registered = new HashSet<string>(commandNames, StringComparer.OrdinalIgnoreCase);
        var known = new HashSet<string>(Definitions.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var definition in PortedToolCatalog.All) known.Add(definition.Name);

        var withoutMetadata = registered.Where(name => !known.Contains(name)).OrderBy(name => name).ToList();
        var withoutCommand = known
            .Where(name => !IsBuiltIn(name) && !registered.Contains(name))
            .OrderBy(name => name)
            .ToList();

        if (withoutMetadata.Count == 0 && withoutCommand.Count == 0) return;

        throw new InvalidOperationException(
            "The MCP tool catalogue is out of sync with the command factory. "
            + $"Commands without metadata: [{string.Join(", ", withoutMetadata)}]. "
            + $"Catalogued commands without an implementation: [{string.Join(", ", withoutCommand)}].");
    }
}
