/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SiaEdit.Services;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Controls;
using SiaGlobe.UI.Kit.Windows;

namespace SiaEdit.Views;

/// <summary>
/// Окно ассоциаций файлов по стандарту прикладных настроек: SiaSectionsSettingsWindow
/// (пропорционально владельцу, SiaThemeCard, один вертикальный ScrollViewer, главное действие
/// «Применить цвет иконок» в шапке SiaFrameWindow, закрытие — системный ×). Внутри карточки —
/// компактный табличный список типов файлов: флажок, расширение, описание, режим, «2 окна», цвет.
/// </summary>
public sealed class AssociationsWindow : SiaSectionsSettingsWindow
{
    private readonly Dictionary<string, AssociationEntry> _map;
    private readonly string _dir;
    private readonly Action _onApplied;
    private List<Action>? _refreshLocalizers;
    private TextBlock? _status;
    private string _statusKind = "hint";
    private object[] _statusArgs = Array.Empty<object>();
    private bool _syncing;

    public AssociationsWindow(SiaUiRuntime runtime, Dictionary<string, AssociationEntry> map, string dir, Action onApplied)
        : base(runtime)
    {
        _map = map;
        _dir = dir;
        _onApplied = onApplied;
        _refreshLocalizers = new List<Action>();

        SetHeaderPrimaryAction("ICON-011", "assoc_win.apply", ApplyAll);
        InitializeSections("assoc_win.title", "assoc_win.subtitle", BuildSections());
    }

    private IReadOnlyList<SiaSettingsSection> BuildSections()
    {
        return new List<SiaSettingsSection>
        {
            new()
            {
                Id = "assoc-table",
                TitleKey = "assoc_win.types_title",
                NoteKey = "assoc_win.hint",
                PreviewFactory = BuildTable,
                FooterFactory = () =>
                {
                    _status = Fonts.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }, 18)
                        .Themed(TextBlock.ForegroundProperty, "FlMutedBrush");
                    RenderStatus();
                    return _status;
                }
            }
        };
    }

    private Control BuildTable()
    {
        var table = new StackPanel { Spacing = 0 };
        bool first = true;
        foreach (var (ext, _) in Associations.Catalog)
        {
            if (!_map.TryGetValue(ext, out var entry)) continue;
            if (!first) table.Children.Add(Separator());
            first = false;
            table.Children.Add(BuildRow(ext, entry));
        }
        return table;
    }

    private static Border Separator()
    {
        var line = new Border { Height = 1, Margin = new Thickness(0, 2, 0, 2) };
        line.Themed(Border.BackgroundProperty, "FlLineBrush");
        return line;
    }

    private Control BuildRow(string ext, AssociationEntry entry)
    {
        var check = new CheckBox
        {
            IsChecked = entry.Enabled,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        };
        check.IsCheckedChanged += (_, _) => entry.Enabled = check.IsChecked == true;

        var extText = Fonts.Add(new TextBlock
        {
            Text = ext,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 54
        }, 20).Themed(TextBlock.ForegroundProperty, "FlTextBrush");

        string descKey = "assoc_desc_" + ext.TrimStart('.').ToLowerInvariant();
        var descText = Fonts.Add(new TextBlock
        {
            Text = Localizer.Instance[descKey],
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(4, 0, 12, 0)
        }, 18).Themed(TextBlock.ForegroundProperty, "FlTextBrush");

        var mode = new ComboBox
        {
            MinWidth = 170,
            VerticalAlignment = VerticalAlignment.Center
        };
        Fonts.Add(mode, 18);
        mode.SelectionChanged += (_, _) =>
        {
            if (_syncing || mode.SelectedIndex < 0) return;
            entry.Mode = mode.SelectedIndex == 1 ? "site" : "editor";
        };

        var split = new ToggleSwitch
        {
            IsChecked = entry.Split,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 6, 0)
        };
        split.Classes.Add("sia");
        Fonts.Add(split, 18);
        split.IsCheckedChanged += (_, _) => entry.Split = split.IsChecked == true;

        var color = new ColorPicker
        {
            Color = ParseColor(entry.Color),
            Width = 92,
            Height = 36,
            IsAlphaEnabled = false,
            VerticalAlignment = VerticalAlignment.Center
        };
        color.ColorChanged += (_, e) => entry.Color = e.NewColor.ToString();

        void Localize()
        {
            _syncing = true;
            try
            {
                descText.Text = Localizer.Instance[descKey];
                mode.ItemsSource = new[] { Localizer.Instance["assoc_win.mode_editor"], Localizer.Instance["assoc_win.mode_site"] };
                mode.SelectedIndex = entry.Mode == "site" ? 1 : 0;
                split.OnContent = Localizer.Instance["assoc_win.split_on"];
                split.OffContent = Localizer.Instance["assoc_win.split_off"];
            }
            finally { _syncing = false; }
        }
        Localize();
        _refreshLocalizers?.Add(Localize);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto,Auto"),
            Margin = new Thickness(0, 4, 0, 4)
        };
        Grid.SetColumn(check, 0);
        Grid.SetColumn(extText, 1);
        Grid.SetColumn(descText, 2);
        Grid.SetColumn(mode, 3);
        Grid.SetColumn(split, 4);
        Grid.SetColumn(color, 5);
        grid.Children.Add(check);
        grid.Children.Add(extText);
        grid.Children.Add(descText);
        grid.Children.Add(mode);
        grid.Children.Add(split);
        grid.Children.Add(color);
        return grid;
    }

    private static Color ParseColor(string hex)
    {
        try { return Color.Parse(string.IsNullOrWhiteSpace(hex) ? "#2563eb" : hex); }
        catch { return Color.Parse("#2563eb"); }
    }

    private void ApplyAll()
    {
        ProgramLog.Write("настройка привязок: нажата кнопка применения");
        try
        {
            string exe = Environment.ProcessPath ?? Path.Combine(_dir, "SiaEdit.exe");
            var (icons, registered) = Associations.Apply(_dir, exe, _map.Values);
            _onApplied();
            _statusKind = "done";
            _statusArgs = new object[] { icons, registered };
        }
        catch (Exception e)
        {
            ProgramLog.WriteCrash("настройка привязок: применение", e);
            _statusKind = "failed";
            _statusArgs = new object[] { e.Message };
        }
        RenderStatus();
    }

    private void RenderStatus()
    {
        if (_status is null) return;
        switch (_statusKind)
        {
            case "done":
                _status.Text = Localizer.Instance.Format("assoc_win.done_fmt", _statusArgs);
                _status.Themed(TextBlock.ForegroundProperty, "FlGreenBrush");
                break;
            case "failed":
                _status.Text = Localizer.Instance.Format("assoc_win.failed_fmt", _statusArgs);
                _status.Themed(TextBlock.ForegroundProperty, "FlAlarmBrush");
                break;
            default:
                _status.Text = Localizer.Instance["assoc_win.saved_hint"];
                _status.Themed(TextBlock.ForegroundProperty, "FlMutedBrush");
                break;
        }
    }

    protected override void RefreshLocalization()
    {
        base.RefreshLocalization();
        if (_refreshLocalizers is null) return;
        foreach (var action in _refreshLocalizers) action();
        RenderStatus();
    }
}
