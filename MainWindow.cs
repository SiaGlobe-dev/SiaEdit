/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SiaEdit.Services;
using SiaEdit.ViewModels;
using SiaEdit.Views;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Controls;
using SiaGlobe.UI.Kit.Updates;
using SiaGlobe.UI.Kit.Windows;

namespace SiaEdit;

/// <summary>
/// Тонкое главное окно SiaEdit: SiaShellWindow ядра создаёт шапку, выбор темы и языка,
/// действия, глазик приватности и подвал. Всё прикладное — MainBody (View) и MainViewModel.
/// </summary>
public sealed class MainWindow : SiaShellWindow
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly SiaUiRuntime _runtime;
    private readonly MainViewModel _vm;
    private readonly MainBody _body;
    private readonly SiaPrivacyToggle _privacyToggle;
    private bool _confirmedClose;
    private bool _allowClose;

    public MainWindow(SiaUiRuntime runtime, MainViewModel vm) : base(runtime ?? throw new ArgumentNullException(nameof(runtime)))
    {
        _runtime = runtime;
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        DataContext = vm;

        _body = new MainBody(vm);
        Body = _body;
        vm.AttachSurface(_body);
        vm.AttachDialogs(new AvaloniaDialogs(this, AppContext.BaseDirectory, runtime));
        vm.ScreenshotProvider = path => Dispatcher.UIThread.Invoke(() => CaptureScreenshot(path));
        vm.ThemePickerProvider = () => ThemePickerMode;
        vm.ThemeListPresentProvider = () => ThemeListControl is not null;
        vm.LanguagePickerProvider = () => LanguagePickerMode;
        vm.LanguageListPresentProvider = () => LanguageListControl is not null;
        vm.ShowWindowRequested = () => (Application.Current as App)?.ShowMainWindow();
        vm.TrayVisibilityRequested = () => App.SetTrayVisible(!vm.NoTray);

        _privacyToggle = new SiaPrivacyToggle(runtime);
        SetHeaderRight(_privacyToggle);
        vm.StartApi();

        Opened += (_, _) =>
        {
            vm.OnOpened();
            if (_runtime.State.OpenMaximized) WindowState = WindowState.Maximized;
            Dispatcher.UIThread.Post(() =>
            {
                if (TryGetPlatformHandle() is { } handle) SetForegroundWindow(handle.Handle);
            }, DispatcherPriority.Loaded);
        };

        Closing += (_, e) =>
        {
            if (_allowClose || App.IsShuttingDown) return;
            if (_vm.NoTray)
            {
                App.IsShuttingDown = true;
                e.Cancel = true;
                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                    desktop.Shutdown();
                return;
            }
            if (_vm.Dirty && !_confirmedClose)
            {
                e.Cancel = true;
                _ = ConfirmThenCloseAsync();
                return;
            }
            e.Cancel = true;
            Hide();
        };

        Closed += (_, _) =>
        {
            _vm.Dispose();
            try { _privacyToggle.Dispose(); } catch { }
            try { CurrentSettingsWindow?.Close(); } catch { }
        };
    }

    public void AllowClose() => _allowClose = true;

    private async System.Threading.Tasks.Task ConfirmThenCloseAsync()
    {
        if (!await _vm.ConfirmSaveIfDirtyAsync()) return;
        _confirmedClose = true;
        try { Close(); } finally { _confirmedClose = false; }
    }

    protected override void OnRuntimeChanged()
    {
        base.OnRuntimeChanged();
        _vm?.OnRuntimeChanged();
    }

    /// <summary>Штатная кнопка обновления запускает универсальный SiaSetup; без него показывает окно Kit с ожидаемым путём.</summary>
    public string? CheckUpdatesFromHeader()
    {
        SiaSetupLaunchResult launch = Updater.Start(silent: false);
        if (launch.Started) return Localizer.Instance["status.update_started"];
        _ = SiaUpdateNoticeWindow.ShowAsync(this, _runtime, launch);
        return SiaUpdateNoticeWindow.Message(_runtime, launch);
    }

    /// <summary>Открыть окно ассоциаций файлов из действия шапки.</summary>
    public string? OpenAssociationsFromHeader()
    {
        _vm.OpenAssociations();
        return null;
    }

    /// <summary>Диагностический кадр окна самой программой (RenderTargetBitmap в UI-потоке).</summary>
    private JsonObject CaptureScreenshot(string path)
    {
        try
        {
            int width = Math.Max(1, (int)Math.Ceiling(Bounds.Width));
            int height = Math.Max(1, (int)Math.Ceiling(Bounds.Height));
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(this);
            string full = System.IO.Path.GetFullPath(path);
            string? dir = System.IO.Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
            bitmap.Save(full);
            return new JsonObject
            {
                ["ok"] = true, ["path"] = full, ["width"] = width, ["height"] = height,
                ["version"] = _vm.Version, ["mode"] = _vm.Mode, ["theme"] = _runtime.State.ThemeId
            };
        }
        catch (Exception error)
        {
            return new JsonObject { ["ok"] = false, ["error"] = error.Message };
        }
    }
}
