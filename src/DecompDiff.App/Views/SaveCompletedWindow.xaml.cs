using System.IO;
using System.Windows;

namespace DecompDiff.App.Views;

public partial class SaveCompletedWindow : Window
{
    private readonly string _folder;

    public SaveCompletedWindow(string folder, IReadOnlyList<string> files)
    {
        _folder = folder;
        InitializeComponent();
        FolderText.Text = folder;
        FilesList.ItemsSource = files.Select(Path.GetFileName).Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_folder);
            CopyStatus.Text = "저장 위치를 복사했습니다.";
        }
        catch (Exception exception)
        {
            CopyStatus.Text = "저장 위치를 복사하지 못했습니다. " + exception.Message;
        }
    }
}
