/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SiaEdit.Services;
using SiaEdit.ViewModels;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Composition;

namespace SiaEdit;

public partial class App : Application
{
    /// Признак «программа закрывается совсем» — иначе крестик только прячет окно.
    internal static bool IsShuttingDown;

    /// Показывать ли иконку в трее (режим «Без трея» в общих настройках её выключает).
    internal static bool TrayVisible = true;

    private static bool IsWebViewProblem(Exception? e)
    {
        for (var x = e; x is not null; x = x.InnerException)
        {
            var text = x.GetType().FullName + " " + x.Message;
            if (text.Contains("WebView", StringComparison.OrdinalIgnoreCase)
                || text.Contains("E_ACCESSDENIED", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private TrayIcon? _tray;
    private MainWindow? _window;
    private MainViewModel? _vm;
    private readonly List<(NativeMenuItem Item, string Key)> _trayTexts = new();
    private readonly DateTime _startedAt = DateTime.UtcNow;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public static void SetTrayVisible(bool visible)
    {
        TrayVisible = visible;
        if (Current is App app && app._tray is { } tray) tray.IsVisible = visible;
    }

    internal static WindowIcon? LoadAppIcon()
    {
        try
        {
            using var raw = typeof(App).Assembly.GetManifestResourceStream("SiaEdit.Assets.icon.ico");
            if (raw is null) return null;
            var ms = new MemoryStream();
            raw.CopyTo(ms);
            ms.Position = 0;
            return new WindowIcon(ms);
        }
        catch { return null; }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            Program.LogCrash("UI", e.Exception);
            if (IsWebViewProblem(e.Exception)) WebViewState.Failed = true;
            e.Handled = true;
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            string baseDir = AppContext.BaseDirectory;

            Localizer.Instance.Initialize(Path.Combine(baseDir, "lang"));
            Assembly assembly = Assembly.GetExecutingAssembly();
            string manifestResource = assembly.GetManifestResourceNames()
                .Single(n => n.EndsWith("ui.manifest.json", StringComparison.Ordinal));
            string manifestJson;
            using (Stream manifest = assembly.GetManifestResourceStream(manifestResource)
                                      ?? throw new InvalidOperationException("ui.manifest.json не встроен в SiaEdit"))
            using (var reader = new StreamReader(manifest, Encoding.UTF8))
                manifestJson = reader.ReadToEnd();

            var host = new EditProgramHost();
            SiaUiRuntime runtime = SiaUiBootstrap.Use(SiaManifestLoader.Load(manifestJson), host,
                Path.Combine(baseDir, "ui.json"), Path.Combine(baseDir, "config.json"));
            runtime.ApplyToApplication();
            TrayVisible = !EditUi.NoTray;
            ProgramLog.Write($"UI: инициализация, start_in_tray={runtime.State.StartInTray}, no_tray={EditUi.NoTray}");

            _vm = new MainViewModel(host);
            var icon = LoadAppIcon();
            _window = new MainWindow(runtime, _vm);
            if (icon is not null) _window.Icon = icon;
            host.UpdateCheckHandler = _window.CheckUpdatesFromHeader;
            host.AssociationsHandler = _window.OpenAssociationsFromHeader;

            var menu = new NativeMenu();
            _trayTexts.Clear();

            NativeMenuItem Item(string key)
            {
                var item = new NativeMenuItem(Localizer.Instance[key]);
                _trayTexts.Add((item, key));
                return item;
            }

            var openItem = Item("tray.open");
            openItem.Click += (_, _) => ShowMainWindow();
            menu.Add(openItem);

            var newItem = Item("tray.new");
            newItem.Click += (_, _) => _vm?.NewFile();
            menu.Add(newItem);

            var copyMenu = new NativeMenu();
            var fullToFile = Item("tray.full_file");
            fullToFile.Click += (_, _) => ScreenshotTools.WholeScreen(true);
            copyMenu.Add(fullToFile);
            var fullToBuffer = Item("tray.full_buffer");
            fullToBuffer.Click += (_, _) => ScreenshotTools.WholeScreen(false);
            copyMenu.Add(fullToBuffer);
            copyMenu.Add(new NativeMenuItemSeparator());
            var areaToFile = Item("tray.region_file");
            areaToFile.Click += (_, _) => ScreenshotTools.Region(true);
            copyMenu.Add(areaToFile);
            var areaToBuffer = Item("tray.region_buffer");
            areaToBuffer.Click += (_, _) => ScreenshotTools.Region(false);
            copyMenu.Add(areaToBuffer);
            copyMenu.Add(new NativeMenuItemSeparator());
            var windowToFile = Item("tray.window_file");
            windowToFile.Click += (_, _) => ScreenshotTools.WindowUnderClick(true);
            copyMenu.Add(windowToFile);
            var windowToBuffer = Item("tray.window_buffer");
            windowToBuffer.Click += (_, _) => ScreenshotTools.WindowUnderClick(false);
            copyMenu.Add(windowToBuffer);
            var copyModeItem = Item("tray.copy_modes");
            copyModeItem.Menu = copyMenu;
            menu.Add(copyModeItem);
            menu.Add(new NativeMenuItemSeparator());

            var exitItem = Item("tray.exit");
            exitItem.Click += (_, _) =>
            {
                IsShuttingDown = true;
                desktop.Shutdown();
            };
            menu.Add(exitItem);

            _tray = new TrayIcon
            {
                Icon = icon,
                ToolTipText = Localizer.Instance["tray.tooltip"],
                IsVisible = TrayVisible,
                Menu = menu
            };
            ScreenshotTools.Notice = text =>
            {
                if (_tray is not null) _tray.ToolTipText = Localizer.Instance["tray.tooltip"] + " — " + text;
            };
            ScreenshotTools.Owner = _window;

            _tray.Clicked += (_, _) =>
            {
                if ((DateTime.UtcNow - _startedAt).TotalSeconds < 3) return;
                ShowMainWindow();
            };

            var icons = new TrayIcons();
            TrayIcon.SetIcons(this, icons);
            icons.Add(_tray);

            Localizer.Instance.PropertyChanged += (_, _) => Dispatcher.UIThread.Post(UpdateTrayLocalization);

            // «Запускать свёрнуто в трей»: не назначаем окно главному окну жизненного
            // цикла (иначе Avalonia покажет его сама) и не зовём Show(). При этом
            // API уже поднят в конструкторе модели, а трей и фоновые операции живут.
            if (runtime.State.StartInTray)
            {
                _window.ShowInTaskbar = false;
            }
            else
            {
                desktop.MainWindow = _window;
                _window.WindowState = WindowState.Maximized;
                _window.Show();
            }

            var cli = Environment.GetCommandLineArgs();
            if (cli.Contains("--shot-region-file")) Dispatcher.UIThread.Post(() => ScreenshotTools.Region(true));
            if (cli.Contains("--shot-region-buffer")) Dispatcher.UIThread.Post(() => ScreenshotTools.Region(false));

            var file = Program.FirstFilePath(Environment.GetCommandLineArgs().Skip(1).ToArray());
            if (file is not null)
                Dispatcher.UIThread.Post(() =>
                {
                    // Открытие файла — явное действие пользователя. Оно обязано
                    // показать окно даже при настройке «Запускать свёрнуто в трей».
                    ShowMainWindow();
                    _vm?.OpenPath(file);
                });

            desktop.Exit += (_, _) =>
            {
                _vm?.Dispose();
                _tray?.Dispose();
                _tray = null;
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void UpdateTrayLocalization()
    {
        foreach (var (item, key) in _trayTexts) item.Header = Localizer.Instance[key];
        if (_tray is not null) _tray.ToolTipText = Localizer.Instance["tray.tooltip"];
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    internal void ShowMainWindow()
    {
        if (_window is null) return;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = _window;
            _window.ShowInTaskbar = true;
            if (!_window.IsVisible) _window.Show();
        // Normal→Maximized после Show: у скрытого или свёрнутого окна одна
        // только установка Maximized до показа может не дойти до платформы.
        _window.WindowState = WindowState.Normal;
        _window.WindowState = WindowState.Maximized;
        if (!_window.Topmost)
        {
            _window.Topmost = true;
            _window.Topmost = false;
        }
        _window.Activate();
        var handle = _window.TryGetPlatformHandle();
        if (handle is not null) SetForegroundWindow(handle.Handle);
        ProgramLog.Write($"показ главного окна: visible={_window.IsVisible}, state={_window.WindowState}, handle={(handle is not null)}");
    }
}
