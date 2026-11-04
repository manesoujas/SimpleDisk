using System.Windows;
using System.Windows.Controls;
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
}
