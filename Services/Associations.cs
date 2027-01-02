/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace SiaEdit.Services;

/// Одна связка «расширение → как открывать».
public sealed class AssociationEntry
{
    public string Ext { get; set; } = "";
    public string Description { get; set; } = "";
    public string Mode { get; set; } = "editor"; // editor | site
    public bool Enabled { get; set; }

    /// <summary>Открывать этот тип сразу в двух окнах: редактор + просмотр (своё для каждого расширения).</summary>
    public bool Split { get; set; }

    public string Color { get; set; } = "#2563eb";
}

/// Ассоциации файлов: своя иконка на каждый тип, команда открытия и уведомление проводнику.
public static class Associations
{
    /// Каталог типов — как в старой версии (SiaEdit, src/filetypes.json).
    public static readonly (string Ext, string Description)[] Catalog =
    {
        (".txt",  "Текстовые документы"),
        (".json", "Настройки (JSON)"),
        (".md",   "Заметки (Markdown)"),
        (".csv",  "Таблицы (CSV)"),
        (".log",  "Журналы (логи)"),
        (".xml",  "Данные (XML)"),
        (".yaml", "Настройки (YAML)"),
        (".yml",  "Настройки (YAML)"),
        (".ini",  "Настройки (INI)"),
        (".cfg",  "Настройки (CFG)"),
        (".toml", "Настройки (TOML)"),
        (".htm",  "Веб-страницы (HTML)"),
        (".html", "Веб-страницы (HTML)"),
        (".mht",  "Веб-архив (MHTML)"),
        (".mhtml","Веб-архив (MHTML)"),
        (".css",  "Стили (CSS)"),
        (".js",   "Скрипты (JavaScript)"),
        (".mjs",  "Скрипты (JavaScript)"),
        (".py",   "Скрипты (Python)"),
        (".rs",   "Код (Rust)"),
        (".ps1",  "Скрипты (PowerShell)"),
        (".bat",  "Командные файлы"),
        (".cmd",  "Командные файлы"),
        (".sql",  "Запросы (SQL)"),
        (".svg",  "Векторная графика (SVG)"),
        (".ino",  "Скетчи Arduino"),
        (".pdf",  "Документы PDF")
    };

