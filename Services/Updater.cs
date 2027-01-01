/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.IO;
using SiaGlobe.UI.Kit.Updates;

namespace SiaEdit.Services;

/// <summary>Обновление через именной SiaSetup-User-Utilities.exe из родительской папки комплекта.</summary>
internal static class Updater
{
    /// <summary>Автопроверок при запуске нет: SiaSetup открывается только по кнопке.</summary>
    public static void CheckAtStartup() { }

    public static SiaSetupLaunchResult Start(bool silent)
    {
        _ = silent;
        return SiaSetupLauncher.TryLaunch(AppContext.BaseDirectory, "SiaSetup-User-Utilities.exe", Log);
    }

    public static void Log(string message) => ProgramLog.Write("обновление: " + message);
}
