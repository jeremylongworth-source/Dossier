using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace EvidencePack.Desktop;

public partial class HelpWindow : Window
{
    private const string GuideUrl = "https://github.com/jeremylongworth-source/Dossier/wiki";

    public HelpWindow() => InitializeComponent();

    private void OpenGuide(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(GuideUrl) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            GuideError.Text = $"Could not open the browser. Copy this address: {GuideUrl}";
            GuideError.Visibility = Visibility.Visible;
            GuideError.Focus();
            GuideError.SelectAll();
        }
    }
}
