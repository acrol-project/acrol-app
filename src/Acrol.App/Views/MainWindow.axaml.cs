using Acrol.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace Acrol.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            List<string> files = (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
            if (files.Count > 0 && Model is { } model) await model.Drop(files);
        });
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
}
