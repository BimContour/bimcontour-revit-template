using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BimContour.Revit.Ui.Settings;

/// <summary>
///     Loads and saves a settings object as JSON under the shared data root
///     (<c>C:\Users\Public\Documents\BimContour\&lt;subfolder&gt;</c>, see <see cref="BimContourPaths" />).
/// </summary>
/// <remarks>
///     Serialization uses <see cref="DataContractJsonSerializer" /> (base class library) rather than
///     <c>System.Text.Json</c>: in a Debug Revit process other add-ins preload conflicting
///     <c>System.Text.Json</c>/<c>Microsoft.Bcl.AsyncInterfaces</c> versions (RevitLookup embeds its own
///     copy), and the resulting <see cref="FileNotFoundException" /> silently killed every settings
///     save. <c>UseSimpleDictionaryFormat</c> keeps the <c>ColumnWidths</c> dictionary in the same
///     object form the old <c>System.Text.Json</c> files used, so existing settings stay readable.
/// </remarks>
public sealed class JsonSettingsStore<T> where T : class, new()
{
    private readonly string _filePath;
    private readonly Func<T, T>? _normalize;

    /// <param name="subfolder">The folder under the shared data root, e.g. the plugin name.</param>
    /// <param name="fileName">The settings file name.</param>
    /// <param name="normalize">
    ///     Optional hook applied to the deserialized object (and to the fallback instance) before it is
    ///     returned, e.g. to fill in values missing from older files.
    /// </param>
    public JsonSettingsStore(string subfolder, string fileName = "settings.json", Func<T, T>? normalize = null)
    {
        var directory = Path.Combine(BimContourPaths.Root, subfolder);

        _filePath = Path.Combine(directory, fileName);
        _normalize = normalize;
    }

    /// <summary>
    ///     Loads the settings, returning defaults when the file is absent or unreadable.
    /// </summary>
    public T Load()
    {
        T settings;
        if (!File.Exists(_filePath))
        {
            settings = new T();
        }
        else
        {
            try
            {
                using var stream = File.OpenRead(_filePath);
                settings = Serializer().ReadObject(stream) as T ?? new T();
            }
            catch (Exception)
            {
                settings = new T();
            }
        }

        return Normalize(settings);
    }

    /// <summary>
    ///     Persists the settings.
    /// </summary>
    public void Save(T settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        using var stream = new MemoryStream();
        Serializer().WriteObject(stream, settings);
        File.WriteAllBytes(_filePath, stream.ToArray());
    }

    private T Normalize(T settings) => _normalize?.Invoke(settings) ?? settings;

    private static DataContractJsonSerializer Serializer() => new(typeof(T), new DataContractJsonSerializerSettings
    {
        UseSimpleDictionaryFormat = true
    });
}
