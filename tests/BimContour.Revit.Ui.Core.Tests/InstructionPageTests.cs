using BimContour.Revit.Ui.Docs;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class InstructionPageTests
{
    [Test]
    [Arguments(@"docs-for-user\AssignerClass", false, "en/projects/bimcontour-revit-plugins/assigner-class/")]
    [Arguments("docs-for-user/CurtainWallRounding/", true, "projects/bimcontour-revit-plugins/curtain-wall-rounding/")]
    [Arguments("docs-for-user/Sample", true, "projects/bimcontour-revit-template/")]
    [Arguments("docs-for-user/Mcp", false, "en/projects/mcp/")]
    public async Task OpensLocalizedProject(string folder, bool russian, string path)
    {
        await Assert.That(InstructionPage.Resolve(folder, russian)).IsEqualTo("https://bimcontour.github.io/" + path);
    }

    [Test]
    public async Task CustomModuleKeepsLocalHelp()
    {
        await Assert.That(InstructionPage.Resolve("docs-for-user/WallChecker", false)).IsNull();
    }
}
