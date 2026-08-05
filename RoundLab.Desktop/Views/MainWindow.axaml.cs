using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using RoundLab.Application.Import;
using RoundLab.Desktop.ViewModels;

namespace RoundLab.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = HasDemoFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        var paths = new List<string>();
        if (e.DataTransfer.Contains(DataFormat.File))
        {
            var files = e.DataTransfer.TryGetFiles();
            if (files is not null)
            {
                foreach (var file in files)
                {
                    var path = file.TryGetLocalPath();
                    if (!string.IsNullOrEmpty(path))
                        paths.Add(path);
                }
            }
        }

        if (paths.Count > 0)
            await vm.HandleDroppedDemoPathsAsync(paths);
    }

    private static bool HasDemoFiles(DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File))
            return false;

        var files = e.DataTransfer.TryGetFiles();
        return files?.Any(f =>
        {
            var path = f.TryGetLocalPath();
            return path is not null && DemoFileOpener.IsSupportedDemoPath(path);
        }) == true;
    }
}
