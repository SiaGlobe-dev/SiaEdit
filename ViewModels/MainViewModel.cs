/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using SiaEdit.Services;

namespace SiaEdit.ViewModels;

/// <summary>
/// ViewModel главного окна SiaEdit: состояние документа, файловые операции, поиск, кодировки,
/// раскладка «редактор + просмотр» и строка состояния. View (MainBody) только отображает
/// свойства и вызывает команды; файлы, кодировки и API — в сервисах.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly EditProgramHost _host;
    private readonly AppSettingsService _settings;
    private readonly string _dir;
    private readonly string _assocPath;
    private readonly Dictionary<string, AssociationEntry> _assoc;
    private IEditorSurface? _surface;
    private IDialogService? _dialogs;
    private EditApiServer? _api;
    private DispatcherTimer? _mdTimer;
    private bool _disposed;

    private string? _path;
    private bool _dirty;
    private string _encodingName = DocumentService.Utf8;
    private bool _viewOnly;
    private string _editorMode = "editor"; // editor | site
    private bool _previewOnDemand;
    private bool _forceSingle;
    private string? _sitePath;
    private bool _splitEnabled;
    private bool _wordWrap = true;
    private double _fontSize = 16;
    private string _searchText = "";
    private string _statusText = "";
    private string _statusKey = "status.new_file";
    private object[] _statusArgs = Array.Empty<object>();
    private bool _lastNoTray;
    private string _caretText = "";
    private string _selectionText = "";
    private string _countsText = "";
    private string _languageLabel = "";
    private string _dirtyText = "";
    private IBrush _dirtyBrush = Brushes.Green;

    public MainViewModel(EditProgramHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dir = AppContext.BaseDirectory;
        _settings = new AppSettingsService(Path.Combine(_dir, "config.json"));
        _settings.Load();
        _assocPath = Path.Combine(_dir, "associations.json");
        _assoc = AssociationsStore.Load(_assocPath);
        _encodingName = DocumentService.NormalizeEncodingLabel(_settings.Str("encoding_default", DocumentService.Utf8));
        _fontSize = Math.Clamp(_settings.Double("font_size", 16), 8, 48);
        _lastNoTray = EditUi.NoTray;

        NewCommand = new RelayCommand(() => _ = NewWithConfirmAsync());
        OpenCommand = new RelayCommand(() => _ = OpenWithConfirmAsync());
        SaveCommand = new RelayCommand(() => _ = SaveAsync());
        SaveAsCommand = new RelayCommand(() => _ = SaveAsAsync());
        ConvertEncodingCommand = new RelayCommand(ConvertEncoding);
        TogglePreviewCommand = new RelayCommand(TogglePreview);
        OpenAssociationsCommand = new RelayCommand(OpenAssociations);
        UndoCommand = new RelayCommand(() => _surface?.Undo());
        RedoCommand = new RelayCommand(() => _surface?.Redo());
        CutCommand = new RelayCommand(() => _surface?.Cut());
        CopyCommand = new RelayCommand(() => _surface?.Copy());
        PasteCommand = new RelayCommand(() => _surface?.Paste());
        DeleteCommand = new RelayCommand(() => _surface?.DeleteSelection());
        SelectAllCommand = new RelayCommand(() => _surface?.SelectAll());

        Localizer.Instance.PropertyChanged += OnLocalizerChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // ------------------------------------------------------------------ команды
    public ICommand NewCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand ConvertEncodingCommand { get; }
    public ICommand TogglePreviewCommand { get; }
    public ICommand OpenAssociationsCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }
    public ICommand CutCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand PasteCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand SelectAllCommand { get; }

    public Localizer Loc => Localizer.Instance;
    public string Version => EditProgramHost.VersionText;
    public string Mode => _host.BuildMode;
    public bool PrivacyHidden => EditUi.Hidden;
    public bool NoTray => EditUi.NoTray;
    public bool Dirty => _dirty;

    // ------------------------------------------------------------------ привязки View
    public IReadOnlyList<string> EncodingLabels => DocumentService.EncodingLabels;

    public string SelectedEncoding
    {
        get => _encodingName;
        set
        {
            string normalized = DocumentService.NormalizeEncodingLabel(value);
            if (_encodingName == normalized) return;
            _encodingName = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EncodingTooltip));
        }
    }

    public string EncodingTooltip =>
        Localizer.Instance.Format("status.encoding_tooltip_fmt", _encodingName)
        + (_viewOnly ? Localizer.Instance["status.viewonly_suffix"] : "");

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value ?? "";
            OnPropertyChanged();
        }
    }

    public bool SplitEnabled
    {
        get => _splitEnabled;
        set
        {
            if (_splitEnabled == value) return;
            _splitEnabled = value;
            _previewOnDemand = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PreviewOnDemand));
            NotifyLayout();
            if (PreviewPaneShown) RenderPreview();
        }
    }

    public bool PreviewOnDemand
    {
        get => _previewOnDemand;
        private set
        {
            if (_previewOnDemand == value) return;
            _previewOnDemand = value;
            OnPropertyChanged();
        }
    }

    public bool WordWrap
    {
        get => _wordWrap;
        set
        {
            if (_wordWrap == value) return;
            _wordWrap = value;
            _surface?.SetWordWrap(value);
            OnPropertyChanged();
        }
    }

    public bool SiteMode => _editorMode == "site";
    public bool ForceSingle => _forceSingle;
    public bool ViewOnly => _viewOnly;

    /// <summary>Видна ли панель просмотра при текущей раскладке (та же логика, что в MainBody).</summary>
    public bool PreviewPaneShown => ((_splitEnabled && !_forceSingle) ? (SiteMode || _previewOnDemand) : SiteMode);

    public string StatusText
    {
        get => _statusText;
        private set { if (_statusText != value) { _statusText = value; OnPropertyChanged(); } }
    }
    public string CaretText { get => _caretText; private set { if (_caretText != value) { _caretText = value; OnPropertyChanged(); } } }
    public string SelectionText { get => _selectionText; private set { if (_selectionText != value) { _selectionText = value; OnPropertyChanged(); } } }
    public string CountsText { get => _countsText; private set { if (_countsText != value) { _countsText = value; OnPropertyChanged(); } } }
    public string LanguageLabel { get => _languageLabel; private set { if (_languageLabel != value) { _languageLabel = value; OnPropertyChanged(); } } }
    public string DirtyText { get => _dirtyText; private set { if (_dirtyText != value) { _dirtyText = value; OnPropertyChanged(); } } }
    public IBrush DirtyBrush { get => _dirtyBrush; private set { _dirtyBrush = value; OnPropertyChanged(); } }

    public Func<string, JsonObject>? ScreenshotProvider { get; set; }
    public Func<string>? ThemePickerProvider { get; set; }
    public Func<bool>? ThemeListPresentProvider { get; set; }
    public Func<string>? LanguagePickerProvider { get; set; }
    public Func<bool>? LanguageListPresentProvider { get; set; }
    public Action? ShowWindowRequested { get; set; }
    /// <summary>Итог последней попытки открыть файл из API/второй копии — для честного подтверждения.</summary>
    public bool LastOpenSucceeded { get; private set; } = true;
    public Action? FocusSearchRequested { get; set; }
    public Action? TrayVisibilityRequested { get; set; }

    // ------------------------------------------------------------------ подключение View и сервисов
    public void AttachSurface(IEditorSurface surface)
    {
        _surface = surface ?? throw new ArgumentNullException(nameof(surface));
        surface.TextChanged += OnSurfaceTextChanged;
        surface.CaretChanged += OnSurfaceCaretChanged;
        surface.FontSize = _fontSize;
        surface.SetWordWrap(_wordWrap);
        RefreshHeader();
        NotifyLayout();
        SetStatusKey("status.new_file");
    }

    public void AttachDialogs(IDialogService dialogs) => _dialogs = dialogs;

    public void StartApi()
    {
        _api = new EditApiServer(this, _settings.Num("port", AppSettingsService.DefaultPort));
        _api.Start();
    }

    public void OnOpened()
    {
        ProgramLog.Write($"старт SiaEdit {Version} ({Mode}) — папка {_dir}");
        Updater.Log("старт SiaEdit " + Version + " — автопроверка при старте отключена, проверка только по кнопке");
        NotifyLayout();
        RefreshHeader();
        TrayVisibilityRequested?.Invoke();
        _surface?.SpaceLineNumbers();
    }

    public void OnRuntimeChanged()
    {
        bool noTray = EditUi.NoTray;
        if (noTray != _lastNoTray)
        {
            _lastNoTray = noTray;
            TrayVisibilityRequested?.Invoke();
            SetStatusKey(noTray ? "status.no_tray" : "status.tray");
        }
        OnPropertyChanged(nameof(PrivacyHidden));
        OnPropertyChanged(nameof(NoTray));
        RenderStatus();
    }

    // ------------------------------------------------------------------ файлы
    private string UndefinedName => Localizer.Instance["dialog.untitled"];

    public async Task NewWithConfirmAsync()
    {
        if (!await ConfirmSaveIfDirtyAsync()) return;
        NewFileCore();
    }

    public void NewFile()
    {
        NewFileCore();
    }

    private void NewFileCore()
    {
        _surface?.SetText("");
        _path = null;
        _dirty = false;
        _sitePath = null;
        _editorMode = "editor";
        _viewOnly = false;
        _previewOnDemand = false;
        _forceSingle = false;
        _surface?.ClearPreview();
        OnPropertyChanged(nameof(SiteMode));
        OnPropertyChanged(nameof(ViewOnly));
        OnPropertyChanged(nameof(PreviewOnDemand));
        OnPropertyChanged(nameof(ForceSingle));
        NotifyLayout();
        RefreshHeader();
        SetStatusKey("status.new_file");
    }

    public async Task OpenWithConfirmAsync()
    {
        if (!await ConfirmSaveIfDirtyAsync()) return;
        if (_dialogs is null) return;
        try
        {
            string? path = await _dialogs.OpenFileAsync();
            if (!string.IsNullOrWhiteSpace(path)) OpenPathCore(path!);
        }
        catch (Exception ex)
        {
            ProgramLog.WriteCrash("диалог открытия файла", ex);
            SetStatusKey("status.file_pick_failed_fmt", ex.Message);
        }
    }

    public void OpenPath(string path)
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(() => OpenPath(path)); return; }
        OpenPathCore(path);
    }

    private void OpenPathCore(string path)
    {
        LastOpenSucceeded = false;
        try
        {
            ProgramLog.Write($"открытие файла: {path}");
            if (Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                ProgramLog.Write($"открытие файла отклонено: ссылка .lnk не открывается как документ — {path}");
                SetStatusKey("status.lnk_skip");
                return;
            }
            if (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                ProgramLog.Write($"файл PDF: передаю встроенному просмотрщику — {path}");
                ShowPdf(path);
                LastOpenSucceeded = true;
                return;
            }

            LoadedDocument doc = DocumentService.Load(path);
            ProgramLog.Write($"файл прочитан: {path}; кодировка={doc.EncodingLabel}; символов={doc.Text.Length}; байт BOM={doc.BomLength}");
            _surface?.SetText(doc.Text);
            _path = path;
            _dirty = false;
            _viewOnly = false;
            _encodingName = doc.EncodingLabel;
            OnPropertyChanged(nameof(SelectedEncoding));
            OnPropertyChanged(nameof(EncodingTooltip));

            _editorMode = ModeFor(path);
            _surface?.ApplyHighlighting(path);
            _sitePath = path;

            bool assocSplit = _assoc.TryGetValue(Path.GetExtension(path), out var assocEntry) && assocEntry.Split;
            _previewOnDemand = _editorMode != "site" && assocSplit;
            _splitEnabled = _previewOnDemand;
            _forceSingle = false;
            OnPropertyChanged(nameof(SplitEnabled));
            OnPropertyChanged(nameof(PreviewOnDemand));
            OnPropertyChanged(nameof(SiteMode));
            OnPropertyChanged(nameof(ForceSingle));
            NotifyLayout();
            if (_editorMode == "site" || PreviewPaneShown) RenderPreview();
            RefreshHeader();
            SetStatusKey("status.opened_fmt", path);
            LastOpenSucceeded = true;
            ProgramLog.Write($"файл открыт в редакторе: {path}; режим={_editorMode}");
        }
        catch (Exception e)
        {
            ProgramLog.WriteCrash($"открытие файла {path}", e);
            SetStatusKey("status.open_failed_fmt", e.Message);
        }
    }

    private void ShowPdf(string path)
    {
        _viewOnly = true;
        _path = null;
        _dirty = false;
        _surface?.SetText("");
        _editorMode = "site";
        _sitePath = path;
        _previewOnDemand = false;
        _forceSingle = true;
        OnPropertyChanged(nameof(SiteMode));
        OnPropertyChanged(nameof(ViewOnly));
        OnPropertyChanged(nameof(PreviewOnDemand));
        OnPropertyChanged(nameof(ForceSingle));
        OnPropertyChanged(nameof(EncodingTooltip));
        NotifyLayout();
        try
        {
            if (WebViewState.Failed) throw new InvalidOperationException(Localizer.Instance["status.webview_unavailable"]);
            _surface?.ShowPreviewUri(path);
            RefreshHeader();
            SetStatusKey("status.pdf_builtin_fmt", path);
        }
        catch (Exception e)
        {
            ProgramLog.WriteCrash($"PDF: встроенный просмотр {path}", e);
            OpenExternally(path);
            SetStatusKey("status.pdf_external_fmt", e.Message);
        }
    }

    private static void OpenExternally(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) { ProgramLog.WriteCrash($"PDF: внешнее открытие {path}", e); }
    }

    private string ModeFor(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        bool siteAllowed = ext is ".pdf" or ".htm" or ".html" or ".mht" or ".mhtml";
        if (!siteAllowed) return "editor";
        if (_assoc.TryGetValue(ext, out var entry)) return entry.Mode == "site" ? "site" : "editor";
        return "site";
    }

    private bool SaveTo(string path, bool saveAs)
    {
        try
        {
            DocumentService.Save(path, _surface?.GetText() ?? "", _encodingName);
            _path = path;
            _dirty = false;
            RefreshHeader();
            OnPropertyChanged(nameof(EncodingTooltip));
            SetStatusKey(saveAs ? "status.saved_as_fmt" : "status.saved_fmt", path);
            return true;
        }
        catch (Exception e)
        {
            ProgramLog.WriteCrash($"сохранение файла {path}", e);
            SetStatusKey("status.save_failed_fmt", e.Message);
            return false;
        }
    }

    public async Task SaveAsync()
    {
        if (_viewOnly) { SetStatusKey("status.pdf_viewonly_save"); return; }
        if (string.IsNullOrEmpty(_path)) { await SaveAsAsync(); return; }
        SaveTo(_path!, false);
    }

    public async Task SaveAsAsync()
    {
        if (_dialogs is null) return;
        try
        {
            string? path = await _dialogs.SaveFileAsync(Path.GetFileName(_path) ?? Localizer.Instance["dialog.new_file_name"]);
            if (!string.IsNullOrWhiteSpace(path)) SaveTo(path!, true);
        }
        catch (Exception ex)
        {
            ProgramLog.WriteCrash("диалог сохранения файла", ex);
            SetStatusKey("status.save_failed_fmt", ex.Message);
        }
    }

    public async Task<bool> ConfirmSaveIfDirtyAsync()
    {
        if (!_dirty || _viewOnly) return true;
        if (_dialogs is null) return true;
        string fileName = Path.GetFileName(_path) ?? Localizer.Instance["dialog.untitled"];
        SaveChoice choice = await _dialogs.ConfirmSaveAsync(fileName);
        switch (choice)
        {
            case SaveChoice.Save:
                if (string.IsNullOrEmpty(_path)) { await SaveAsAsync(); return !_dirty; }
                return SaveTo(_path!, false);
            case SaveChoice.Skip:
                return true;
            default:
                return false;
        }
    }

    // ------------------------------------------------------------------ кодировки
    private void ConvertEncoding()
    {
        if (_viewOnly) { SetStatusKey("status.pdf_viewonly_encoding"); return; }
        _encodingName = DocumentService.NormalizeEncodingLabel(SelectedEncoding);
        OnPropertyChanged(nameof(SelectedEncoding));
        OnPropertyChanged(nameof(EncodingTooltip));
        if (string.IsNullOrEmpty(_path))
        {
            SetStatusKey("status.encoding_selected_fmt", _encodingName);
            return;
        }
        if (SaveTo(_path!, false)) SetStatusKey("status.reencoded_fmt", _encodingName);
    }

    // ------------------------------------------------------------------ поиск и клавиши редактора
    public bool HandleEditorKeyDown(Key key, KeyModifiers mods)
    {
        if (_surface is null) return false;
        if (mods == KeyModifiers.Control && key == Key.Insert) { _surface.Copy(); return true; }
        if (mods == KeyModifiers.Shift && key == Key.Insert) { _surface.Paste(); return true; }
        if (mods == KeyModifiers.Shift && key == Key.Delete) { _surface.Cut(); return true; }
        if (mods == (KeyModifiers.Control | KeyModifiers.Shift) && key == Key.Z) { _surface.Redo(); return true; }
        if (mods == KeyModifiers.Control && key == Key.F) { FocusSearchRequested?.Invoke(); return true; }
        if (key == Key.F3) { FindNext(mods.HasFlag(KeyModifiers.Shift)); return true; }
        return false;
    }

    public bool HandleEditorWheel(double deltaY, bool ctrl)
    {
        if (!ctrl || _surface is null) return false;
        int step = deltaY > 0 ? 1 : deltaY < 0 ? -1 : 0;
        if (step == 0) return false;
        double size = Math.Clamp(_surface.FontSize + step, 8, 48);
        if (Math.Abs(size - _surface.FontSize) < 0.1) return true;
        _surface.FontSize = size;
        _fontSize = size;
        _settings.Set("font_size", JsonValue.Create(size));
        SetStatusKey("status.scale_fmt", size);
        return true;
    }

    public void FindNext(bool backwards)
    {
        if (_surface is null) return;
        string needle = (_searchText ?? "").Trim();
        SearchText = needle;
        if (needle.Length == 0)
        {
            SetStatusKey("status.search_prompt");
            return;
        }
        string all = _surface.GetText();
        if (all.Length == 0) return;

        int selectionStart = _surface.SelectionStart;
        int selectionLength = _surface.SelectionLength;
        int index;
        if (backwards)
        {
            int from = Math.Clamp(selectionStart - 1, 0, Math.Max(0, all.Length - 1));
            index = from > 0 ? all.LastIndexOf(needle, from, StringComparison.OrdinalIgnoreCase) : -1;
            if (index < 0 && selectionStart + selectionLength < all.Length)
                index = all.LastIndexOf(needle, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            int from = Math.Clamp(selectionStart + selectionLength, 0, all.Length);
            index = from < all.Length ? all.IndexOf(needle, from, StringComparison.OrdinalIgnoreCase) : -1;
            if (index < 0) index = all.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
        }
        if (index < 0)
        {
            SetStatusKey("status.search_not_found_fmt", needle);
            return;
        }
        _surface.Select(index, needle.Length);
        _surface.CaretOffset = index + needle.Length;
        int line = _surface.LineNumberAtOffset(index);
        _surface.ScrollToLine(line);
        SetStatusKey("status.search_found_fmt", needle, line);
    }

    // ------------------------------------------------------------------ раскладка и предпросмотр
    public void TogglePreview()
    {
        bool show = !PreviewPaneShown;
        _previewOnDemand = show;
        if (show && !_splitEnabled)
        {
            _splitEnabled = true;
            OnPropertyChanged(nameof(SplitEnabled));
        }
        OnPropertyChanged(nameof(PreviewOnDemand));
        NotifyLayout();
        if (PreviewPaneShown) RenderPreview();
    }

    private void NotifyLayout() => _surface?.RefreshLayout();

    public void RenderPreview()
    {
        if (_surface is null) return;
        try
        {
            if (WebViewState.Failed)
            {
                SetStatusKey("status.preview_unavailable");
                return;
            }
            if (_sitePath is not null && File.Exists(_sitePath) &&
                Path.GetExtension(_sitePath).ToLowerInvariant() is ".pdf" or ".htm" or ".html" or ".mht" or ".mhtml")
            {
                _surface.ShowPreviewUri(_sitePath);
                return;
            }
            if (DocumentService.IsMarkdownPath(_path))
            {
                string name = _path is null ? "Markdown" : Path.GetFileName(_path);
                _surface.ShowPreviewHtml(MarkdownPreview.ToHtml(_surface.GetText(), name ?? "Markdown"));
                return;
            }
            _surface.ShowPreviewHtml(_surface.GetText());
        }
        catch (Exception e)
        {
            SetStatusKey("status.preview_failed_fmt", e.Message);
        }
    }

    private void ScheduleMarkdownPreview()
    {
        if (_mdTimer is null)
        {
            _mdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _mdTimer.Tick += (_, _) =>
            {
                _mdTimer?.Stop();
                if (PreviewPaneShown) RenderPreview();
            };
        }
        _mdTimer.Stop();
        _mdTimer.Start();
    }

    // ------------------------------------------------------------------ события редактора
    private void OnSurfaceTextChanged(object? sender, EventArgs e)
    {
        _dirty = true;
        RefreshHeader();
        if (DocumentService.IsMarkdownPath(_path) && PreviewPaneShown) ScheduleMarkdownPreview();
    }

    private void OnSurfaceCaretChanged(object? sender, EventArgs e) => UpdateCaret();

    public void RefreshHeader()
    {
        if (_surface is null) return;
        string text = _surface.GetText();
        int words = text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
        CountsText = Localizer.Instance.Format("status.counts_fmt", text.Length, words);
        DirtyText = _dirty ? Localizer.Instance["status.dirty"] : Localizer.Instance["status.saved"];
        DirtyBrush = new SolidColorBrush(Color.Parse(_dirty ? "#D92D20" : "#0E7C3A"));
        LanguageLabel = ComputeLanguageLabel();
        OnPropertyChanged(nameof(Dirty));
        UpdateCaret();
    }

    private void UpdateCaret()
    {
        if (_surface is null) return;
        CaretText = Localizer.Instance.Format("status.pos_fmt", _surface.CaretLine, _surface.CaretColumn);
        int selected = _surface.SelectionLength;
        SelectionText = selected > 0 ? Localizer.Instance.Format("status.sel_fmt", selected) : "";
    }

    private string ComputeLanguageLabel()
    {
        if (_viewOnly) return Localizer.Instance["ui.lang.pdf"];
        if (_path is null) return Localizer.Instance["ui.lang.text"];
        return Path.GetExtension(_path).ToLowerInvariant() switch
        {
            ".json" => "JSON",
            ".xml" or ".xaml" => "XML",
            ".html" or ".htm" => "HTML",
            ".mht" or ".mhtml" => "MHTML",
            ".css" => "CSS",
            ".js" or ".mjs" => "JavaScript",
            ".py" => "Python",
            ".sql" => "SQL",
            ".cs" => "C#",
            ".md" => "Markdown",
            ".ps1" => "PowerShell",
            ".bat" or ".cmd" => Localizer.Instance["ui.lang.commands"],
            ".yaml" or ".yml" => "YAML",
            ".ini" or ".cfg" or ".toml" => Localizer.Instance["ui.lang.settings"],
            ".log" => Localizer.Instance["ui.lang.log"],
            _ => Localizer.Instance["ui.lang.text"]
        };
    }

    // ------------------------------------------------------------------ состояние и статус
    private void SetStatusKey(string key, params object[] args)
    {
        _statusKey = key;
        _statusArgs = args ?? Array.Empty<object>();
        RenderStatus();
    }

    private void RenderStatus()
    {
        string raw = _statusKey.Length == 0 ? "" : Localizer.Instance.Format(_statusKey, _statusArgs);
        StatusText = MaskStatus(raw);
    }

    private string MaskStatus(string text)
    {
        if (string.IsNullOrEmpty(text) || EditUi.ShowSensitive) return text;
        return System.Text.RegularExpressions.Regex.Replace(text, @"[A-Za-z]:\\[^\r\n]*", Localizer.Instance["privacy.path_hidden"]);
    }

    // ------------------------------------------------------------------ ассоциации и обновление
    public void OpenAssociations()
    {
        try
        {
            // Окно могло быть скрыто в трее: диалог ассоциаций должен иметь видимого владельца.
            ShowWindowRequested?.Invoke();
            ProgramLog.Write("ассоциации: открываю окно");
            _dialogs?.ShowAssociations(_assoc, () => AssociationsStore.Save(_assocPath, _assoc));
        }
        catch (Exception e) { ProgramLog.WriteCrash("ассоциации", e); }
    }

    public void OpenAssociationsFromApi()
    {
        Dispatcher.UIThread.Post(OpenAssociations);
    }

    // ------------------------------------------------------------------ API
    public void OpenFromApi(string path)
    {
        Dispatcher.UIThread.Post(() =>
        {
            ShowWindowRequested?.Invoke();
            OpenPathCore(path);
        });
    }

    public JsonObject SetLanguageFromApi(string lang)
    {
        Dispatcher.UIThread.Post(() => EditUi.Runtime.SetLanguage(lang));
        return new JsonObject { ["ok"] = true, ["language"] = lang };
    }

    public JsonObject SetThemeFromApi(string theme)
    {
        Dispatcher.UIThread.Post(() => EditUi.Runtime.SetTheme(theme));
        return new JsonObject { ["ok"] = true, ["theme"] = theme };
    }

    public JsonObject ConvertFromApi(string enc)
    {
        Dispatcher.UIThread.Post(() =>
        {
            SelectedEncoding = DocumentService.NormalizeEncodingLabel(enc);
            ConvertEncoding();
        });
        return new JsonObject { ["ok"] = true, ["enc"] = DocumentService.NormalizeEncodingLabel(enc) };
    }

    public JsonObject BuildApiState()
    {
        return Dispatcher.UIThread.Invoke(() => new JsonObject
        {
            ["program"] = "SiaEdit",
            ["version"] = Version,
            ["mode"] = Mode,
            ["file"] = EditUi.Hidden ? Localizer.Instance["privacy.path_hidden"] : (_path ?? ""),
            ["file_hidden"] = EditUi.Hidden,
            ["dirty"] = _dirty,
            ["encoding"] = _encodingName,
            ["previewOnDemand"] = _previewOnDemand,
            ["previewVisible"] = PreviewPaneShown,
            ["split"] = _splitEnabled,
            ["wrap"] = _wordWrap,
            ["editorWidth"] = _surface?.EditorWidth ?? 0,
            ["previewWidth"] = _surface?.PreviewWidth ?? 0,
            ["webFailed"] = WebViewState.Failed,
            ["theme"] = EditUi.State.ThemeId,
            ["theme_picker"] = ThemePickerProvider?.Invoke() ?? "list",
            ["theme_list_present"] = ThemeListPresentProvider?.Invoke() ?? true,
            ["language"] = Localizer.Instance.Language,
            ["language_picker"] = LanguagePickerProvider?.Invoke() ?? "list",
            ["language_list_present"] = LanguageListPresentProvider?.Invoke() ?? true,
            ["show_sensitive"] = EditUi.ShowSensitive,
            ["privacy_icon"] = EditUi.ShowSensitive ? "ICON-004-2" : "ICON-004-1",
            ["no_tray"] = EditUi.NoTray,
            ["status"] = _statusText
        });
    }

    // ------------------------------------------------------------------ локализация
    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(string.Empty);
        RefreshHeader();
        RenderStatus();
        OnPropertyChanged(nameof(EncodingTooltip));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Localizer.Instance.PropertyChanged -= OnLocalizerChanged;
        _mdTimer?.Stop();
        _api?.Stop();
        _api = null;
    }
}
