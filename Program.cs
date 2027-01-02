/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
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
        var argText = args.Length == 0 ? "<нет>" : string.Join(" | ", args.Select(a => "\"" + a + "\""));
        // Самая первая точка входа: строка должна появиться ещё до мьютекса,
        // HTTP-запроса и создания UI, иначе ранний сбой или непринятый клик не виден.
        ProgramLog.Write($"ЗАПУСК процесса pid={Environment.ProcessId}, версия={EditProgramHost.VersionText}, exe={Environment.ProcessPath ?? "<unknown>"}, cwd={Environment.CurrentDirectory}, args=[{argText}]");

        try
        {
            // Снимок экрана из командной строки: --shot-full-file / --shot-full-buffer.
            // Так же работают кнопки меню в трее, но этот путь удобен для ярлыка и проверки.
            if (args.Length > 0 && args[0] is "--shot-full-file" or "--shot-full-buffer")
            {
                ProgramLog.Write($"командный режим снимка: {args[0]}");
                ScreenshotTools.WholeScreen(args[0] == "--shot-full-file");
                ProgramLog.Write($"командный режим снимка завершён: {args[0]}");
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                LogCrash("AppDomain.UnhandledException", e.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                LogCrash("TaskScheduler.UnobservedTaskException", e.Exception);
                e.SetObserved();
            };

            // Один экземпляр: вторую копию просим открыть файл в уже запущенной программе.
            bool createdNew;
            using var single = new Mutex(true, @"Local\SiaEdit_SingleInstance", out createdNew);
            var file = FirstFilePath(args);
            ProgramLog.Write($"единственная копия: мьютекс создан={createdNew}, выбранный файл={(file ?? "<нет>")}");
            if (!createdNew)
            {
                ProgramLog.Write($"вторая копия: pid={Environment.ProcessId} передаёт запрос первой копии");
                AskFirstInstance(file);
                ProgramLog.Write($"вторая копия: работа завершена, код выхода 0, файл={(file ?? "<нет>")}");
                return;
            }

            ProgramLog.Write("главная копия: запуск Avalonia");
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            ProgramLog.Write("главная копия: цикл приложения завершён");
        }
        catch (Exception e)
        {
            // Сбой не показываем системным окном: пишем полный стек в единый журнал.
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

    private static string Shorten(string? text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var oneLine = text.Replace('\r', ' ').Replace('\n', ' ');
        return oneLine.Length <= max ? oneLine : oneLine[..max] + "…";
    }

    private static void AskFirstInstance(string? file)
    {
        var cfg = Path.Combine(AppContext.BaseDirectory, "config.json");
        // config.json не входит в поставку: это пользовательское переопределение.
        // Первая копия без файла поднимает API на встроенном порту, поэтому вторая
        // обязана использовать тот же порт, а не выходить с «config.json не найден».
        var port = AppSettingsService.DefaultPort;
        if (!File.Exists(cfg))
        {
            ProgramLog.Write($"вторая копия: config.json не найден — {cfg}; использую встроенный порт {port}");
        }
        else
        {
            try
            {
                ProgramLog.Write($"вторая копия: читаю переопределение порта API — {cfg}");
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cfg, Encoding.UTF8));
                if (doc.RootElement.TryGetProperty("port", out var portNode) && portNode.TryGetInt32(out var configuredPort) && configuredPort > 0)
                {
                    port = configuredPort;
                }
                else
                {
                    ProgramLog.Write($"вторая копия: в config.json нет корректного port; использую встроенный порт {port}");
                }
            }
            catch (Exception ex)
            {
                ProgramLog.WriteCrash($"вторая копия: чтение config.json {cfg}; остаюсь на встроенном порту {port}", ex);
            }
        }

        // Первая копия могла ещё поднимать HTTP API — до 10 попыток с паузой 300 мс.
        Exception? lastError = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var url = $"http://127.0.0.1:{port}/api/open" + (file is null ? "" : "?path=" + Uri.EscapeDataString(file));
            ProgramLog.Write($"вторая копия: попытка {attempt + 1}/10 → POST {url}");
            try
            {
                using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(8) };
                using var response = http.PostAsync(url, new System.Net.Http.StringContent("{}", Encoding.UTF8, "application/json"))
                    .GetAwaiter().GetResult();
                var reply = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                ProgramLog.Write($"вторая копия: попытка {attempt + 1} → HTTP {(int)response.StatusCode} {response.ReasonPhrase}; ответ={Shorten(reply, 300)}");
                var acknowledged = false;
                try
                {
                    using var replyJson = System.Text.Json.JsonDocument.Parse(reply);
                    acknowledged = replyJson.RootElement.TryGetProperty("ok", out var okNode)
                        && okNode.ValueKind == System.Text.Json.JsonValueKind.True;
                }
                catch (Exception ex)
                {
                    ProgramLog.Write($"вторая копия: некорректный JSON ответа — {ex.GetType().Name}: {ex.Message}");
                }
                if (response.IsSuccessStatusCode && acknowledged)
                {
                    ProgramLog.Write(file is null
                        ? "вторая копия: первая копия подтвердила показ окна"
                        : "вторая копия: первая копия подтвердила открытие файла");
                    return;
                }
                if ((int)response.StatusCode == 422 && file is not null)
                {
                    ProgramLog.Write($"вторая копия: первая копия НЕ открыла файл — {Shorten(reply, 300)}; подробности и стек в журнале выше");
                    return;
                }
                lastError = new InvalidOperationException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {Shorten(reply, 300)}");
            }
            catch (Exception ex)
            {
                lastError = ex;
                ProgramLog.Write($"вторая копия: попытка {attempt + 1} не удалась — {ex.GetType().Name}: {ex.Message}");
            }
            if (attempt < 9) Thread.Sleep(300);
        }
        LogCrash($"вторая копия: не удалось связаться с уже запущенным SiaEdit на порту {port}; файл={(file ?? "<нет>")}", lastError);
    }
}
