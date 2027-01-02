/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SiaEdit;

/// <summary>
/// Один журнал программы: `SiaEdit.log` рядом с exe. Если папка недоступна —
/// `%LOCALAPPDATA%\SiaGlobe\SiaEdit\SiaEdit.log`, затем `%TEMP%\SiaGlobe\SiaEdit\SiaEdit.log`.
/// Файл не удерживается открытым: удалённый вручную журнал создаётся заново следующей же записью.
/// </summary>
internal static class ProgramLog
{
    private static readonly object Gate = new();
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static string PrimaryPath => Path.Combine(AppContext.BaseDirectory, "SiaEdit.log");
    public static string LocalPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SiaGlobe", "SiaEdit", "SiaEdit.log");
    public static string TempPath => Path.Combine(Path.GetTempPath(), "SiaGlobe", "SiaEdit", "SiaEdit.log");

    private static IEnumerable<string> Paths()
    {
        yield return PrimaryPath;
        yield return LocalPath;
        yield return TempPath;
    }

    public static bool Write(string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
        lock (Gate)
        {
            var failures = new List<string>();
            foreach (var path in Paths())
            {
                try
                {
                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    // Короткоживущий поток с общим доступом: ручное удаление журнала
                    // не требует перезапуска, а каждая строка сразу сбрасывается на диск.
                    using var stream = new FileStream(path, FileMode.Append, FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete);
                    using var writer = new StreamWriter(stream, Utf8NoBom);
                    if (failures.Count > 0)
                        writer.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ЖУРНАЛ: основной путь недоступен ({string.Join("; ", failures)}); запись продолжена здесь: {path}");
                    writer.Write(line);
                    writer.Flush();
                    stream.Flush(true);
                    return true;
                }
                catch (Exception ex)
                {
                    failures.Add($"{path}: {ex.GetType().Name}: {ex.Message}");
                }
            }
            // Все три пути недоступны: не роняем редактор; след остаётся в отладчике.
            try { Debug.WriteLine(line + "ЖУРНАЛ НЕ ЗАПИСАН: " + string.Join("; ", failures)); } catch { }
            return false;
        }
    }

    public static void WriteCrash(string where, Exception? exception)
    {
        var text = exception is null
            ? $"СБОЙ ({where})"
            : $"СБОЙ ({where}): {exception.GetType().Name}: {exception.Message}{Environment.NewLine}{exception}";
        Write(text);
    }
}
