using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Acrol.App.Views;

public sealed partial class StationsView : UserControl
{
    public StationsView()
    {
        InitializeComponent();
        // The name of a new station can be typed at once.
        NamingPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && NamingPanel.IsVisible) Dispatcher.UIThread.Post(() => NewNameBox.Focus(), DispatcherPriority.Loaded);
        };
    }
}
