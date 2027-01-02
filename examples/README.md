# Runnable SDK module example

From the repository root:

```powershell
make package-sdk
dotnet build examples/SdkModule/Example.SdkModule.csproj -c Release -p:RevitYear=24
```

The project is a clean SDK consumer (`BimContour.Revit.Sdk/1.0.0`) with an assembly manifest,
empty plugin lifecycle and a read-only `HotCommand`. It consumes only `../../artifacts/packages`
plus NuGet.org for third-party dependencies, not repository `ProjectReference`s. Change
`-p:RevitYear=22` … `27` to exercise another compatibility row.

The assembly manifest declares id `example.sdkmodule` 1.0.0, host `>=1.0.0 <2.0.0`, Revit
`2022-2027`, capability `example` and a dependency on `bimcontour.sample >=1.0.0 <2.0.0`. Copy the
built module next to the host and the startup resolver will load `bimcontour.sample` first. If the
sample module is absent or disabled by the active profile, this example is blocked before
instantiation and the reason appears in the host log.
