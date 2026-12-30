/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SiaEdit.Services;

public sealed record LoadedDocument(string Text, string EncodingLabel, int BomLength, bool IsPdf);

/// <summary>Сервис файлов и кодировок: чтение, определение BOM/UTF-8, запись без участия UI.</summary>
public static class DocumentService
{
    public const string Utf8 = "UTF-8";
    public const string Utf8Bom = "UTF-8 BOM";
    public const string Win1251 = "Windows-1251";
    public const string Utf16 = "UTF-16";

    public static readonly IReadOnlyList<string> EncodingLabels = new[] { Utf8, Utf8Bom, Win1251, Utf16 };

    static DocumentService() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static string NormalizeEncodingLabel(string? value)
    {
        string v = (value ?? "").Trim();
        if (v.Length == 0) return Utf8;
        if (v.Equals("UTF-8", StringComparison.OrdinalIgnoreCase) || v.Equals("UTF-8 (без BOM)", StringComparison.OrdinalIgnoreCase)) return Utf8;
        if (v.Equals("UTF-8 BOM", StringComparison.OrdinalIgnoreCase) || v.Equals("UTF-8 (с BOM)", StringComparison.OrdinalIgnoreCase)) return Utf8Bom;
        if (v.Equals("Windows-1251", StringComparison.OrdinalIgnoreCase)) return Win1251;
        if (v.Equals("UTF-16", StringComparison.OrdinalIgnoreCase)) return Utf16;
        return EncodingLabels.Contains(v) ? v : Utf8;
    }

    public static Encoding EncodingOfLabel(string? label) => NormalizeEncodingLabel(label) switch
    {
        Utf8Bom => new UTF8Encoding(true),
        Win1251 => Encoding.GetEncoding(1251),
        Utf16 => Encoding.Unicode,
        _ => new UTF8Encoding(false)
    };

    public static string DetectEncodingLabel(byte[] bytes, out int bomLength)
    {
        bomLength = 0;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            bomLength = 3;
            return Utf8Bom;
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            bomLength = 2;
            return Utf16;
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            bomLength = 2;
            return Utf16;
        }
        try
        {
            new UTF8Encoding(false, true).GetString(bytes);
            return Utf8;
        }
        catch
        {
            return Win1251;
        }
    }

    public static LoadedDocument Load(string path)
    {
        if (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            return new LoadedDocument("", Utf8, 0, true);
        byte[] bytes = File.ReadAllBytes(path);
        string label = DetectEncodingLabel(bytes, out int bom);
        string text = EncodingOfLabel(label).GetString(bytes, bom, Math.Max(0, bytes.Length - bom));
        return new LoadedDocument(text, label, bom, false);
    }

    public static void Save(string path, string text, string? encodingLabel)
    {
        Encoding encoding = EncodingOfLabel(encodingLabel);
        File.WriteAllText(path, text, encoding);
    }

    public static bool IsMarkdownPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".md" or ".markdown" or ".mdown";
    }
}
