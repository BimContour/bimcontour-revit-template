using System.Collections.Generic;
using System.Windows.Media;
// The Nice3point SDK adds global usings for Autodesk.Revit.DB, which also defines "Color".
using Color = System.Windows.Media.Color;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     The 8 moderate tones of the tab colorizer and the slot assignment: the slot of a document
///     is its index in the open order, the tone is that index modulo 8. When a document closes its
///     slot is released and TabColorizer repaints every tab. All brushes are frozen
///     <see cref="SolidColorBrush"/> with translucent alphas (base ~90/255, selected ~135, hover
///     ~115) so they read on both the light and the dark Revit theme (R24+).
///     Only touched on the Revit UI thread.
/// </summary>
internal static class TabPalette
{
    private const byte BaseAlpha = 90;
    private const byte SelectedAlpha = 135;
    private const byte HoverAlpha = 115;

    private static readonly (byte R, byte G, byte B)[] Tones =
    {
        (76, 154, 255),  // синий #4C9AFF
        (87, 199, 133),  // зелёный #57C785
        (240, 160, 90),  // оранжевый #F0A05A
        (176, 124, 232), // фиолетовый #B07CE8
        (76, 201, 192),  // бирюза #4CC9C0
        (242, 120, 159), // розовый #F2789F
        (232, 200, 76),  // жёлтый #E8C84C
        (91, 200, 240),  // циан #5BC8F0
    };

    private static readonly SolidColorBrush[] BaseBrushes = CreateBrushes(BaseAlpha);
    private static readonly SolidColorBrush[] SelectedBrushes = CreateBrushes(SelectedAlpha);
    private static readonly SolidColorBrush[] HoverBrushes = CreateBrushes(HoverAlpha);

    /// <summary>Document pointers in open order; an index is that document's color slot.</summary>
    private static readonly List<long> OpenOrder = new();

    public static SolidColorBrush Base(int slot) => BaseBrushes[slot % Tones.Length];

    public static SolidColorBrush Selected(int slot) => SelectedBrushes[slot % Tones.Length];

    public static SolidColorBrush Hover(int slot) => HoverBrushes[slot % Tones.Length];

    /// <summary>Registers the document pointer if it is new; returns its slot (open-order index).</summary>
    public static int EnsureDocument(long pointer)
    {
        var slot = OpenOrder.IndexOf(pointer);
        if (slot >= 0) return slot;

        OpenOrder.Add(pointer);
        return OpenOrder.Count - 1;
    }

    /// <summary>
    ///     Drops every registered pointer that has no live tab anymore (safety net for a missed
    ///     close event). Returns true when something was dropped, i.e. slots shifted.
    /// </summary>
    public static bool KeepOnly(ICollection<long> live) => OpenOrder.RemoveAll(pointer => !live.Contains(pointer)) > 0;

    public static void Reset() => OpenOrder.Clear();

    private static SolidColorBrush[] CreateBrushes(byte alpha)
    {
        var brushes = new SolidColorBrush[Tones.Length];
        for (var i = 0; i < Tones.Length; i++)
        {
            var (r, g, b) = Tones[i];
            brushes[i] = new SolidColorBrush(Color.FromArgb(alpha, r, g, b));
            brushes[i].Freeze();
        }

        return brushes;
    }
}
