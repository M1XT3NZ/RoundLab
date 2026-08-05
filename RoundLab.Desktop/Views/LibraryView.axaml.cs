using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using RoundLab.Desktop.ViewModels;

namespace RoundLab.Desktop.Views;

public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();
    }

    private void OnMatchDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is LibraryViewModel vm && vm.SelectedMatch is { CanOpen: true })
            vm.OpenMatchCommand.Execute(null);
    }
}
