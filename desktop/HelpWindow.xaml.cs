using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace EvidencePack.Desktop;

public partial class HelpWindow : Window
{
    private const string GuideUrl = "https://github.com/jeremylongworth-source/Dossier/wiki";

    internal static string ExamplePath { get; } = Path.Combine(AppContext.BaseDirectory, "examples", "spec.json");

    private readonly string verifierPath;

    public HelpWindow(string verifierPath)
    {
        this.verifierPath = verifierPath.Trim();
        InitializeComponent();
    }

    private void LoadExample(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ExamplePath)
            || !File.Exists(Path.Combine(Path.GetDirectoryName(ExamplePath)!, "input.csv")))
        {
            ShowMessage("The bundled example files are missing. Restore the examples folder beside the application.");
            return;
        }

        DialogResult = true;
    }

    private async void CheckSetup(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.IsEnabled = false;
        string message;
        try
        {
            message = await PythonRuntime.CheckSetup();
            message += Path.IsPathFullyQualified(verifierPath) && File.Exists(verifierPath)
                ? " BagIt verifier file found."
                : " BagIt verifier file unavailable. Close Help and choose Pick verifier script.";
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or Win32Exception)
        {
            message = error.Message;
        }
        finally
        {
            button.IsEnabled = true;
        }

        if (IsLoaded) ShowMessage(message);
    }

    private void OpenGuide(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(GuideUrl) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            ShowMessage($"Could not open the browser. Copy this address: {GuideUrl}");
        }
    }

    private void ShowMessage(string message)
    {
        HelpMessage.Text = message;
        HelpMessage.Visibility = Visibility.Visible;
        HelpMessage.Focus();
        HelpMessage.SelectAll();
    }
}
