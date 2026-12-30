/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SiaEdit.Services;

namespace SiaEdit.Views;

/// <summary>Маленький вопрос «Сохранить изменения?» — как в обычных редакторах.</summary>
public sealed class SavePromptWindow : Window
{
    private readonly TaskCompletionSource<SaveChoice> _result = new();

    public SavePromptWindow(string fileName)
    {
        var loc = Localizer.Instance;
        Title = loc["dialog.close_changes_title"];
        Width = 560;
        Height = 220;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(Color.Parse("#F2F5FA"));
        FontFamily = new FontFamily("Segoe UI");

        var root = new StackPanel { Margin = new Thickness(22), Spacing = 16 };
        root.Children.Add(new TextBlock
        {
            Text = loc.Format("dialog.file_changed_fmt", fileName),
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Foreground = new SolidColorBrush(Color.Parse("#0F2340")),
            TextWrapping = TextWrapping.Wrap
        });
        root.Children.Add(new TextBlock
        {
            Text = loc["dialog.save_before_close"],
            FontSize = 16,
            Foreground = new SolidColorBrush(Color.Parse("#3F4C63")),
            TextWrapping = TextWrapping.Wrap
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = loc["dialog.save"], Padding = new Thickness(20, 10), CornerRadius = new CornerRadius(10), FontSize = 17, FontWeight = FontWeight.Bold };
        save.Classes.Add("primary");
        save.Click += (_, _) => Finish(SaveChoice.Save);
        var skip = new Button { Content = loc["dialog.dont_save"], Padding = new Thickness(20, 10), CornerRadius = new CornerRadius(10), FontSize = 17, FontWeight = FontWeight.Bold };
        skip.Classes.Add("ghost");
        skip.Click += (_, _) => Finish(SaveChoice.Skip);
        var cancel = new Button { Content = loc["dialog.cancel"], Padding = new Thickness(20, 10), CornerRadius = new CornerRadius(10), FontSize = 17, FontWeight = FontWeight.Bold };
        cancel.Classes.Add("ghost");
        cancel.Click += (_, _) => Finish(SaveChoice.Cancel);
        buttons.Children.Add(save);
        buttons.Children.Add(skip);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);
        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape) Finish(SaveChoice.Cancel);
        };
    }

    private void Finish(SaveChoice choice)
    {
        if (!_result.Task.IsCompleted) _result.SetResult(choice);
        Close();
    }

    public Task<SaveChoice> Result => _result.Task;
}
