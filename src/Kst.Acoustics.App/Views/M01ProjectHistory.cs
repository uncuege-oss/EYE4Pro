using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Kst.Acoustics.App.Controls;

namespace Kst.Acoustics.App.Views;

internal sealed record M01ProjectEntry(string Path, GeometryProjectionMode? View = null,
    int? Source = null, int? Receiver = null, int? Tab = null);

internal static class M01ProjectHistory
{
    private static readonly string Store = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EYE4PRO", "m01-recent.json");

    private static List<M01ProjectEntry> Read()
    {
        try
        {
            return File.Exists(Store) ? JsonSerializer.Deserialize<List<M01ProjectEntry>>(File.ReadAllText(Store)) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    public static M01ProjectEntry? Find(string path) =>
        Read().FirstOrDefault(p => string.Equals(p.Path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));

    public static void Remember(string path, M01ProjectEntry? state = null)
    {
        if (!string.Equals(Path.GetExtension(path), ".e4p01", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            using var mutex = new Mutex(false, "EYE4PRO-M01-RecentProjects");
            try { if (!mutex.WaitOne(150)) return; }
            catch (AbandonedMutexException) { }
            try
            {
                var entries = Read();
                path = Path.GetFullPath(path);
                var previous = entries.Find(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase));
                int position = state is not null && previous is not null ? entries.IndexOf(previous) : 0;
                entries.RemoveAll(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase));
                entries.Insert(Math.Min(position, entries.Count), (state ?? previous ?? new(path)) with { Path = path });
                Directory.CreateDirectory(Path.GetDirectoryName(Store)!);
                File.WriteAllText(Store + ".tmp", JsonSerializer.Serialize(entries.Take(12)));
                File.Move(Store + ".tmp", Store, overwrite: true);
            }
            finally { mutex.ReleaseMutex(); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static void ShowRecent(Button button, Func<string, Task> open)
    {
        var menu = new MenuFlyout();
        foreach (var entry in Read().Where(p => File.Exists(p.Path)))
        {
            var item = new MenuItem { Header = Path.GetFileName(entry.Path) };
            ToolTip.SetTip(item, entry.Path);
            item.Click += async (_, _) => await open(entry.Path);
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "Henüz açılmış proje yok", IsEnabled = false });
        menu.ShowAt(button);
    }

    public static void EnableDrop(Window window, Func<string, Task> open)
    {
        static string? ProjectPath(DragEventArgs e)
        {
            var files = e.DataTransfer.TryGetFiles();
            var path = files is { Length: 1 } ? files[0].TryGetLocalPath() : null;
            return string.Equals(Path.GetExtension(path), ".e4p01", StringComparison.OrdinalIgnoreCase) ? path : null;
        }
        DragDrop.SetAllowDrop(window, true);
        DragDrop.AddDragOverHandler(window, (_, e) =>
        {
            e.DragEffects = ProjectPath(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        });
        DragDrop.AddDropHandler(window, async (_, e) =>
        {
            if (ProjectPath(e) is not { } path) return;
            e.Handled = true;
            await open(path);
        });
    }
}
