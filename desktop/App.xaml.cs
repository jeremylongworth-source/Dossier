using System.ComponentModel;
using System.Windows;

namespace EvidencePack.Desktop;

public partial class App : Application
{
    private ResourceDictionary? highContrastPalette;

    protected override void OnStartup(StartupEventArgs e)
    {
        ApplySystemContrast(SystemParameters.HighContrast);
        SystemParameters.StaticPropertyChanged += SystemParametersChanged;
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemParameters.StaticPropertyChanged -= SystemParametersChanged;
        base.OnExit(e);
    }

    private void SystemParametersChanged(object? sender, PropertyChangedEventArgs e) =>
        _ = Dispatcher.InvokeAsync(() => ApplySystemContrast(SystemParameters.HighContrast));

    private void ApplySystemContrast(bool enabled)
    {
        if (highContrastPalette is not null)
            Resources.MergedDictionaries.Remove(highContrastPalette);
        highContrastPalette = null;
        if (!enabled) return;

        highContrastPalette = new ResourceDictionary
        {
            ["Canvas"] = SystemColors.WindowBrush,
            ["Surface"] = SystemColors.WindowBrush,
            ["Inset"] = SystemColors.WindowBrush,
            ["Ink"] = SystemColors.WindowTextBrush,
            ["Muted"] = SystemColors.WindowTextBrush,
            ["DisabledInk"] = SystemColors.GrayTextBrush,
            ["Line"] = SystemColors.WindowTextBrush,
            ["InputLine"] = SystemColors.WindowTextBrush,
            ["Masthead"] = SystemColors.WindowBrush,
            ["MastheadInk"] = SystemColors.WindowTextBrush,
            ["Accent"] = SystemColors.HighlightBrush,
            ["AccentHover"] = SystemColors.HighlightBrush,
            ["AccentWash"] = SystemColors.WindowBrush,
            ["SelectedTab"] = SystemColors.HighlightBrush,
            ["SelectedTabText"] = SystemColors.HighlightTextBrush,
            ["OnAccent"] = SystemColors.HighlightTextBrush,
            ["Focus"] = SystemColors.WindowTextBrush
        };
        Resources.MergedDictionaries.Add(highContrastPalette);
    }
}
