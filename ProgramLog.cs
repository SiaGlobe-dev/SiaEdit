/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Text;

namespace SiaEdit;

/// <summary>
/// Один журнал программы: `SiaEdit.log` рядом с exe (если папка недоступна —
/// `%LOCALAPPDATA%\SiaGlobe\SiaEdit\SiaEdit.log`). Никаких отдельных
/// `updater.log`, `assoc-debug.log`, `crash.log`: всё в один файл, по одной строке.
/// </summary>
internal static class ProgramLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
        lock (Gate)
        {
            foreach (var path in Paths())
            {
                try
                {
                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.AppendAllText(path, line, new UTF8Encoding(false));
                    return;
                }
                catch
                {
                    // папка недоступна — пишем в следующую
                }
            }
        }
    }

    public static void WriteCrash(string where, Exception? exception)
    {
        var text = exception is null
            ? $"СБОЙ ({where})"
            : $"СБОЙ ({where}): {exception.GetType().Name}: {exception.Message}{Environment.NewLine}{exception}";
        Write(text);
    }

    private static string[] Paths() => new[]
    {
        Path.Combine(AppContext.BaseDirectory, "SiaEdit.log"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SiaGlobe", "SiaEdit", "SiaEdit.log")
    };
}
