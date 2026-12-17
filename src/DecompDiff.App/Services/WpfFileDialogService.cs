using System.Windows;
using DecompDiff.App.Views;
using DecompDiff.Core.Interfaces;
using DecompDiff.Core.Models;
using Microsoft.Win32;

namespace DecompDiff.App.Services;

public sealed class WpfFileDialogService : IFileDialogService
{
    public string? PickClassFile(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "Java Class (*.class)|*.class",
            CheckFileExists = true,
            Multiselect = false
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickAssemblyFile(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = ".NET 어셈블리 (*.dll;*.exe;*.winmd)|*.dll;*.exe;*.winmd|모든 파일 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickSaveFile(string title, string filter, string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = suggestedFileName,
            AddExtension = true,
            OverwritePrompt = true
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false
        };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public HtmlReportSaveChoice? PickHtmlReport(string suggestedFileName, string? initialDirectory)
    {
        var dialog = new HtmlReportSaveWindow(suggestedFileName, initialDirectory);
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive)
            ?? Application.Current?.MainWindow;
        if (owner is not null && owner.IsLoaded && !ReferenceEquals(owner, dialog))
        {
            dialog.Owner = owner;
        }

        return dialog.ShowDialog() == true ? dialog.Choice : null;
    }

    public bool Confirm(string message, string title) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void ShowMessage(string message, string title) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public bool NotifySaved(string folder, IReadOnlyList<string> files)
    {
        var dialog = new SaveCompletedWindow(folder, files);
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive)
            ?? Application.Current?.MainWindow;
        if (owner is not null && owner.IsLoaded && !ReferenceEquals(owner, dialog))
        {
            dialog.Owner = owner;
        }

        dialog.ShowDialog();
        return ExplorerOpener.TryOpen(folder);
    }

    public bool OpenFolder(string folder) => ExplorerOpener.TryOpen(folder);
}
