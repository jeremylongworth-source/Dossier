using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace EvidencePack.Desktop;

public partial class HelpWindow : Window
{
    private const string GuideUrl = "https://github.com/jeremylongworth-source/Dossier/wiki";

    internal static string ExamplePath { get; } = Path.Combine(AppContext.BaseDirectory, "examples", "spec.json");

    public HelpWindow() => InitializeComponent();

    private void LoadExample(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ExamplePath)
            || !File.Exists(Path.Combine(Path.GetDirectoryName(ExamplePath)!, "input.csv")))
        {
            ShowError("The bundled example files are missing. Restore the examples folder beside the application.");
            return;
        }

        DialogResult = true;
    }

    private void OpenGuide(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(GuideUrl) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            ShowError($"Could not open the browser. Copy this address: {GuideUrl}");
        }
    }

    private void ShowError(string message)
    {
        HelpError.Text = message;
        HelpError.Visibility = Visibility.Visible;
        HelpError.Focus();
        HelpError.SelectAll();
    }
}
