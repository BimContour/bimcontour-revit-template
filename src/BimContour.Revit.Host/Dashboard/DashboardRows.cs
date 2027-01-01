using System.Reflection;

namespace BimContour.Revit.Host.Dashboard;

/// <summary>One label/value line of the overview.</summary>
public sealed class DashboardInfoItem
{
    public DashboardInfoItem(string label, string value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public string Value { get; }
}

/// <summary>One loaded (or pending) module row of the developer dashboard.</summary>
public sealed class DashboardModuleRow
{
    internal DashboardModuleRow(
        string moduleName,
        string state,
        string loadedStamp,
        string latestStamp,
        string updateStatus,
        string assemblyVersion,
        string location,
        bool canRun,
        string runHint,
        Assembly? loadedAssembly,
        Type? commandType)
    {
        ModuleName = moduleName;
        State = state;
        LoadedStamp = loadedStamp;
        LatestStamp = latestStamp;
        UpdateStatus = updateStatus;
        AssemblyVersion = assemblyVersion;
        Location = location;
        CanRun = canRun;
        RunHint = runHint;
        LoadedAssembly = loadedAssembly;
        CommandType = commandType;
    }

    public string ModuleName { get; }

    public string State { get; }

    public string LoadedStamp { get; }

    public string LatestStamp { get; }

    public string UpdateStatus { get; }

    public string AssemblyVersion { get; }

    public string Location { get; }

    public bool CanRun { get; }

    public string RunHint { get; }

    internal Assembly? LoadedAssembly { get; }

    internal Type? CommandType { get; }
}

/// <summary>One host or hot-reload failure row.</summary>
public sealed class DashboardFailureRow
{
    public DashboardFailureRow(string time, string moduleName, string stage, string message, string location)
    {
        Time = time;
        ModuleName = moduleName;
        Stage = stage;
        Message = message;
        Location = location;
    }

    public string Time { get; }

    public string ModuleName { get; }

    public string Stage { get; }

    public string Message { get; }

    public string Location { get; }
}

/// <summary>One registered modeless window row.</summary>
public sealed class DashboardWindowRow
{
    public DashboardWindowRow(string title, string moduleName, string assemblyName, string version, string visibility, string typeName)
    {
        Title = title;
        ModuleName = moduleName;
        AssemblyName = assemblyName;
        Version = version;
        Visibility = visibility;
        TypeName = typeName;
    }

    public string Title { get; }

    public string ModuleName { get; }

    public string AssemblyName { get; }

    public string Version { get; }

    public string Visibility { get; }

    public string TypeName { get; }
}

/// <summary>One log file exposed by the dashboard.</summary>
public sealed class DashboardLogRow
{
    public DashboardLogRow(string name, string path, string size, string modified, bool canOpen, string openLabel)
    {
        Name = name;
        Path = path;
        Size = size;
        Modified = modified;
        CanOpen = canOpen;
        OpenLabel = openLabel;
    }

    public string Name { get; }

    public string Path { get; }

    public string Size { get; }

    public string Modified { get; }

    public bool CanOpen { get; }

    public string OpenLabel { get; }
}
