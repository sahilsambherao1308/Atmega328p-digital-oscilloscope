using System.Collections.Specialized;

using Avalonia.Controls;
using Avalonia.Threading;
using DesktopApp.ViewModels;

namespace DesktopApp.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        DataContextChanged += (_, _) => AttachViewModel(DataContext as MainViewModel);

        Closed += (_, _) =>
        {
            AttachViewModel(null);

            if (DataContext is MainViewModel viewModel)
            {
                viewModel.Dispose();
            }
        };
    }

    private void AttachViewModel(MainViewModel? viewModel)
    {
        if (_viewModel is not null)
            _viewModel.LogLines.CollectionChanged -= OnLogLinesChanged;

        _viewModel = viewModel;

        if (_viewModel is not null)
            _viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
    }

    // Keep the console scrolled to the newest line.
    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
        {
            Dispatcher.UIThread.Post(
                () => this.FindControl<ScrollViewer>("LogScroll")?.ScrollToEnd(),
                DispatcherPriority.Background);
        }
    }
}
