using BimContour.Revit.Abstractions;

[assembly: BimContourModule("bimcontour.mcp", "1.0.0",
    DisplayName = "MCP bridge",
    SupportedHostVersions = ">=1.0.0 <2.0.0",
    SupportedRevitVersions = "2022-2027",
    Capabilities = "mcp,typed-operations")]
