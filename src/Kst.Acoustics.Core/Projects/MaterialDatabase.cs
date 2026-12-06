using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Kst.Acoustics.Core.Projects;

/// <summary>Paylaşılan malzeme ve favori listelerini süreçler arasında kayıpsız saklar.</summary>
public sealed class MaterialDatabase : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
    private static readonly Lazy<MaterialDatabase> DefaultDatabase = new(() => new MaterialDatabase(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EYE4PRO")));
    public static MaterialDatabase Instance => DefaultDatabase.Value;
    public event Action? Changed;

    private readonly object _gate = new();
    private readonly string _directory;
    private readonly string _favoritesPath;
    private readonly string _mutexName;
    private readonly FileSystemWatcher? _watcher;
    private readonly System.Timers.Timer _debounceTimer;
    private List<AcousticMaterial> _custom = [];
    private Dictionary<string, string> _loadedValues = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _favorites = DefaultFavorites();
    private bool _disposed;
    public string FilePath { get; }
    public string LastStorageError { get; private set; } = string.Empty;

    public MaterialDatabase(string directory)
    {
        _directory = Path.GetFullPath(directory);
        FilePath = Path.Combine(_directory, "materials.json");
        _favoritesPath = Path.Combine(_directory, "material_favorites.json");
        var key = OperatingSystem.IsWindows() ? FilePath.ToUpperInvariant() : FilePath;
        _mutexName = "Eye4ProMaterials_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        _debounceTimer = new System.Timers.Timer(500) { AutoReset = false };
        _debounceTimer.Elapsed += (_, _) => Reload();
        Reload();
        try
        {
            Directory.CreateDirectory(_directory);
            _watcher = new FileSystemWatcher(_directory, "*.json");
            _watcher.Changed += OnFileChanged;
            _watcher.Created += OnFileChanged;
            _watcher.Deleted += OnFileChanged;
            _watcher.Renamed += OnFileChanged;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Debug.WriteLine(ex.Message); }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        if (e.Name is not ("materials.json" or "material_favorites.json")) return;
        lock (_gate)
        {
            if (_disposed) return;
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }
    }

    private static HashSet<string> DefaultFavorites() => MaterialLibrary.Presets
        .Where(m => !m.Id.StartsWith("master_", StringComparison.OrdinalIgnoreCase))
        .Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private List<AcousticMaterial> ReadMaterials()
    {
        var result = new List<AcousticMaterial>();
        if (!File.Exists(FilePath)) return result;
        using var document = JsonDocument.Parse(File.ReadAllText(FilePath));
        foreach (var entry in document.RootElement.EnumerateArray())
            result.Add(ParseMaterialElement(entry) ?? throw new InvalidDataException("Malzeme dosyasında geçersiz kayıt var."));
        return result;
    }

    private HashSet<string> ReadFavorites()
    {
        if (!File.Exists(_favoritesPath)) return DefaultFavorites();
        var ids = JsonSerializer.Deserialize<string[]>(File.ReadAllText(_favoritesPath));
        return (ids ?? throw new InvalidDataException("Favori listesi geçersiz."))
            .Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private void SetLoaded(List<AcousticMaterial> values)
    {
        _custom = values;
        _loadedValues = values.ToDictionary(m => m.Id, m => JsonSerializer.Serialize(m, JsonOpts), StringComparer.OrdinalIgnoreCase);
    }

    private static void WriteAtomic<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, value, JsonOpts);
                output.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private bool InTransaction(Func<bool> operation, out string error)
    {
        lock (_gate)
        {
            error = string.Empty;
            if (_disposed) return false;
            try
            {
                using var mutex = new Mutex(false, _mutexName);
                bool entered;
                try { entered = mutex.WaitOne(TimeSpan.FromSeconds(4)); }
                catch (AbandonedMutexException) { entered = true; }
                if (!entered) throw new IOException("Kütüphane başka bir işlem tarafından kullanılıyor.");
                try { LastStorageError = string.Empty; return operation(); }
                finally { mutex.ReleaseMutex(); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException or InvalidDataException)
            { error = LastStorageError = ex.Message; return false; }
        }
    }

    public void Reload()
    {
        if (InTransaction(() =>
        {
            var materials = ReadMaterials();
            var favorites = ReadFavorites();
            SetLoaded(materials);
            _favorites = favorites;
            return true;
        }, out _)) Changed?.Invoke();
    }

    public IReadOnlyList<AcousticMaterial> BuiltIn => MaterialLibrary.Presets;
    public IReadOnlyList<AcousticMaterial> Custom { get { lock (_gate) return _custom.ToArray(); } }
    public IReadOnlyList<AcousticMaterial> All { get { lock (_gate) return [.. BuiltIn, .. _custom]; } }
    public IReadOnlyList<AcousticMaterial> Favorites
    {
        get
        {
            lock (_gate)
            {
                var items = All.Where(m => _favorites.Contains(m.Id)).ToArray();
                return items.Length > 0 ? items : [MaterialLibrary.Default];
            }
        }
    }

    public bool IsFavorite(string id) { lock (_gate) return _favorites.Contains(id); }
    public void SetFavorite(string id, bool isFavorite) => TrySetFavorite(id, isFavorite, out _);
    public bool TrySetFavorite(string id, bool isFavorite, out string error) => InTransaction(() =>
    {
        var favorites = ReadFavorites();
        if (isFavorite) favorites.Add(id); else favorites.Remove(id);
        WriteAtomic(_favoritesPath, favorites.Order(StringComparer.OrdinalIgnoreCase).ToArray());
        _favorites = favorites;
        return true;
    }, out error);

    private bool ChangeMaterials(Func<List<AcousticMaterial>, bool> edit, out string error)
    {
        bool changed = InTransaction(() =>
        {
            var values = ReadMaterials();
            if (!edit(values)) return false;
            WriteAtomic(FilePath, values);
            SetLoaded(values);
            return true;
        }, out error);
        if (changed) Changed?.Invoke();
        return changed;
    }

    private static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    public bool Add(AcousticMaterial material) => TryAdd(material, out _);
    public bool TryAdd(AcousticMaterial material, out string error)
    {
        bool saved = ChangeMaterials(values =>
        {
            if (BuiltIn.Any(m => SameId(m.Id, material.Id)) || values.Any(m => SameId(m.Id, material.Id))) return false;
            values.Add(material);
            return true;
        }, out error);
        if (!saved && error.Length == 0) error = "Bu kimlikle kayıt zaten var.";
        return saved;
    }

    public bool Update(AcousticMaterial updated) => TryUpdate(updated, out _);
    public bool TryUpdate(AcousticMaterial updated, out string error)
    {
        bool saved = ChangeMaterials(values =>
        {
            var index = values.FindIndex(m => SameId(m.Id, updated.Id));
            if (index < 0) return false;
            values[index] = updated;
            return true;
        }, out error);
        if (!saved && error.Length == 0) error = "Güncellenecek malzeme bulunamadı.";
        return saved;
    }

    public bool Remove(string id) => ChangeMaterials(values => values.RemoveAll(m => SameId(m.Id, id)) > 0, out _);
    public AcousticMaterial? FindById(string id) => All.FirstOrDefault(m => SameId(m.Id, id));

    public void Save() => ChangeMaterials(values =>
    {
        // Yalnız bellekte düzenlenen bantları birleştir, başka süreçten eklenenleri koru.
        foreach (var material in _custom)
        {
            if (_loadedValues.GetValueOrDefault(material.Id) == JsonSerializer.Serialize(material, JsonOpts)) continue;
            var index = values.FindIndex(m => SameId(m.Id, material.Id));
            if (index >= 0) values[index] = material;
        }
        return true;
    }, out _);


    private static AcousticMaterial? ParseMaterialElement(JsonElement el)
    {
        if (!el.TryGetProperty("id", out var idEl) ||
            !el.TryGetProperty("displayName", out var nameEl))
            return null;

        var id   = idEl.GetString();
        var name = nameEl.GetString();
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
            return null;

        // Alpha — eski format 6 eleman, yeni format 8 eleman
        double[] alpha;
        if (el.TryGetProperty("alpha", out var alphaEl) &&
            alphaEl.ValueKind == JsonValueKind.Array)
        {
            var vals = alphaEl.EnumerateArray()
                .Select(v => v.TryGetDouble(out var d) ? Math.Clamp(d, 0, 1) : 0.0)
                .ToArray();

            if (vals.Length == 6)
            {
                // Eski format: [125..4k] → 8 banda genişlet [63, 125..4k, 8k]
                // Eski format: [125, 250, 500, 1k, 2k, 4k] -> 8 bant
                // 63 Hz = 125 Hz değerinin %90'ı (muhafazakar tahmin)
                // 8 kHz = 4 kHz değerinin %85'i (muhafazakar tahmin)
                alpha = [
                    Math.Clamp(vals[0] * 0.9, 0, 1),
                    vals[0], vals[1], vals[2], vals[3], vals[4], vals[5],
                    Math.Clamp(vals[5] * 0.85, 0, 1)
                ];
            }
            else if (vals.Length >= 8)
            {
                alpha = vals[..8];
            }
            else return null;
        }
        else return null;

        // Scattering — eski format: sayı, yeni format: dizi
        double[] scattering;
        if (el.TryGetProperty("scattering", out var scEl))
        {
            if (scEl.ValueKind == JsonValueKind.Array)
            {
                var vals = scEl.EnumerateArray()
                    .Select(v => v.TryGetDouble(out var d) ? Math.Clamp(d, 0, 1) : 0.05)
                    .ToArray();
                scattering = vals.Length >= 8 ? vals[..8]
                    : Enumerable.Repeat(vals.Length > 0 ? vals[0] : 0.05, 8).ToArray();
            }
            else if (scEl.TryGetDouble(out var s))
            {
                scattering = Enumerable.Repeat(Math.Clamp(s, 0, 1), 8).ToArray();
            }
            else
            {
                scattering = Enumerable.Repeat(0.05, 8).ToArray();
            }
        }
        else
        {
            scattering = Enumerable.Repeat(0.05, 8).ToArray();
        }

        var category = el.TryGetProperty("category", out var catEl) ? catEl.GetString() ?? "" : "";
        var note = el.TryGetProperty("note", out var noteEl) ? noteEl.GetString() ?? "" : "";
        var reference = el.TryGetProperty("reference", out var refEl) ? refEl.GetString() ?? "" : "";
        var scatteringDataType = el.TryGetProperty("scatteringDataType", out var sdtEl) ? sdtEl.GetString() ?? "" : "";

        return new AcousticMaterial(id, name, alpha, scattering, category, note, reference, scatteringDataType);
    }

    public (int Added, int Updated) Merge(IEnumerable<AcousticMaterial> materials)
    {
        var incoming = materials.ToArray();
        int added = 0, updated = 0;
        var saved = ChangeMaterials(values =>
        {
            foreach (var material in incoming)
            {
                var index = values.FindIndex(m => SameId(m.Id, material.Id));
                if (index >= 0) { values[index] = material; updated++; }
                else if (!BuiltIn.Any(m => SameId(m.Id, material.Id))) { values.Add(material); added++; }
            }
            return added + updated > 0;
        }, out _);
        return saved ? (added, updated) : (0, 0);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _watcher?.Dispose();
            _debounceTimer.Dispose();
        }
    }
}
