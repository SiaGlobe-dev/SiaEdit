/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using SiaGlobe.UI.Kit.Contracts;
using SiaEdit.Services;

namespace SiaEdit;

/// <summary>Прикладная часть SiaEdit для SiaGlobe.UI.Kit: метаданные сборки, локализация и штатные команды шапки.</summary>
public sealed class EditProgramHost : ISiaProgramHost
{
    public static string VersionText =>
        typeof(EditProgramHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public string ApplicationId => "SiaEdit";
    public string Version => VersionText;

#if DEBUG
    public string BuildMode => "debug";
#else
    public string BuildMode => "release";
#endif

    public string BuildTime
    {
        get
        {
            try
            {
                string path = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SiaEdit.exe");
                return File.GetLastWriteTime(path).ToString("dd.MM.yyyy HH:mm");
            }
            catch { return "—"; }
        }
    }

    public string BookNumber => ReadConfigString("book_number") is { Length: > 0 } value ? value : "—";
    public string GetText(string key) => Localizer.Instance[key];
    public string FormatText(string key, params object[] args) => Localizer.Instance.Format(key, args);
    public void SetLanguage(string language) => Localizer.Instance.SetLanguage(language, persist: false);
    public string PipeName => "sia.edit";

    public Func<int>? CommandCountProvider { get; set; }
    public int CommandCount => CommandCountProvider?.Invoke() ?? 0;
    public event Action<int>? CommandCountChanged { add { } remove { } }

    public Func<string?>? UpdateCheckHandler { get; set; }
    public Func<string?>? AssociationsHandler { get; set; }

    public string? ExecuteCommand(string command)
    {
        if (command == SiaBuiltInCommands.UpdatesCheck) return UpdateCheckHandler?.Invoke();
        if (string.Equals(command, "associations.open", StringComparison.OrdinalIgnoreCase)) return AssociationsHandler?.Invoke();
        return null;
    }

    private static string? ReadConfigString(string name)
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (!File.Exists(path)) return null;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()?.Trim()
                : null;
        }
        catch { return null; }
    }
}
