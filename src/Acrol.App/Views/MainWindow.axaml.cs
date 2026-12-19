using System.ComponentModel;
using Acrol.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace Acrol.App.Views;

public sealed partial class MainWindow : Window
{
    private MainViewModel? _model;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            bool files = e.DataTransfer.Contains(DataFormat.File);
            e.DragEffects = files ? DragDropEffects.Copy : DragDropEffects.None;
            if (Model is { } model) model.IsDragging = files && !model.Dialog.IsOpen;
        });
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => { if (Model is { } model) model.IsDragging = false; });
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            if (Model is not { } model) return;
            model.IsDragging = false;
            List<string> files = (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
            if (files.Count > 0) await model.Drop(files);
        });
        // Alt+Left and the back key go back, and so does the back button of a mouse, as in a browser.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if ((e.Key == Key.Left && e.KeyModifiers == KeyModifiers.Alt || e.Key == Key.BrowserBack) && Model is { Dialog.IsOpen: false } model)
            {
                model.BackCommand.Execute(null);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsXButton1Pressed && Model is { Dialog.IsOpen: false } model) model.BackCommand.Execute(null);
        }, RoutingStrategies.Tunnel);
        // The player may have changed something in between: installed RageOpenV, or put a file in the folder.
        Activated += async (_, _) =>
        {
            if (Model is not { Dialog.IsOpen: false } model) return;
            await model.Refresh();
            await model.Maker.Look();
        };
        Closing += (_, e) => e.Cancel = Model?.IsChangingGame == true;
        Closed += (_, _) =>
        {
            Model?.Dialog.Stop?.Invoke();
            Model?.Dialog.Close();
            Model?.Maker.CloseStation();
        };
    }

    private MainViewModel? Model => DataContext as MainViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model != null) _model.Dialog.PropertyChanged -= DialogChanged;
        _model = Model;
        if (_model != null) _model.Dialog.PropertyChanged += DialogChanged;
    }

    /// <summary>A question takes the keyboard: Enter is its safe answer, which is no when a yes removes something.</summary>
    private void DialogChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Dialog.IsOpen) || _model is not { Dialog: { IsOpen: true } dialog }) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (dialog.IsWaiting) StopButton.Focus();
            else if (dialog.IsDanger && dialog.No != null) NoButton.Focus();
            else YesButton.Focus();
        }, DispatcherPriority.Loaded);
    }
}
