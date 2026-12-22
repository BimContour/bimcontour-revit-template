using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The confirmation dialog and a dry run show a concrete impact estimate instead of a bare tool
///     name: «delete_element» must say how many elements the request deletes, and a read-only tool must
///     say that nothing changes. The estimate is derived from the request only, so it is safe to show
///     before every modification.
/// </summary>
public sealed class CommandPreviewTests
{
    [Test]
    public async Task DeleteCountsTheRequestedIds()
    {
        var text = CommandPreview.Describe(
            "delete_element",
            new JObject { ["elementIds"] = new JArray(101, 102, 103) },
            isRussian: true);

        await Assert.That(text).Contains("3");
    }

    [Test]
    public async Task RoomCreationCountsTheDataArray()
    {
        var arguments = new JObject
        {
            ["data"] = new JArray(new JObject(), new JObject())
        };

        var text = CommandPreview.Describe("create_room", arguments, isRussian: false);

        await Assert.That(text).Contains("2");
        await Assert.That(text.Contains("Rooms", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task ColorSplashNamesTheCategoryAndParameter()
    {
        var text = CommandPreview.Describe(
            "color_splash",
            new JObject { ["categoryName"] = "OST_Walls", ["parameterName"] = "Комментарии" },
            isRussian: true);

        await Assert.That(text).Contains("OST_Walls");
        await Assert.That(text).Contains("Комментарии");
    }

    [Test]
    public async Task OperateElementNamesTheActionAndCount()
    {
        var text = CommandPreview.Describe(
            "operate_element",
            new JObject { ["data"] = new JObject { ["action"] = "hide", ["elementIds"] = new JArray(1, 2) } },
            isRussian: false);

        await Assert.That(text).Contains("hide");
        await Assert.That(text).Contains("2");
    }

    [Test]
    public async Task ReadOnlyToolSaysNothingChanges()
    {
        var text = CommandPreview.Describe("get_selected_elements", null, isRussian: true);

        await Assert.That(text.Contains("не меняются", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task TagRoomsWithoutIdsSaysAllRooms()
    {
        var text = CommandPreview.Describe("tag_rooms", new JObject(), isRussian: false);

        await Assert.That(text.Contains("every room", StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    [Test]
    public async Task UnknownToolFallsBackToItsDescription()
    {
        var text = CommandPreview.Describe("phantom_tool", new JObject(), isRussian: true);

        await Assert.That(text.Contains("phantom_tool", StringComparison.Ordinal)).IsTrue();
    }
}
