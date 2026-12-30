/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SiaEdit.Services;

public enum SaveChoice { Save, Skip, Cancel }

/// <summary>Диалоги и дочерние окна — через сервис, ViewModel не создаёт окна сама.</summary>
public interface IDialogService
{
    Task<string?> OpenFileAsync();
    Task<string?> SaveFileAsync(string? suggestedName);
    Task<SaveChoice> ConfirmSaveAsync(string fileName);
    void ShowAssociations(Dictionary<string, AssociationEntry> map, Action onApplied);
}
