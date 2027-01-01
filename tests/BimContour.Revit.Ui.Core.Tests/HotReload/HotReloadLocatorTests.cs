using BimContour.Revit.HotReload.Core;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class HotReloadLocatorTests
{
    [Test]
    public async Task TryGetModuleName_DevStampedAssembly_StripsTheStamp()
    {
        await Assert.That(HotReloadLocator.TryGetModuleName("BimContour.Revit.Tep.124")).IsEqualTo("BimContour.Revit.Tep");
    }

    [Test]
    public async Task TryGetModuleName_StampedModuleWithDotInName_StripsOnlyTheStamp()
    {
        await Assert.That(HotReloadLocator.TryGetModuleName("BimContour.Revit.ModelInitializator.Core.7"))
            .IsEqualTo("BimContour.Revit.ModelInitializator.Core");
    }

    [Test]
    public async Task TryGetModuleName_ReleaseAssembly_IsNotHotReloadable()
    {
        await Assert.That(HotReloadLocator.TryGetModuleName("BimContour.Revit.Tep")).IsNull();
    }

    [Test]
    public async Task TryGetModuleName_NonBimContourAssembly_IsNotHotReloadable()
    {
        await Assert.That(HotReloadLocator.TryGetModuleName("Other.Plugin.42")).IsNull();
    }

    [Test]
    public async Task TryGetModuleName_NullOrEmpty_IsNotHotReloadable()
    {
        await Assert.That(HotReloadLocator.TryGetModuleName(null)).IsNull();
        await Assert.That(HotReloadLocator.TryGetModuleName(string.Empty)).IsNull();
        await Assert.That(HotReloadLocator.TryGetModuleName("   ")).IsNull();
    }

    [Test]
    public async Task TryGetDevStamp_StampedAssembly_ReturnsNumericSuffix()
    {
        await Assert.That(HotReloadLocator.TryGetDevStamp("BimContour.Revit.Sample.124")).IsEqualTo(124);
        await Assert.That(HotReloadLocator.TryGetDevStamp("BimContour.Revit.ParameterChecker.Core.7")).IsEqualTo(7);
    }

    [Test]
    public async Task TryGetDevStamp_ReleaseOrOversizedSuffix_IsNotAStamp()
    {
        await Assert.That(HotReloadLocator.TryGetDevStamp("BimContour.Revit.Sample")).IsNull();
        await Assert.That(HotReloadLocator.TryGetDevStamp("BimContour.Revit.Sample.123456")).IsNull();
        await Assert.That(HotReloadLocator.TryGetDevStamp(null)).IsNull();
    }

    [Test]
    public async Task IsHotPlatformAssembly_UiAndUiCoreAreHotPlatform()
    {
        await Assert.That(HotReloadLocator.IsHotPlatformAssembly("BimContour.Revit.Ui")).IsTrue();
        await Assert.That(HotReloadLocator.IsHotPlatformAssembly("BimContour.Revit.Ui.124")).IsTrue();
        await Assert.That(HotReloadLocator.IsHotPlatformAssembly("BimContour.Revit.Ui.Core")).IsTrue();
        await Assert.That(HotReloadLocator.IsHotPlatformAssembly("BimContour.Revit.Ui.Core.124")).IsTrue();
        await Assert.That(HotReloadLocator.IsHotPlatformAssembly("BimContour.Revit.Tep.124")).IsFalse();
    }

    [Test]
    public async Task FindNewestAssembly_NewestDeployFolder_Wins()
    {
        using var deploy = new TempDeployTree();
        deploy.CreateBuild("20260101120000000", "BimContour.Revit.Tep.10");
        deploy.CreateBuild("20260102120000000", "BimContour.Revit.Tep.11");

        var newest = HotReloadLocator.FindNewestAssembly(deploy.Root, "BimContour.Revit.Tep");

        await Assert.That(newest).IsEqualTo(Path.Combine(deploy.Root, "20260102120000000", "BimContour.Revit.Tep.11.dll"));
    }

    [Test]
    public async Task FindNewestAssembly_NewestFolderWithoutTheModule_FallsBackToTheOlderBuild()
    {
        using var deploy = new TempDeployTree();
        deploy.CreateBuild("20260101120000000", "BimContour.Revit.Tep.10");
        deploy.CreateBuild("20260102120000000", "BimContour.Revit.Sample.11");

        var newest = HotReloadLocator.FindNewestAssembly(deploy.Root, "BimContour.Revit.Tep");

        await Assert.That(newest).IsEqualTo(Path.Combine(deploy.Root, "20260101120000000", "BimContour.Revit.Tep.10.dll"));
    }

    [Test]
    public async Task FindNewestAssembly_UnstampedModuleDll_IsNotAHotCandidate()
    {
        using var deploy = new TempDeployTree();
        deploy.CreateBuild("20260101120000000", "BimContour.Revit.Tep");

        var newest = HotReloadLocator.FindNewestAssembly(deploy.Root, "BimContour.Revit.Tep");

        await Assert.That(newest).IsNull();
    }

    [Test]
    public async Task FindNewestAssembly_ModuleCoreDll_IsNotTakenForTheModule()
    {
        using var deploy = new TempDeployTree();
        deploy.CreateBuild("20260101120000000", "BimContour.Revit.Tep.Core.10");

        var newest = HotReloadLocator.FindNewestAssembly(deploy.Root, "BimContour.Revit.Tep");

        await Assert.That(newest).IsNull();
    }

    [Test]
    public async Task FindNewestAssembly_NonTimestampFolder_IsIgnored()
    {
        using var deploy = new TempDeployTree();
        deploy.CreateBuild("staging", "BimContour.Revit.Tep.10");

        var newest = HotReloadLocator.FindNewestAssembly(deploy.Root, "BimContour.Revit.Tep");

        await Assert.That(newest).IsNull();
    }

    [Test]
    public async Task FindNewestAssembly_MissingDeployRoot_ReturnsNull()
    {
        var missing = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

        await Assert.That(HotReloadLocator.FindNewestAssembly(missing, "BimContour.Revit.Tep")).IsNull();
    }

    [Test]
    public async Task FindNewestDeployFolder_NewerFolderThanHost_IsReturned()
    {
        using var deploy = new TempDeployTree();
        var hostDirectory = deploy.CreateBuild("20260101120000000", "BimContour.Revit.Host");
        deploy.CreateBuild("20260102120000000", "BimContour.Revit.Tep.11");

        var newest = HotReloadLocator.FindNewestDeployFolder(deploy.Root, hostDirectory);

        await Assert.That(newest).IsEqualTo(Path.Combine(deploy.Root, "20260102120000000"));
    }

    [Test]
    public async Task FindNewestDeployFolder_OnlyHostAndOlderFolders_ReturnsNull()
    {
        using var deploy = new TempDeployTree();
        deploy.CreateBuild("20260101120000000", "BimContour.Revit.Tep.10");
        var hostDirectory = deploy.CreateBuild("20260102120000000", "BimContour.Revit.Host");

        var newest = HotReloadLocator.FindNewestDeployFolder(deploy.Root, hostDirectory);

        await Assert.That(newest).IsNull();
    }

    [Test]
    public async Task FindNewestDeployFolder_FlatReleaseLayout_ReturnsNull()
    {
        var baseDirectory = Path.Combine(Path.GetTempPath(), "bimcontour-hot-reload-flat-" + Path.GetRandomFileName());
        try
        {
            var deployRoot = Path.Combine(baseDirectory, "Addins");
            var hostDirectory = Path.Combine(deployRoot, "2024");
            var newerDirectory = Path.Combine(deployRoot, "2025");
            Directory.CreateDirectory(hostDirectory);
            Directory.CreateDirectory(newerDirectory);
            File.WriteAllText(Path.Combine(newerDirectory, "BimContour.Revit.New.11.dll"), string.Empty);

            var newest = HotReloadLocator.FindNewestDeployFolder(deployRoot, hostDirectory);

            await Assert.That(newest).IsNull();
        }
        finally
        {
            try
            {
                Directory.Delete(baseDirectory, recursive: true);
            }
            catch (IOException)
            {
                // A temp directory that cannot be removed must not fail the test.
            }
        }
    }

    [Test]
    public async Task FindNewModuleAssemblies_UnknownStampedModule_IsReturned()
    {
        using var deploy = new TempDeployTree();
        var folder = deploy.CreateBuild(
            "20260102120000000",
            "BimContour.Revit.Tep.11",
            "BimContour.Revit.New.11",
            "BimContour.Revit.New.Core.11",
            "BimContour.Revit.Host");

        var modules = HotReloadLocator.FindNewModuleAssemblies(folder, new[] { "BimContour.Revit.Tep" });

        await Assert.That(modules.Count).IsEqualTo(1);
        await Assert.That(modules["BimContour.Revit.New"])
            .IsEqualTo(Path.Combine(folder, "BimContour.Revit.New.11.dll"));
    }

    [Test]
    public async Task FindNewModuleAssemblies_OnlyCoreAndKnownModules_IsEmpty()
    {
        using var deploy = new TempDeployTree();
        var folder = deploy.CreateBuild(
            "20260102120000000",
            "BimContour.Revit.Tep.11",
            "BimContour.Revit.Tep.Core.11",
            "BimContour.Revit.New.Core.11");

        var modules = HotReloadLocator.FindNewModuleAssemblies(folder, new[] { "BimContour.Revit.Tep" });

        await Assert.That(modules.Count).IsEqualTo(0);
    }

    [Test]
    public async Task FindNewModuleAssemblies_HotPlatformAssemblies_AreNotModules()
    {
        using var deploy = new TempDeployTree();
        var folder = deploy.CreateBuild(
            "20260102120000000",
            "BimContour.Revit.Ui.11",
            "BimContour.Revit.Ui.Core.11",
            "BimContour.Revit.New.11");

        var modules = HotReloadLocator.FindNewModuleAssemblies(folder);

        await Assert.That(modules.Count).IsEqualTo(1);
        await Assert.That(modules.ContainsKey("BimContour.Revit.New")).IsTrue();
    }

    [Test]
    public async Task FindModuleAssemblyInFolder_StampedUi_IsFound()
    {
        using var deploy = new TempDeployTree();
        var folder = deploy.CreateBuild("20260102120000000", "BimContour.Revit.Ui.11");

        var path = HotReloadLocator.FindModuleAssemblyInFolder(folder, "BimContour.Revit.Ui");

        await Assert.That(path).IsEqualTo(Path.Combine(folder, "BimContour.Revit.Ui.11.dll"));
    }

    [Test]
    public async Task FindLatestModuleAssemblies_ReportsNewestBuildPerModuleAndSkipsSupportAssemblies()
    {
        using var deploy = new TempDeployTree();
        deploy.CreateBuild("20260101120000000", "BimContour.Revit.ParameterChecker.10", "BimContour.Revit.Sample.10");
        var newest = deploy.CreateBuild(
            "20260102120000000",
            "BimContour.Revit.ParameterChecker.11",
            "BimContour.Revit.ParameterChecker.Core.11",
            "BimContour.Revit.NewModule.11",
            "BimContour.Revit.Ui.11",
            "BimContour.Revit.Ui.Core.11");

        var modules = HotReloadLocator.FindLatestModuleAssemblies(deploy.Root);

        await Assert.That(modules.Count).IsEqualTo(3);
        await Assert.That(modules["BimContour.Revit.ParameterChecker"])
            .IsEqualTo(Path.Combine(newest, "BimContour.Revit.ParameterChecker.11.dll"));
        await Assert.That(modules["BimContour.Revit.NewModule"])
            .IsEqualTo(Path.Combine(newest, "BimContour.Revit.NewModule.11.dll"));
        await Assert.That(modules["BimContour.Revit.Sample"])
            .IsEqualTo(Path.Combine(deploy.Root, "20260101120000000", "BimContour.Revit.Sample.10.dll"));
        await Assert.That(modules.ContainsKey("BimContour.Revit.ParameterChecker.Core")).IsFalse();
        await Assert.That(modules.ContainsKey("BimContour.Revit.Ui")).IsFalse();
    }

    [Test]
    public async Task FindLatestModuleAssemblies_MissingRootOrNonTimestampFolders_IsEmpty()
    {
        using var deploy = new TempDeployTree();
        deploy.CreateBuild("staging", "BimContour.Revit.Sample.10");

        await Assert.That(HotReloadLocator.FindLatestModuleAssemblies(deploy.Root).Count).IsEqualTo(0);
        await Assert.That(HotReloadLocator.FindLatestModuleAssemblies(Path.Combine(deploy.Root, "missing")).Count).IsEqualTo(0);
    }

    [Test]
    public async Task FindNewModuleAssemblies_MissingFolder_IsEmpty()
    {
        var missing = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

        var modules = HotReloadLocator.FindNewModuleAssemblies(missing);

        await Assert.That(modules.Count).IsEqualTo(0);
    }

    private sealed class TempDeployTree : IDisposable
    {
        private readonly string _baseDirectory;

        public TempDeployTree()
        {
            _baseDirectory = Path.Combine(Path.GetTempPath(), "bimcontour-hot-reload-" + Path.GetRandomFileName());
            Root = Path.Combine(_baseDirectory, "BimContour.Revit.Host");
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public string CreateBuild(string stamp, params string[] assemblyNames)
        {
            var directory = Path.Combine(Root, stamp);
            Directory.CreateDirectory(directory);

            foreach (var assemblyName in assemblyNames)
                File.WriteAllText(Path.Combine(directory, assemblyName + ".dll"), string.Empty);

            return directory;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_baseDirectory, recursive: true);
            }
            catch (IOException)
            {
                // A temp directory that cannot be removed must not fail the test.
            }
        }
    }
}
