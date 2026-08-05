using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using RoundLab.Desktop.Controls;
using RoundLab.Desktop.ViewModels;

namespace RoundLab.Desktop.Views;

public partial class MatchViewerView : UserControl
{
    public MatchViewerView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        AttachedToVisualTree += (_, _) => Focus();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MatchViewerViewModel vm)
            return;

        vm.RequestFitMap = () => Map.FitToWindow();
        vm.RequestMapSnapshotAsync = CaptureMapSnapshotAsync;

        Timeline.SeekRequested += progress =>
        {
            vm.Progress = progress;
        };
        Timeline.MarkerClicked += marker =>
        {
            vm.SeekToMarkerCommand.Execute(marker);
        };
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MatchViewerViewModel vm)
            return;

        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var key = e.Key.ToString();
        vm.HandleKey(key, shift);
        e.Handled = true;
    }

    private async Task CaptureMapSnapshotAsync()
    {
        if (DataContext is not MatchViewerViewModel vm)
            return;

        var top = TopLevel.GetTopLevel(this)
                  ?? (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (top is null) return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save map snapshot",
            SuggestedFileName = $"{vm.MapName}_R{vm.SelectedRound?.RoundNumber ?? 0}.png",
            FileTypeChoices =
            [
                new FilePickerFileType("PNG image") { Patterns = ["*.png"] }
            ]
        });

        if (file is null) return;
        var path = file.TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        var size = new PixelSize(
            Math.Max(1, (int)Map.Bounds.Width),
            Math.Max(1, (int)Map.Bounds.Height));

        var dpi = new Vector(96, 96);
        using var rtb = new RenderTargetBitmap(size, dpi);
        rtb.Render(Map);
        rtb.Save(path, PngBitmapEncoderOptions.Default);
        vm.StatusMessage = $"Saved snapshot {Path.GetFileName(path)}";
    }
}