    public static Dictionary<string, AssociationEntry> Defaults()
    {
        var map = new Dictionary<string, AssociationEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var (ext, desc) in Catalog)
        {
            var site = ext is ".htm" or ".html" or ".mht" or ".mhtml" or ".pdf";
            map[ext] = new AssociationEntry
            {
                Ext = ext,
                Description = desc,
                Mode = site ? "site" : "editor",
                Enabled = false,
                // Markdown по умолчанию показываем сразу двумя окнами, остальные — одним.
                Split = ext is ".md",
                Color = DefaultColor(ext)
            };
        }
        return map;
    }

    private static string DefaultColor(string ext) => ext switch
    {
        ".txt" => "#14ad00",
        ".log" => "#ac24eb",
        ".md" => "#eb24e4",
        ".yaml" or ".yml" => "#0096be",
        ".ino" => "#02b6aa",
        ".pdf" => "#e16805",
        _ => "#2563eb"
    };

    /// ProgId уникален для каждого расширения — так у каждого типа своя иконка.
    public static string ProgId(string ext) => "SiaEdit" + ext;

    public static string IconPath(string appDir, string ext) =>
        Path.Combine(appDir, "icons", "filetypes", ext.TrimStart('.').ToLowerInvariant() + ".ico");

    /// Применить: перерисовать иконки, прописать ассоциации включённым типам, обновить проводник.
    public static (int icons, int registered) Apply(string appDir, string exe, IEnumerable<AssociationEntry> entries)
    {
        var icons = 0;
        var registered = 0;
        var list = entries.ToList();
        ProgramLog.Write($"ассоциации: применение настроек, типов={list.Count}");

        foreach (var entry in list)
        {
            try
            {
                var icon = IconPath(appDir, entry.Ext);
                Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
                WriteIcon(icon, entry.Ext.TrimStart('.').ToUpperInvariant(), entry.Color);
                icons++;

                SetAssociation(entry, exe, icon);
                if (entry.Enabled) registered++;
            }
            catch (Exception ex)
            {
                // один тип не должен ломать остальные
                ProgramLog.WriteCrash($"ассоциации: применение {entry.Ext}", ex);
            }
        }

        NotifyShell();
        ProgramLog.Write($"ассоциации: применение завершено, иконок={icons}, включённых типов={registered}");
        return (icons, registered);
    }

    /// Включить/выключить ассоциацию: HKCU\Software\Classes\<ext> → наш ProgId.
    public static void SetAssociation(AssociationEntry entry, string exe, string icon)
    {
        var ext = entry.Ext;
        var prog = ProgId(ext);

        if (entry.Enabled)
        {
            using (var progKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{prog}"))
            {
                progKey?.SetValue(null, $"{entry.Description} (SiaEdit)");
            }

            using (var iconKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{prog}\DefaultIcon"))
            {
                iconKey?.SetValue(null, File.Exists(icon) ? icon : $"\"{exe}\",0");
            }

            using (var cmdKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{prog}\shell\open\command"))
            {
                cmdKey?.SetValue(null, $"\"{exe}\" \"%1\"");
            }

            using (var extKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}"))
            {
                extKey?.SetValue(null, prog);
            }

            using (var openWith = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids"))
            {
                openWith?.SetValue(prog, Array.Empty<byte>(), RegistryValueKind.None);
            }
            ProgramLog.Write($"ассоциации: включена {ext} → {exe}");
        }
        else
        {
            // Убираем только своё: ProgId и нашу запись, чужие ассоциации не трогаем.
            try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{prog}", false); }
            catch (Exception ex) { ProgramLog.WriteCrash($"ассоциации: удаление ProgID {prog}", ex); }

            try
            {
                using var extKey = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ext}", writable: true);
                if (extKey?.GetValue(null) as string == prog) extKey.DeleteValue(string.Empty, false);

                using var openWith = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids", writable: true);
                openWith?.DeleteValue(prog, false);
            }
            catch (Exception ex) { ProgramLog.WriteCrash($"ассоциации: отключение {ext}", ex); }
            ProgramLog.Write($"ассоциации: выключена {ext}");
        }
    }

    // ---------------------------------------------------------------- иконки

    /// Иконка типа: цветной квадрат со скруглением и подписью расширения (как в старой версии).
    private static void WriteIcon(string path, string label, string hexColor)
    {
        var sizes = new[] { 16, 32, 48, 64, 128, 256 };
        var images = sizes.Select(s => PngFor(s, label, hexColor)).ToList();

        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);

        bw.Write((ushort)0);            // reserved
        bw.Write((ushort)1);            // type = icon
        bw.Write((ushort)images.Count);

        var offset = 6 + 16 * images.Count;
        for (var i = 0; i < images.Count; i++)
        {
            var s = sizes[i];
            bw.Write((byte)(s >= 256 ? 0 : s));
            bw.Write((byte)(s >= 256 ? 0 : s));
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)images[i].Length);
            bw.Write((uint)offset);
            offset += images[i].Length;
        }

        foreach (var png in images) bw.Write(png);
    }

    private static byte[] PngFor(int size, string label, string hexColor)
    {
        using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            var color = ClockColor(hexColor);
            using var brush = new SolidBrush(color);
            var radius = Math.Max(2, size / 6);
            using var path = RoundedRect(0, 0, size, size, radius);
            g.FillPath(brush, path);

            var fontSize = Math.Max(6f, size * (label.Length > 3 ? 0.34f : 0.42f));
            using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var text = new SolidBrush(Color.White);
            g.DrawString(label, font, text, new RectangleF(0, 0, size, size), sf);
        }

        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        var path = new GraphicsPath();
        path.AddArc(x, y, r * 2, r * 2, 180, 90);
        path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
        path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
        path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color ClockColor(string hex)
    {
        try { return ColorTranslator.FromHtml(string.IsNullOrWhiteSpace(hex) ? "#2563eb" : hex); }
        catch { return ColorTranslator.FromHtml("#2563eb"); }
    }

    // ---------------------------------------------------------------- оболочка

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    private const int ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;

    /// Сказать проводнику, что ассоциации и иконки изменились.
    public static void NotifyShell() => SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
}
