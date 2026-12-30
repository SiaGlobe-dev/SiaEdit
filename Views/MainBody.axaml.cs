/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using SiaEdit.Services;
using SiaEdit.ViewModels;

namespace SiaEdit.Views;

/// <summary>
/// Прикладное тело SiaEdit (View): только отображение и элементы управления AvaloniaEdit/WebView2.
/// Вся логика документа, команд и файлов — в MainViewModel и сервисах.
/// </summary>
public partial class MainBody : UserControl, IEditorSurface
{
    private readonly MainViewModel _vm;
    private readonly List<(MenuItem Item, string Key)> _menuItems = new();
    private bool _suppressTextChanged;
    private IHighlightingDefinition? _mdHighlighting;

    public MainBody(MainViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        InitializeComponent();
        DataContext = vm;

        Editor.ContextMenu = BuildEditorMenu();
        if (Editor.ContextMenu is ContextMenu contextMenu)
            contextMenu.Opening += (_, _) => UpdateMenuState();

        Editor.TextChanged += (_, _) =>
        {
            if (!_suppressTextChanged) TextChanged?.Invoke(this, EventArgs.Empty);
        };
        Editor.TextArea.Caret.PositionChanged += (_, _) => CaretChanged?.Invoke(this, EventArgs.Empty);
        Editor.TextArea.SelectionChanged += (_, _) => CaretChanged?.Invoke(this, EventArgs.Empty);
        Editor.AddHandler(KeyDownEvent, OnEditorKeyDownTunnel, RoutingStrategies.Tunnel);
        Editor.AddHandler(PointerWheelChangedEvent, OnEditorWheel, RoutingStrategies.Bubble, handledEventsToo: true);

        SearchBox.KeyDown += OnSearchKeyDown;
        _vm.FocusSearchRequested = () => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        });
        _vm.PropertyChanged += OnVmPropertyChanged;
        Localizer.Instance.PropertyChanged += OnLocalizerChanged;
    }

    public event EventHandler? TextChanged;
    public event EventHandler? CaretChanged;

    // ------------------------------------------------------------------ локализация меню
    private MenuItem MenuEntry(string key, KeyGesture? gesture, EventHandler<RoutedEventArgs> click)
    {
        var item = new MenuItem { Header = Localizer.Instance[key], InputGesture = gesture, Tag = key };
        item.Click += click;
        _menuItems.Add((item, key));
        return item;
    }

    private ContextMenu BuildEditorMenu()
    {
        var menu = new ContextMenu { FontSize = 15 };
        menu.Items.Add(MenuEntry("ui.menu.undo", new KeyGesture(Key.Z, KeyModifiers.Control), (_, _) => _vm.UndoCommand.Execute(null)));
        menu.Items.Add(MenuEntry("ui.menu.redo", new KeyGesture(Key.Y, KeyModifiers.Control), (_, _) => _vm.RedoCommand.Execute(null)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("ui.menu.cut", new KeyGesture(Key.X, KeyModifiers.Control), (_, _) => _vm.CutCommand.Execute(null)));
        menu.Items.Add(MenuEntry("ui.menu.copy", new KeyGesture(Key.Insert, KeyModifiers.Control), (_, _) => _vm.CopyCommand.Execute(null)));
        menu.Items.Add(MenuEntry("ui.menu.paste", new KeyGesture(Key.Insert, KeyModifiers.Shift), (_, _) => _vm.PasteCommand.Execute(null)));
        menu.Items.Add(MenuEntry("ui.menu.delete", new KeyGesture(Key.Delete), (_, _) => _vm.DeleteCommand.Execute(null)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("ui.menu.selectall", new KeyGesture(Key.A, KeyModifiers.Control), (_, _) => _vm.SelectAllCommand.Execute(null)));
        return menu;
    }

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var (item, key) in _menuItems) item.Header = Localizer.Instance[key];
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)) RefreshLayout();
    }

    private void UpdateMenuState()
    {
        foreach (var (item, key) in _menuItems)
        {
            item.IsEnabled = key switch
            {
                "ui.menu.undo" => Editor.CanUndo,
                "ui.menu.redo" => Editor.CanRedo,
                "ui.menu.cut" => Editor.CanCut,
                "ui.menu.copy" => Editor.CanCopy,
                "ui.menu.paste" => Editor.CanPaste,
                "ui.menu.delete" => Editor.CanDelete,
                "ui.menu.selectall" => Editor.CanSelectAll,
                _ => true
            };
        }
    }

    // ------------------------------------------------------------------ события поиска и редактора
    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                _vm.SearchText = SearchBox.Text ?? "";
                _vm.FindNext(e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                e.Handled = true;
                break;
            case Key.Escape:
                Editor.Focus();
                e.Handled = true;
                break;
        }
    }

    private void OnEditorKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (_vm.HandleEditorKeyDown(e.Key, e.KeyModifiers)) e.Handled = true;
    }

    private void OnEditorWheel(object? sender, PointerWheelEventArgs e)
    {
        if (_vm.HandleEditorWheel(e.Delta.Y, e.KeyModifiers.HasFlag(KeyModifiers.Control))) e.Handled = true;
    }

    // ------------------------------------------------------------------ IEditorSurface
    public string GetText() => Editor.Document.Text ?? "";

    public void SetText(string text)
    {
        _suppressTextChanged = true;
        try { Editor.Document.Text = text ?? ""; }
        finally { _suppressTextChanged = false; }
    }

    public new double FontSize
    {
        get => Editor.FontSize;
        set => Editor.FontSize = value;
    }

    public int SelectionStart => Editor.SelectionStart;
    public int SelectionLength => Editor.SelectionLength;
    public int CaretOffset { get => Editor.CaretOffset; set => Editor.CaretOffset = value; }
    public int CaretLine => Editor.TextArea.Caret.Line;
    public int CaretColumn => Editor.TextArea.Caret.Column;

    public void Select(int start, int length) => Editor.Select(start, length);
    public void ScrollToLine(int line) => Editor.ScrollToLine(line);
    public int LineNumberAtOffset(int offset) => Editor.Document.GetLineByOffset(offset).LineNumber;

    public void SetWordWrap(bool wrap)
    {
        Editor.WordWrap = wrap;
        Editor.HorizontalScrollBarVisibility = wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
    }

    public void ApplyHighlighting(string? path)
    {
        string ext = string.IsNullOrEmpty(path) ? "" : Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".md" or ".markdown" or ".mdown")
        {
            Editor.SyntaxHighlighting = MarkdownHighlighting();
            return;
        }
        string? name = ext switch
        {
            ".json" => "Json",
            ".xml" or ".xaml" or ".html" or ".htm" or ".mht" or ".mhtml" or ".svg" => "XML",
            ".css" => "CSS",
            ".js" or ".mjs" => "JavaScript",
            ".py" => "Python",
            ".sql" => "SQL",
            ".cs" => "C#",
            _ => null
        };
        Editor.SyntaxHighlighting = name is null
            ? null
            : HighlightingManager.Instance.GetDefinition(name) ?? HighlightingManager.Instance.GetDefinitionByExtension(ext);
    }

    private IHighlightingDefinition? MarkdownHighlighting()
    {
        if (_mdHighlighting is not null) return _mdHighlighting;
        var manager = HighlightingManager.Instance;
        var definition = manager.GetDefinition("MarkDownWithFontSize") ?? manager.GetDefinition("MarkDown");
        if (definition is null) return null;
        if (definition.Name == "MarkDownWithFontSize")
        {
            Paint(definition, "Heading1", "#1D4ED8");
            Paint(definition, "Heading2", "#1D4ED8");
            Paint(definition, "Heading3", "#1D4ED8");
            Paint(definition, "Heading4", "#1E40AF");
            Paint(definition, "Heading5", "#1E40AF");
            Paint(definition, "Heading6", "#1E40AF");
            Paint(definition, "Code", "#B45309");
            Paint(definition, "BlockQuote", "#6B7280");
            Paint(definition, "Link", "#1A56DB");
            Paint(definition, "Image", "#0F766E");
        }
        _mdHighlighting = definition;
        return definition;
    }

    private static void Paint(IHighlightingDefinition definition, string name, string color)
    {
        try
        {
            var brush = new SimpleHighlightingBrush(Color.Parse(color));
            var named = definition.GetNamedColor(name);
            if (named is not null) named.Foreground = brush;
        }
        catch { }
    }

    public void FocusEditor() => Editor.Focus();

    public void SpaceLineNumbers()
    {
        var margins = Editor.TextArea?.LeftMargins;
        if (margins is null) return;
        for (var i = margins.Count - 1; i >= 0; i--)
        {
            string name = margins[i].GetType().Name;
            if (!name.Contains("LineNumber", StringComparison.OrdinalIgnoreCase)) margins.RemoveAt(i);
        }
        foreach (var margin in margins)
        {
            if (margin.GetType().Name.Contains("LineNumber", StringComparison.OrdinalIgnoreCase))
            {
                margin.Margin = new Thickness(10, 0, 18, 0);
                margin.Opacity = 0.75;
            }
        }
    }

    public void ShowPreviewHtml(string html)
    {
        try { Web.NavigateToString(html ?? ""); } catch { }
    }

    public void ShowPreviewUri(string path)
    {
        try { Web.Navigate(new Uri(Path.GetFullPath(path))); } catch { }
    }

    public void ClearPreview()
    {
        try { Web.NavigateToString(""); } catch { }
    }

    public void RefreshLayout()
    {
        bool split = _vm.SplitEnabled && !_vm.ForceSingle;
        bool site = _vm.SiteMode;
        bool showPreview = site || _vm.PreviewOnDemand;

        if (!split)
        {
            Grid.SetColumn(EditorHost, 0);
            Grid.SetColumnSpan(EditorHost, 2);
            Grid.SetColumn(PreviewHost, 0);
            Grid.SetColumnSpan(PreviewHost, 2);
            EditorHost.IsVisible = !site;
            PreviewHost.IsVisible = site;
            BodyGrid.ColumnDefinitions[0].Width = site ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            BodyGrid.ColumnDefinitions[1].Width = site ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            PreviewHost.BorderThickness = new Thickness(0);
            return;
        }

        if (!showPreview)
        {
            Grid.SetColumn(EditorHost, 0);
            Grid.SetColumnSpan(EditorHost, 2);
            Grid.SetColumn(PreviewHost, 0);
            Grid.SetColumnSpan(PreviewHost, 2);
            EditorHost.IsVisible = true;
            PreviewHost.IsVisible = false;
            BodyGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            BodyGrid.ColumnDefinitions[1].Width = new GridLength(0);
            return;
        }

        BodyGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        BodyGrid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(EditorHost, 0);
        Grid.SetColumnSpan(EditorHost, 1);
        Grid.SetColumn(PreviewHost, 1);
        Grid.SetColumnSpan(PreviewHost, 1);
        EditorHost.IsVisible = true;
        PreviewHost.IsVisible = true;
        PreviewHost.BorderThickness = new Thickness(2, 0, 0, 0);
    }

    public double EditorWidth => Editor.Bounds.Width;
    public double PreviewWidth => PreviewHost.Bounds.Width;
    public string GetSelectedText() => Editor.SelectedText;

    public void Undo() => Editor.Undo();
    public void Redo() => Editor.Redo();
    public void Cut() => Editor.Cut();
    public void Copy() => Editor.Copy();
    public void Paste() => Editor.Paste();
    public void DeleteSelection() => Editor.Delete();
    public void SelectAll() => Editor.SelectAll();

    public bool CanUndo => Editor.CanUndo;
    public bool CanRedo => Editor.CanRedo;
    public bool CanCut => Editor.CanCut;
    public bool CanCopy => Editor.CanCopy;
    public bool CanPaste => Editor.CanPaste;
    public bool CanDelete => Editor.CanDelete;
    public bool CanSelectAll => Editor.CanSelectAll;
}
