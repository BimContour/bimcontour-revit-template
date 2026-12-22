using System.Globalization;
using System.Text;
using System.Text.Json;
using IconService;
using SkiaSharp;
using Svg.Skia;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    string? root = null;
    var force = false;
    var cacheDir = Path.Combine(Directory.GetCurrentDirectory(), "tooling", "icon-service", ".cache");
    var manifests = new List<string>();

    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--root":
                root = args[++i];
                break;
            case "--cache":
                cacheDir = Path.GetFullPath(args[++i]);
                break;
            case "--force":
                force = true;
                break;
            default:
                if (!args[i].StartsWith("--"))
                    manifests.Add(args[i]);
                break;
        }
    }

    if (root is not null)
        manifests.AddRange(DiscoverManifests(root));
    else if (manifests.Count == 0)
        manifests.AddRange(DiscoverManifests(Directory.GetCurrentDirectory()));

    if (manifests.Count == 0)
    {
        Console.Error.WriteLine("Не найдено ни одного icons.json. Укажите --root <path> или путь к манифесту.");
        return 1;
    }

    var failures = new List<string>();
    var generated = 0;
    var skipped = 0;

    foreach (var manifestPath in manifests.Distinct())
    {
        Console.WriteLine($"== {Path.GetRelativePath(Directory.GetCurrentDirectory(), manifestPath)}");
        try
        {
            var (gen, skip) = await ProcessManifestAsync(manifestPath, force, cacheDir);
            generated += gen;
            skipped += skip;
        }
        catch (Exception ex)
        {
            failures.Add($"{manifestPath}: {ex.Message}");
            Console.Error.WriteLine($"   ОШИБКА: {ex.Message}");
        }
    }

    Console.WriteLine();
    Console.WriteLine($"Сгенерировано: {generated}, пропущено (уже есть): {skipped}.");
    if (failures.Count > 0)
    {
        Console.Error.WriteLine("Не удалось:");
        foreach (var f in failures)
            Console.Error.WriteLine($"   - {f}");
        return 1;
    }

    return 0;
}

static IEnumerable<string> DiscoverManifests(string root)
{
    var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "bin", "obj", "node_modules", ".git", ".cache", ".vs", "packages" };

    foreach (var file in Directory.EnumerateFiles(root, "icons.json", SearchOption.AllDirectories))
    {
        var rel = Path.GetRelativePath(root, file);
        var parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (parts.Any(part => skip.Contains(part)))
            continue;

        yield return file;
    }
}

static async Task<(int generated, int skipped)> ProcessManifestAsync(string manifestPath, bool force, string cacheDir)
{
    var manifestDir = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
    var manifest = JsonSerializer.Deserialize<IconManifest>(
            await File.ReadAllTextAsync(manifestPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
        ?? throw new InvalidOperationException("не удалось прочитать манифест");

    var outputDir = Path.GetFullPath(Path.Combine(manifestDir, manifest.OutputDir ?? "Resources/Icons"));
    var defaultColor = ParseColor(manifest.Color ?? "#1E1E1E");

    var generated = 0;
    var skipped = 0;

    foreach (var icon in manifest.Icons)
    {
        var color = icon.Color is null ? defaultColor : ParseColor(icon.Color);

        foreach (var output in icon.Outputs)
        {
            var targetPath = Path.Combine(outputDir, output.File);
            if (File.Exists(targetPath) && !force)
            {
                skipped++;
                Console.WriteLine($"   ~ {output.File}");
                continue;
            }

            var svgText = await GetSvgAsync(icon.Symbol, cacheDir);
            var png = RenderPng(svgText, output.Size, color);

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            if (output.Format.Equals("ico", StringComparison.OrdinalIgnoreCase))
                IcoWriter.WritePngAsIco(targetPath, output.Size, png);
            else
                await File.WriteAllBytesAsync(targetPath, png);

            generated++;
            Console.WriteLine($"   + {output.File}  ({icon.Symbol}, {output.Size}px)");
        }
    }

    return (generated, skipped);
}

static async Task<string> GetSvgAsync(string symbol, string cacheDir)
{
    var cachePath = Path.Combine(cacheDir, "mdi", symbol + ".svg");
    if (File.Exists(cachePath))
        return await File.ReadAllTextAsync(cachePath);

    var url = $"https://cdn.jsdelivr.net/npm/@mdi/svg@latest/svg/{symbol}.svg";
    using var http = new HttpClient();

    HttpResponseMessage response;
    try
    {
        response = await http.GetAsync(url);
    }
    catch (Exception ex)
    {
        throw new InvalidOperationException($"не удалось скачать {url}: {ex.Message}");
    }

    if (!response.IsSuccessStatusCode)
        throw new InvalidOperationException($"символ '{symbol}' не найден (HTTP {(int)response.StatusCode}): {url}");

    var svg = await response.Content.ReadAsStringAsync();
    Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
    await File.WriteAllTextAsync(cachePath, svg);
    return svg;
}

static byte[] RenderPng(string svgText, int size, SKColor color)
{
    using var svg = new SKSvg();
    using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svgText));
    var picture = svg.Load(stream);
    if (picture is null)
        throw new InvalidOperationException("не удалось распарсить SVG");

    var bounds = picture.CullRect;
    var scaleX = bounds.Width <= 0 ? 1f : size / bounds.Width;
    var scaleY = bounds.Height <= 0 ? 1f : size / bounds.Height;

    using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
    var canvas = surface.Canvas;
    canvas.Clear(SKColors.Transparent);

    canvas.Save();
    canvas.Scale(scaleX, scaleY);
    canvas.DrawPicture(picture);
    canvas.Restore();

    // Tint the glyph to the target colour through its alpha mask (SrcIn keeps source colour, dest alpha).
    using (var paint = new SKPaint { Color = color, BlendMode = SKBlendMode.SrcIn, IsAntialias = true })
    {
        canvas.DrawRect(0, 0, size, size, paint);
    }

    using var image = surface.Snapshot();
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    return data.ToArray();
}

static SKColor ParseColor(string hex)
{
    var h = hex.TrimStart('#');
    return h.Length switch
    {
        6 => new SKColor(
            byte.Parse(h.Substring(0, 2), NumberStyles.HexNumber),
            byte.Parse(h.Substring(2, 2), NumberStyles.HexNumber),
            byte.Parse(h.Substring(4, 2), NumberStyles.HexNumber)),
        8 => new SKColor(
            byte.Parse(h.Substring(0, 2), NumberStyles.HexNumber),
            byte.Parse(h.Substring(2, 2), NumberStyles.HexNumber),
            byte.Parse(h.Substring(4, 2), NumberStyles.HexNumber),
            byte.Parse(h.Substring(6, 2), NumberStyles.HexNumber)),
        _ => throw new InvalidOperationException($"неверный цвет: {hex}")
    };
}
