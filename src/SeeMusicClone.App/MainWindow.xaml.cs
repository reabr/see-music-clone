using System.Windows;
using SeeMusicClone.App.ViewModels;

namespace SeeMusicClone.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        FallingNotes.EditStarted += (_, _) => _viewModel.BeginNoteEdit();
        FallingNotes.NotesEdited += (_, e) => _viewModel.ApplyNoteEdit(e.Notes, e.Action);
        FallingNotes.EditCompleted += (_, _) => _viewModel.CompleteNoteEdit();

        Closed += (_, _) => _viewModel.Dispose();
    }
}
