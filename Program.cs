/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using SiaEdit.Services;

namespace SiaEdit;

internal static class Program
{
    /// <summary>
    /// Сбой пишем в единственный журнал программы — `SiaEdit.log`.
    /// Отдельных crash.log/screenshot.log/updater.log больше нет.
    /// </summary>
    internal static void LogCrash(string where, Exception? ex) => ProgramLog.WriteCrash(where, ex);

    [STAThread]
    public static void Main(string[] args)
    {
        // Снимок экрана из командной строки: --shot-full-file / --shot-full-buffer.
        // Так же работают кнопки меню в трее, но этот путь удобен для ярлыка и проверки.
        if (args.Length > 0 && args[0] is "--shot-full-file" or "--shot-full-buffer")
        {
            ScreenshotTools.WholeScreen(args[0] == "--shot-full-file");
            return;
        }

        // Один экземпляр: вторую копию просим открыть файл в уже запущенной программе.
        using var single = new System.Threading.Mutex(true, @"Local\SiaEdit_SingleInstance", out var createdNew);
        if (!createdNew)
        {
            var file = FirstFilePath(args);
            AskFirstInstance(file);
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("AppDomain", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => LogCrash("Task", e.Exception);

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception e)
        {
            // Сбой не показываем системным окном «Ошибка приложения»: пишем в crash.log
            // (рядом с программой и в %TEMP%) и выходим тихо.
            LogCrash("Main", e);
        }
    }

    /// Первый аргумент, который похож на путь к файлу (перетаскивание, ассоциации).
    internal static string? FirstFilePath(string[] args)
    {
        var candidate = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) && a.Contains('.'));
        return string.IsNullOrWhiteSpace(candidate) ? null : candidate;
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    private static void AskFirstInstance(string? file)
    {
        try
        {
            var cfg = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (!File.Exists(cfg)) return;

            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cfg, System.Text.Encoding.UTF8));
            if (!doc.RootElement.TryGetProperty("port", out var portNode) || !portNode.TryGetInt32(out var port)) return;
            if (port <= 0) return;

            var url = $"http://127.0.0.1:{port}/api/open" + (file is null ? "" : "?path=" + Uri.EscapeDataString(file));
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            http.PostAsync(url, new System.Net.Http.StringContent("{}", System.Text.Encoding.UTF8, "application/json"))
                .Wait(TimeSpan.FromSeconds(5));
        }
        catch { }
    }
}
