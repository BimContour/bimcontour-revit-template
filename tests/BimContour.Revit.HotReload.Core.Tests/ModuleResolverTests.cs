using BimContour.Revit.HotReload.Core.Modules;

namespace BimContour.Revit.HotReload.Core.Tests;

public sealed class ModuleResolverTests
{
    private static ModuleManifest Module(string id, string version = "1.0.0", params ModuleDependency[] dependencies) => new()
    {
        Id = id,
        Version = version,
        SupportedHostVersions = ">=1.0.0 <2.0.0",
        SupportedRevitVersions = "2022-2027",
        Dependencies = dependencies.ToList()
    };

    private static ModuleDependency Depends(string id, string range = "*") => new(id, range);

    [Test]
    public async Task ResolvesDependenciesFirstThenStableIdOrder()
    {
        var plan = ModuleResolver.Resolve(new[]
        {
            Module("acme.ribbon", "1.2.0", Depends("acme.core", ">=1.0.0 <2.0.0")),
            Module("acme.zeta"),
            Module("acme.core", "1.4.0")
        }, "1.0.0", "2024");

        await Assert.That(plan.HasErrors).IsFalse();
        await Assert.That(plan.LoadOrder.Select(item => item.Id).ToArray())
            .IsEquivalentTo(new[] { "acme.core", "acme.zeta", "acme.ribbon" });
        await Assert.That(plan.LoadOrder[0].Id).IsEqualTo("acme.core");
        await Assert.That(plan.LoadOrder[2].Id).IsEqualTo("acme.ribbon");
    }

    [Test]
    public async Task MissingDependencyBlocksTheDependent()
    {
        var plan = ModuleResolver.Resolve(new[]
        {
            Module("acme.ui", "1.0.0", Depends("acme.missing", ">=1.0.0")),
            Module("acme.healthy")
        }, "1.0.0", "2024");

        await Assert.That(plan.Issues.Any(item => item.Code == "missing_dependency" && item.ModuleId == "acme.ui")).IsTrue();
        await Assert.That(plan.LoadOrder.Select(item => item.Id).ToArray()).IsEquivalentTo(new[] { "acme.healthy" });
        await Assert.That(plan.Blocked.Any(item => item.Id == "acme.ui")).IsTrue();
    }

    [Test]
    public async Task DependencyCycleIsRejectedAndExplained()
    {
        var plan = ModuleResolver.Resolve(new[]
        {
            Module("acme.a", "1.0.0", Depends("acme.b")),
            Module("acme.b", "1.0.0", Depends("acme.a"))
        }, "1.0.0", "2024");

        await Assert.That(plan.Issues.Count(item => item.Code == "dependency_cycle")).IsGreaterThanOrEqualTo(2);
        await Assert.That(plan.Issues.Any(item => item.Message.Contains("acme.a") && item.Message.Contains("acme.b"))).IsTrue();
        await Assert.That(plan.LoadOrder.Count).IsEqualTo(0);
    }

    [Test]
    public async Task RejectsIncompatibleHostRevitAndDependencyVersions()
    {
        var oldHost = Module("acme.oldhost");
        oldHost.SupportedHostVersions = ">=1.0.1 <2.0.0";
        var oldRevit = Module("acme.oldrevit");
        oldRevit.SupportedRevitVersions = "2022-2024";
        var plan = ModuleResolver.Resolve(new[]
        {
            oldHost,
            oldRevit,
            Module("acme.core", "1.0.0"),
            Module("acme.addon", "1.0.0", Depends("acme.core", ">=2.0.0"))
        }, "1.0.0", "2025");

        await Assert.That(plan.Issues.Any(item => item.Code == "incompatible_host" && item.ModuleId == "acme.oldhost")).IsTrue();
        await Assert.That(plan.Issues.Any(item => item.Code == "incompatible_revit" && item.ModuleId == "acme.oldrevit")).IsTrue();
        await Assert.That(plan.Issues.Any(item => item.Code == "incompatible_dependency" && item.ModuleId == "acme.addon")).IsTrue();
        await Assert.That(plan.LoadOrder.Select(item => item.Id).ToArray()).IsEquivalentTo(new[] { "acme.core" });
    }

