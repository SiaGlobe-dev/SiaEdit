/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SiaEdit.Services;

/// <summary>Локальный config.json программы (порт API, кодировка по умолчанию, размер шрифта).</summary>
public sealed class AppSettingsService
{
    /// <summary>Один встроенный порт API для обеих копий; config.json лишь переопределяет его.</summary>
    public const int DefaultPort = 48878;

    private readonly string _path;
    private JsonObject _cfg = new();

    public AppSettingsService(string path) => _path = path;

    public JsonObject Load()
    {
        try
        {
            if (File.Exists(_path))
                _cfg = JsonNode.Parse(File.ReadAllText(_path, Encoding.UTF8)) as JsonObject ?? new JsonObject();
        }
        catch (Exception ex)
        {
            ProgramLog.WriteCrash($"config.json: чтение {_path}", ex);
            _cfg = new JsonObject();
        }
        _cfg["port"] ??= DefaultPort;
        _cfg["encoding_default"] ??= DocumentService.Utf8;
        return _cfg;
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(_path,
                _cfg.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            ProgramLog.WriteCrash($"config.json: запись {_path}", ex);
        }
    }

    public bool Bool(string key, bool fallback)
    {
        try { return _cfg[key]?.GetValue<bool>() ?? fallback; } catch { return fallback; }
    }

    public int Num(string key, int fallback)
    {
        try { return _cfg[key]?.GetValue<int>() ?? fallback; } catch { return fallback; }
    }

    public double Double(string key, double fallback)
    {
        try { return _cfg[key]?.GetValue<double>() ?? fallback; } catch { return fallback; }
    }

    public string Str(string key, string fallback)
    {
        try { return _cfg[key]?.GetValue<string>() ?? fallback; } catch { return fallback; }
    }

    public void Set(string key, JsonNode? value)
    {
        _cfg[key] = value;
        Save();
    }
}
