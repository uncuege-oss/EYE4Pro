using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using System.Linq;
using Avalonia.Markup.Xaml;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.App.Views;
using System;
using System.Reflection;
using Kst.Acoustics.App.Bina.Views;

namespace Kst.Acoustics.App;

public partial class App : Application
{
    public static string VersionLabel { get; } = GetVersionLabel();

    private static string GetVersionLabel()
    {
        var assembly = typeof(App).Assembly;
        var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = informationalVersion?.Split('+', 2)[0] ?? assembly.GetName().Version?.ToString(3);
        return $"Sürüm {version ?? "bilinmiyor"}";
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            try
            {
                var directory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EYE4PRO");
                System.IO.Directory.CreateDirectory(directory);
                System.IO.File.AppendAllText(System.IO.Path.Combine(directory, "crash.log"),
                    $"{DateTimeOffset.Now:O} · {VersionLabel}{Environment.NewLine}{e.ExceptionObject}{Environment.NewLine}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (OperatingSystem.IsWindows())
                BinaFileAssociation.RegisterPublishedExecutable();

            if (desktop.Args is [var path] &&
                (path.EndsWith(".e4bina", StringComparison.OrdinalIgnoreCase) ||
                 path.EndsWith(".e4bina.json", StringComparison.OrdinalIgnoreCase)))
            {
                var bina = new BinaGeometriWindow(() => new EngineeringHomeWindow());
                bina.Opened += (_, _) => bina.DosyaAc(path);
                desktop.MainWindow = bina;
            }
            else if (desktop.Args is [var insulationPath] && insulationPath.EndsWith(".e4p03", StringComparison.OrdinalIgnoreCase))
            {
                desktop.MainWindow = new SoundInsulationWindow(() => new EngineeringHomeWindow(), insulationPath);
            }
            else if (desktop.Args is [var panelPath] && panelPath.EndsWith(".e4p02", StringComparison.OrdinalIgnoreCase))
            {
                desktop.MainWindow = new PanelDesignWindow(() => new EngineeringHomeWindow(), panelPath);
            }
            else if (desktop.Args is [var acousticPath] &&
                     acousticPath.EndsWith(".e4p01", StringComparison.OrdinalIgnoreCase))
            {
                var window = new MainWindow { DataContext = new MainWindowViewModel() };
                window.Opened += async (_, _) => await window.OpenProjectPathAsync(acousticPath);
                desktop.MainWindow = window;
            }
            else
            {
                desktop.MainWindow = new SplashWindow();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