    [Test]
    public async Task DisabledDependencyPreventsDependentAndDisabledModulesStayInactive()
    {
        var settings = ModuleProfileSettings.Normalize(null);
        settings.ActiveProfile = "review";
        settings.Profiles["review"] = new ModuleProfileDefinition { EnabledModules = { "acme.core", "acme.ribbon" } };
        var plan = ModuleResolver.Resolve(new[]
        {
            Module("acme.core"),
            Module("acme.ribbon", "1.0.0", Depends("acme.core")),
            Module("acme.optional")
        }, "1.0.0", "2024", settings.IsEnabled);

        await Assert.That(plan.LoadOrder.Select(item => item.Id).ToArray()).IsEquivalentTo(new[] { "acme.core", "acme.ribbon" });
        await Assert.That(plan.Disabled.Any(item => item.Id == "acme.optional")).IsTrue();
        await Assert.That(plan.LoadOrder.Any(item => item.Id == "acme.optional")).IsFalse();

        settings.Profiles["review"] = new ModuleProfileDefinition { EnabledModules = { "acme.ribbon" } };
        var blocked = ModuleResolver.Resolve(new[]
        {
            Module("acme.core"),
            Module("acme.ribbon", "1.0.0", Depends("acme.core"))
        }, "1.0.0", "2024", settings.IsEnabled);
        await Assert.That(blocked.Issues.Any(item => item.Code == "dependency_disabled" && item.ModuleId == "acme.ribbon")).IsTrue();
        await Assert.That(blocked.LoadOrder.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ProfileNormalizesMissingDefaultsAndExclusionsWin()
    {
        var settings = ModuleProfileSettings.Normalize(new ModuleProfileSettings
        {
            ActiveProfile = "custom",
            Profiles = { ["custom"] = new ModuleProfileDefinition { EnabledModules = { "*" }, DisabledModules = { "acme.unwanted" } } }
        });
        await Assert.That(settings.IsEnabled("acme.any")).IsTrue();
        await Assert.That(settings.IsEnabled("acme.unwanted")).IsFalse();
        await Assert.That(settings.Profiles.ContainsKey("default")).IsTrue();
        await Assert.That(settings.Profiles.ContainsKey("minimal")).IsTrue();
        settings.ActiveProfile = "minimal";
        await Assert.That(settings.IsEnabled("bimcontour.sample")).IsTrue();
        await Assert.That(settings.IsEnabled("bimcontour.parameterchecker")).IsFalse();
    }

    [Test]
    public async Task DuplicateModuleIdsAndInvalidManifestAreReported()
    {
        var duplicate = Module("acme.duplicate");
        var invalid = Module("acme.invalid", "not-semver");
        var plan = ModuleResolver.Resolve(new[] { duplicate, Module("acme.duplicate"), invalid, Module("acme.ok") },
            "1.0.0", "2024");
        await Assert.That(plan.Issues.Any(item => item.Code == "duplicate_module_id")).IsTrue();
        await Assert.That(plan.Issues.Any(item => item.Code == "invalid_manifest" && item.ModuleId == "acme.invalid")).IsTrue();
        await Assert.That(plan.LoadOrder.Select(item => item.Id).ToArray()).IsEquivalentTo(new[] { "acme.ok" });
    }

    [Test]
    public async Task VersionAndRevitRangesAreInclusiveAsDeclared()
    {
        await Assert.That(ModuleVersionRange.Satisfies(">=1.0.0 <2.0.0", "1.9.9")).IsTrue();
        await Assert.That(ModuleVersionRange.Satisfies(">=1.0.0 <2.0.0", "2.0.0")).IsFalse();
        await Assert.That(ModuleVersionRange.Satisfies("*", "7.1.2")).IsTrue();
        await Assert.That(ModuleVersionRange.SupportsRevit("2022-2027", "2027")).IsTrue();
        await Assert.That(ModuleVersionRange.SupportsRevit("2022-2027", "2028")).IsFalse();
        await Assert.That(ModuleVersionRange.SupportsRevit("2024,2026", "2025")).IsFalse();
        await Assert.That(ModuleVersionRange.SupportsRevit("2024,2026", "2026.1")).IsTrue();
    }
}
