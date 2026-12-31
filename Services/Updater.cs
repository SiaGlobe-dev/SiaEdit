/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Diagnostics;
using System.IO;

namespace SiaEdit.Services;

/// <summary>Обновление через SiaSetup-Utils-User.exe из родительской папки комплекта.</summary>
internal static class Updater
{
    /// <summary>Автопроверок при запуске нет: SiaSetup открывается только по кнопке.</summary>
    public static void CheckAtStartup() { }

    public static bool Start(bool silent)
    {
        _ = silent;
        try
        {
            var appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            var installDir = Directory.GetParent(appDir)?.FullName ?? appDir;
            var setup = Path.Combine(installDir, "SiaSetup-Utils-User.exe");
            if (!File.Exists(setup))
            {
                Log("SiaSetup-Utils-User.exe не найден в папке комплекта");
                return false;
            }
            Process.Start(new ProcessStartInfo(setup)
            {
                WorkingDirectory = installDir,
                UseShellExecute = true
            });
            Log("открыт SiaSetup из папки комплекта");
            return true;
        }
        catch (Exception e)
        {
            Log("не удалось открыть SiaSetup: " + e.Message);
            return false;
        }
    }

    public static void Log(string message) => ProgramLog.Write("обновление: " + message);
}
