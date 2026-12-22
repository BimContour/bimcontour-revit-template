namespace IconService;

/// <summary>
///     Writes a single-image ICO container wrapping a PNG payload.
///     PNG-compressed ICO entries are supported since Windows Vista and load fine via WPF <c>BitmapImage</c>.
/// </summary>
public static class IcoWriter
{
    public static void WritePngAsIco(string path, int size, byte[] pngBytes)
    {
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);

        // ICONDIR
        bw.Write((ushort)0);                 // idReserved
        bw.Write((ushort)1);                 // idType: icon
        bw.Write((ushort)1);                 // idCount

        // ICONDIRENTRY
        bw.Write((byte)Math.Min(size, 256)); // bWidth (0 means 256)
        bw.Write((byte)Math.Min(size, 256)); // bHeight
        bw.Write((byte)0);                   // bColorCount
        bw.Write((byte)0);                   // bReserved
        bw.Write((ushort)1);                 // wPlanes
        bw.Write((ushort)32);                // wBitCount (PNG payload)
        bw.Write((uint)pngBytes.Length);     // dwBytesInRes
        bw.Write((uint)22);                  // dwImageOffset (6 + 16)

        bw.Write(pngBytes);
    }
}
