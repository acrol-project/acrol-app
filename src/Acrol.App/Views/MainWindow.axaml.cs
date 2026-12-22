using System.ComponentModel;
using Acrol.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;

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
            // Ctrl+S saves the station that is open. What is being typed into a box of its own counts first.
            if (e.Key == Key.S && e.KeyModifiers == KeyModifiers.Control && Model is { Dialog.IsOpen: false, OnEditor: true, Maker.Station: { } station })
            {
                (FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<Design.StepBox>()?.Commit();
                station.SaveChangesCommand.Execute(null);
                e.Handled = true;
                return;
            }
            // Ctrl+F goes to the search box of the list of sounds that is open, and Esc in it empties it.
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control && Model is { Dialog.IsOpen: false, OnEditor: true } && SearchBox() is { } search)
            {
                search.Focus();
                search.SelectAll();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && e.Source is TextBox { Name: "SearchBox", Text.Length: > 0 } typed)
            {
                typed.Text = "";
                e.Handled = true;
                return;
            }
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
        Closing += async (_, e) =>
        {
            if (Model is not { } model || _mayClose) return;
            if (model.IsChangingGame) e.Cancel = true;
            else if (model.Maker.Station is { HasUnsavedChanges: true } && !model.Maker.AutoSaves)
            {
                // The question takes longer than Windows waits: the window stays, and closes again once it is answered.
                e.Cancel = true;
                if (!await model.Maker.MayClose()) return;
                _mayClose = true;
                Close();
            }
        };
        Closed += (_, _) =>
        {
            Model?.Dialog.Stop?.Invoke();
            Model?.Dialog.Close();
            Model?.Maker.CloseStation();
        };
    }

    private bool _mayClose;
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

    private TextBox? SearchBox() => this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b.Name == "SearchBox" && b.IsEffectivelyVisible);
}
