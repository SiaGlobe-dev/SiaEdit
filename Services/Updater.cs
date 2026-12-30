/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace SiaEdit.Services;

/// <summary>
/// Проверка обновления через SiaUpdater.exe рядом с программой.
/// Запускается при старте — но только если в настройках включено
/// «Автообновление (проверять при запуске)».
/// </summary>
internal static class Updater
{
    private static string ModeText =>
#if DEBUG
        "debug";
#else
        "release";
#endif

    /// <summary>Тихая проверка при запуске: через несколько секунд, чтобы окно уже открылось.</summary>
    public static void CheckAtStartup()
    {
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(6));
            Start(silent: true);
        });
    }

    /// <summary>Запустить SiaUpdater: silent — без окна (--auto), иначе с окном (--show).</summary>
    public static void Start(bool silent)
    {
        try
        {
            var dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            var updater = Path.Combine(dir, "SiaUpdater.exe");
            EnsureUpdater(updater);

            if (!File.Exists(updater))
            {
                Log("SiaUpdater.exe рядом нет и взять негде — проверка пропущена");
                return;
            }

            var exe = Path.GetFileName(Environment.ProcessPath ?? "SiaEdit.exe");
            var args = "--check --id SiaEdit"
                       + " --dir \"" + dir + "\""
                       + " --exe \"" + exe + "\""
                       + " --pid " + Environment.ProcessId
                       + " --version " + EditProgramHost.VersionText
                       + " --mode " + ModeText
                       + " --name \"SiaEdit\""
                       + " --kill \"" + exe + "\" --log"
                       + (silent ? " --auto" : " --show");

            Log("запуск: " + updater + " " + args);
            Process.Start(new ProcessStartInfo(updater, args)
            {
                WorkingDirectory = dir,
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch (Exception e)
        {
            Log("не удалось запустить SiaUpdater: " + e.Message);
        }
    }

    /// <summary>
    /// SiaUpdater должен лежать рядом с программой и быть не старее того, что есть в магазине.
    /// Ищем копию-источник и подкладываем её, если наша старее.
    /// </summary>
    private static void EnsureUpdater(string target)
    {
        try
        {
            var ours = VersionOf(target);
            foreach (var source in Sources())
            {
                if (!File.Exists(source) || string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) continue;

                var theirs = VersionOf(source);
                if (theirs is null) continue;
                if (ours is not null && theirs <= ours) continue;

                File.Copy(source, target, overwrite: true);
                Log($"SiaUpdater подложен: {source} → {theirs} (был {(ours is null ? "нет" : ours.ToString())})");
                return;
            }

            if (ours is null)
            {
                Log("SiaUpdater.exe рядом нет, источник не найден");
            }
        }
        catch (Exception e)
        {
            Log("не удалось подложить SiaUpdater: " + e.Message);
        }
    }

    private static Version? VersionOf(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var text = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion ?? "";
            var plus = text.IndexOf('+');
            if (plus > 0) text = text[..plus];
            return Version.TryParse(text, out var version) ? version : null;
        }
        catch { return null; }
    }

    private static string[] Sources()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new[]
        {
            Path.Combine(local, "SiaGlobe", "SiaUpdater", "SiaUpdater.exe"),
            @"C:\SiaGlobe\Arhive\SiaSync\Store\programs\SiaUpdater\SiaUpdater.exe",
            @"C:\SiaGlobe\Arhive\SiaSync\Projects\RELEASE\SiaUpdater\SiaUpdater.exe"
        };
    }

    /// <summary>
    /// Журнал обновления — в общий журнал программы `SiaEdit.log`
    /// (один файл на программу, без отдельных `updater.log`).
    /// </summary>
    public static void Log(string message) => ProgramLog.Write("обновление: " + message);
}
