using BimContour.Revit.Abstractions;

[assembly: BimContourModule("bimcontour.parameterchecker", "1.0.0",
    DisplayName = "Parameter checker",
    SupportedHostVersions = ">=1.0.0 <2.0.0",
    SupportedRevitVersions = "2022-2027",
    Capabilities = "parameter-checker,typed-operations,operation-review,history")]
