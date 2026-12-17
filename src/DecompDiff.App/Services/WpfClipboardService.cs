using System.Windows;
using DecompDiff.Core.Interfaces;

namespace DecompDiff.App.Services;

public sealed class WpfClipboardService : IClipboardService
{
    public void SetText(string text) => Clipboard.SetText(text);
}
