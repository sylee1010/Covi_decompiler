using System.IO;
using System.Windows;
using DecompDiff.Core.Models;
using DecompDiff.Core.Services;
using Microsoft.Win32;

namespace DecompDiff.App.Views;

public partial class HtmlReportSaveWindow : Window
{
    public HtmlReportSaveChoice? Choice { get; private set; }

    public HtmlReportSaveWindow(string suggestedFileName, string? initialDirectory)
    {
        InitializeComponent();
        FileNameBox.Text = suggestedFileName;
        FolderBox.Text = initialDirectory ?? "";
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "HTML 리포트를 저장할 폴더",
            Multiselect = false
        };
        if (Directory.Exists(FolderBox.Text))
        {
            dialog.InitialDirectory = FolderBox.Text;
        }

        if (dialog.ShowDialog() == true)
        {
            FolderBox.Text = dialog.FolderName;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var folder = FolderBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(folder))
        {
            Hint.Text = "저장 위치를 선택하세요.";
            return;
        }

        if (File.Exists(folder))
        {
            Hint.Text = "저장 위치가 파일입니다. 폴더를 선택하세요.";
            return;
        }

        var fileName = FolderReportNames.NormalizeUserFileName(FileNameBox.Text);
        FileNameBox.Text = fileName;
        Choice = new HtmlReportSaveChoice
        {
            Folder = folder,
            FileName = fileName
        };
        DialogResult = true;
    }
}
