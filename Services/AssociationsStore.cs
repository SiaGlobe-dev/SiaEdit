/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaEdit.Services;

/// <summary>Чтение и запись associations.json (какие расширения открывать и как показывать).</summary>
public static class AssociationsStore
{
    public static Dictionary<string, AssociationEntry> Load(string path)
    {
        var map = Associations.Defaults();
        try
        {
            if (!File.Exists(path))
            {
                ProgramLog.Write($"настройки привязок: файл не найден, создаю все выключенными — {path}");
                Save(path, map);
                return map;
            }
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (JsonNode.Parse(text) is not JsonObject obj)
            {
                ProgramLog.Write($"настройки привязок: неожиданная форма JSON, применяю все выключенными — {path}");
                return map;
            }
            foreach (var kv in obj)
            {
                if (kv.Value is not JsonObject item) continue;
                if (!map.TryGetValue(kv.Key, out var entry)) continue;
                entry.Enabled = item["enabled"]?.GetValue<bool>() ?? entry.Enabled;
                entry.Mode = item["mode"]?.GetValue<string>() ?? entry.Mode;
                entry.Split = item["split"]?.GetValue<bool>() ?? entry.Split;
                entry.Color = item["color"]?.GetValue<string>() ?? entry.Color;
            }
        }
        catch (Exception ex)
        {
            ProgramLog.WriteCrash($"настройки привязок: чтение {path}", ex);
        }
        var enabled = new List<string>();
        foreach (var (ext, entry) in map)
            if (entry.Enabled) enabled.Add(ext);
        ProgramLog.Write($"настройки привязок: загружено из {path}; включено={enabled.Count} [{string.Join(", ", enabled)}]");
        return map;
    }

    public static void Save(string path, Dictionary<string, AssociationEntry> map)
    {
        try
        {
            var obj = new JsonObject();
            foreach (var (ext, e) in map)
                obj[ext] = new JsonObject
                {
                    ["enabled"] = e.Enabled,
                    ["mode"] = e.Mode,
                    ["split"] = e.Split,
                    ["color"] = e.Color
                };
            File.WriteAllText(path, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            ProgramLog.WriteCrash($"настройки привязок: запись {path}", ex);
        }
    }
}
