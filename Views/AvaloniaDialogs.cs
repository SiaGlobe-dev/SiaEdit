/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SiaEdit.Services;
using SiaGlobe.UI.Kit;

namespace SiaEdit.Views;

/// <summary>Реализация диалогов SiaEdit средствами Avalonia StorageProvider и дочерних окон.</summary>
public sealed class AvaloniaDialogs : IDialogService
{
    private readonly Window _owner;
    private readonly string _dir;
    private readonly SiaUiRuntime _runtime;
    private AssociationsWindow? _assocWindow;

    public AvaloniaDialogs(Window owner, string dir, SiaUiRuntime runtime)
    {
        _owner = owner;
        _dir = dir;
        _runtime = runtime;
    }

    public async Task<string?> OpenFileAsync()
    {
        var top = TopLevel.GetTopLevel(_owner);
        if (top?.StorageProvider is null) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localizer.Instance["dialog.open_title"],
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType(Localizer.Instance["dialog.text_files"])
                {
                    Patterns = new[] { "*.txt", "*.json", "*.md", "*.csv", "*.log", "*.xml", "*.yaml", "*.yml", "*.ini", "*.cfg", "*.toml", "*.html", "*.htm", "*.css", "*.js", "*.py", "*.ps1", "*.bat", "*.cmd", "*.sql", "*.svg", "*.pdf" }
                },
                new FilePickerFileType(Localizer.Instance["dialog.all_files"]) { Patterns = new[] { "*.*" } }
            }
        });
        if (files.Count == 0) return null;
        return files[0].TryGetLocalPath();
    }

    public async Task<string?> SaveFileAsync(string? suggestedName)
    {
        var top = TopLevel.GetTopLevel(_owner);
        if (top?.StorageProvider is null) return null;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Localizer.Instance["dialog.saveas_title"],
            SuggestedFileName = suggestedName ?? Localizer.Instance["dialog.new_file_name"]
        });
        return file?.TryGetLocalPath();
    }

    public async Task<SaveChoice> ConfirmSaveAsync(string fileName)
    {
        var prompt = new SavePromptWindow(fileName);
        _ = prompt.ShowDialog(_owner);
        return await prompt.Result;
    }

    public void ShowAssociations(Dictionary<string, AssociationEntry> map, Action onApplied)
    {
        try
        {
            if (_assocWindow is { IsVisible: true })
            {
                _assocWindow.Activate();
                return;
            }
            // Окно редактирует черновик. Закрытие без «Применить привязки»
            // не меняет ни настройки, ни ассоциации Windows.
            var draft = new Dictionary<string, AssociationEntry>(map.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (ext, entry) in map)
                draft[ext] = new AssociationEntry
                {
                    Ext = entry.Ext,
                    Description = entry.Description,
                    Mode = entry.Mode,
                    Enabled = entry.Enabled,
                    Split = entry.Split,
                    Color = entry.Color
                };
            _assocWindow = new AssociationsWindow(_runtime, draft, _dir, () =>
            {
                foreach (var (ext, entry) in draft)
                {
                    if (!map.TryGetValue(ext, out var target)) continue;
                    target.Mode = entry.Mode;
                    target.Enabled = entry.Enabled;
                    target.Split = entry.Split;
                    target.Color = entry.Color;
                }
                onApplied();
            });
            _assocWindow.Closed += (_, _) => _assocWindow = null;
            _assocWindow.Show(_owner);
            _assocWindow.Activate();
            ProgramLog.Write($"ассоциации: окно показано {_assocWindow.Bounds.Width}x{_assocWindow.Bounds.Height}");
        }
        catch (Exception e)
        {
            ProgramLog.WriteCrash("ассоциации", e);
        }
    }
}
