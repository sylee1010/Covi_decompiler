using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DecompDiff.App.Services;
using DecompDiff.App.ViewModels;
using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Services;
using DecompDiff.Decompiler;
using DecompDiff.Diff;
using Microsoft.Extensions.DependencyInjection;

namespace DecompDiff.App;

public partial class App : Application
{
    private ServiceProvider? _services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);
        if (!await PrepareBundleAsync())
        {
            Shutdown(1);
            return;
        }

        var settings = DecompilerSettingsStore.Load();
        var logger = new FileWorkLogger();
        var processes = new ProcessExecutor();
        var engine = DecompilerEngineFactory.Create(settings, processes, logger);

        var services = new ServiceCollection();
        services.AddSingleton(settings);
        services.AddSingleton<IWorkLogger>(logger);
        services.AddSingleton<IProcessExecutor>(processes);
        services.AddSingleton(engine);
        services.AddSingleton<IDiffService, DiffService>();
        services.AddSingleton<IClassFileInspector, ClassFileInspector>();
        services.AddSingleton<IComparisonReportWriter, ComparisonReportWriter>();
        services.AddSingleton<IFileDialogService, WpfFileDialogService>();
        services.AddSingleton<IClipboardService, WpfClipboardService>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
        _services = services.BuildServiceProvider();

        var window = _services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();
    }

    private async Task<bool> PrepareBundleAsync()
    {
        if (!PortableBundleExtractor.NeedsExtract())
        {
            return true;
        }

        var previous = ShutdownMode;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var splash = new Window
        {
            Title = "CS.Decomp",
            Width = 460,
            Height = 150,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.NoResize,
            FontFamily = new System.Windows.Media.FontFamily("Malgun Gothic"),
            Content = new TextBlock
            {
                Text = "처음 실행입니다. Java 런타임을 준비하고 있습니다.",
                Margin = new Thickness(24),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 15
            }
        };
        splash.Show();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        try
        {
            await Task.Run(PortableBundleExtractor.ExtractEmbedded);
            return true;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                "Java 런타임을 준비하지 못했습니다." + Environment.NewLine + exception.Message,
                "CS.Decomp",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
        finally
        {
            splash.Close();
            ShutdownMode = previous;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs args)
    {
        try
        {
            _services?.GetService<IWorkLogger>()?.Error(args.Exception.ToString());
        }
        catch
        {
        }

        MessageBox.Show(
            "예기치 않은 오류가 발생했습니다." + Environment.NewLine + args.Exception.Message,
            "CS.Decomp",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        args.Handled = true;
    }
}
