using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SimpleDisk.Presentation.ViewModels;

namespace SimpleDisk.Presentation.Views.Pages;

public partial class StorageAnalyzerPage : UserControl
{
    public StorageAnalyzerPage()
    {
        InitializeComponent();
    }

    private void OnTreeViewSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is StorageAnalyzerViewModel vm && e.NewValue is FolderTreeItemViewModel node)
        {
            vm.SelectedFolderNode = node;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control &&
            e.Key is Key.F or Key.K)
        {
            GlobalSearchBox.Focus();
            GlobalSearchBox.SelectAll();
            e.Handled = true;
        }
    }
}
