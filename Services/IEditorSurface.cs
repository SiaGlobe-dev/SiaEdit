/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;

namespace SiaEdit.Services;

/// <summary>Контракт редактора для ViewModel: только операции с текстом и просмотром, без привязки VM к контролам.</summary>
public interface IEditorSurface
{
    string GetText();
    void SetText(string text);
    double FontSize { get; set; }
    int SelectionStart { get; }
    int SelectionLength { get; }
    int CaretOffset { get; set; }
    int CaretLine { get; }
    int CaretColumn { get; }
    void Select(int start, int length);
    void ScrollToLine(int line);
    int LineNumberAtOffset(int offset);
    void SetWordWrap(bool wrap);
    void ApplyHighlighting(string? path);
    void FocusEditor();
    void SpaceLineNumbers();
    void ShowPreviewHtml(string html);
    void ShowPreviewUri(string path);
    void ClearPreview();
    void RefreshLayout();
    double EditorWidth { get; }
    double PreviewWidth { get; }
    string GetSelectedText();
    void Undo();
    void Redo();
    void Cut();
    void Copy();
    void Paste();
    void DeleteSelection();
    void SelectAll();
    bool CanUndo { get; }
    bool CanRedo { get; }
    bool CanCut { get; }
    bool CanCopy { get; }
    bool CanPaste { get; }
    bool CanDelete { get; }
    bool CanSelectAll { get; }
    event EventHandler? TextChanged;
    event EventHandler? CaretChanged;
}
