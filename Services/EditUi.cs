/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Text.Json.Nodes;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Settings;

namespace SiaEdit.Services;

/// <summary>Тонкий прикладной адаптер к состоянию SiaGlobe.UI.Kit (опции showSensitive, noTray).</summary>
public static class EditUi
{
    public const string ShowSensitiveOptionId = "showSensitive";
    public const string NoTrayOptionId = "noTray";

    public static SiaUiRuntime Runtime => SiaUiBootstrap.Current
        ?? throw new InvalidOperationException("SiaGlobe.UI.Kit ещё не инициализирован: SiaUiBootstrap.Use не вызван.");

    public static SiaUiState State => Runtime.State;

    public static bool ShowSensitive
    {
        get
        {
            JsonNode? node = Runtime.GetOptionValue(ShowSensitiveOptionId);
            return node is JsonValue value && value.TryGetValue<bool>(out bool shown) && shown;
        }
    }

    public static bool Hidden => !ShowSensitive;

    public static bool NoTray
    {
        get
        {
            JsonNode? node = Runtime.GetOptionValue(NoTrayOptionId);
            return node is JsonValue value && value.TryGetValue<bool>(out bool flag) && flag;
        }
    }

    public static void SetShowSensitive(bool shown)
    {
        if (ShowSensitive == shown) return;
        Runtime.SetOptionValue(ShowSensitiveOptionId, JsonValue.Create(shown));
    }

    public static void SetNoTray(bool noTray)
    {
        if (NoTray == noTray) return;
        Runtime.SetOptionValue(NoTrayOptionId, JsonValue.Create(noTray));
    }
}
