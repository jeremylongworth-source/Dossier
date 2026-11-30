using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using Microsoft.Win32;

namespace EvidencePack.Desktop;

public partial class MainWindow : Window
{
    private void ShowHelp(object sender, ExecutedRoutedEventArgs e)
    {
        if (new HelpWindow(Verifier.Text, canChangePython: operation is null) { Owner = this }.ShowDialog() != true) return;
        if (operation is not null)
        {
            Announce("Wait for the current operation to finish before loading the example.");
            Status.Focus();
            return;
        }

        LoadDraft(HelpWindow.ExamplePath);
    }

    private void FocusStatusOnF6(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F6 && Keyboard.Modifiers == ModifierKeys.None)
            e.Handled = Status.Focus();
    }

    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
    private string savedDraft;
    private (string Path, string Pin)? createdBag;
    private (string Path, string Pin)? publishedBag;
    private CancellationTokenSource? operation;

    public MainWindow()
    {
        InitializeComponent();
        Verifier.Text = Environment.GetEnvironmentVariable("EVIDENCEPACK_BAGIT_SCRIPT") ?? "";
        Specification.Text = new JsonObject
        {
            ["version"] = "0.2.0",
            ["package_id"] = Guid.NewGuid().ToString(),
            ["export_id"] = Guid.NewGuid().ToString(),
            ["created_at"] = DateTimeOffset.UtcNow.ToString("O"),
            ["items"] = new JsonArray(),
            ["requirements"] = new JsonObject
            {
                ["version"] = "0.2.0", ["template_id"] = "local-checklist",
                ["template_version"] = "1", ["requirements"] = new JsonArray()
            }
        }.ToJsonString(Pretty);
        savedDraft = Specification.Text;
        Closing += (_, args) =>
        {
            if (operation is null)
            {
                args.Cancel = !CanDiscardDraft();
                return;
            }
            args.Cancel = true;
            Announce(CancelOperationButton.IsEnabled
                ? "An operation is running. Cancel it or wait for it to finish before closing."
                : "Waiting for the operation to stop before closing.");
            if (CancelOperationButton.IsEnabled) CancelOperationButton.Focus();
        };
        foreach (var input in new[] { Bag, Pin, Verifier, Publication, Destination, Specification })
            input.TextChanged += (_, _) =>
            {
                if (Report.Text.Length == 0) return;
                Report.Clear();
                Announce("Inputs changed. Run the operation again for current results.");
            };
    }

    private void PickVerifier(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "Select BagIt verifier", Filter = "Python scripts (*.py)|*.py" };
        if (picker.ShowDialog(this) == true) Verifier.Text = picker.FileName;
    }

    private void PickBag(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Select evidence bag" };
        if (picker.ShowDialog(this) == true) Bag.Text = picker.FolderName;
    }

    private void PickBagParent(object sender, RoutedEventArgs e) =>
        PickOutputParent(Destination, "Choose the parent folder for the new evidence bag");

    private void PickPublicationParent(object sender, RoutedEventArgs e) =>
        PickOutputParent(Publication, "Choose the parent folder for the published copy");

    private void PickOutputParent(System.Windows.Controls.TextBox destination, string title)
    {
        var picker = new OpenFolderDialog { Title = title };
        if (picker.ShowDialog(this) != true) return;
        destination.Text = Path.EndsInDirectorySeparator(picker.FolderName)
            ? picker.FolderName : picker.FolderName + Path.DirectorySeparatorChar;
        destination.Focus();
        destination.CaretIndex = destination.Text.Length;
        Announce("Enter the new folder name after the selected path.");
    }

    private void OpenDraft(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "Open evidence package draft", Filter = "JSON files (*.json)|*.json" };
        if (picker.ShowDialog(this) == true) LoadDraft(picker.FileName);
    }

    private void LoadDraft(string path)
    {
        try
        {
            var original = File.ReadAllText(path);
            var draft = CheckDraft(original, Path.GetDirectoryName(path));
            if (!CanDiscardDraft()) return;
            Specification.Text = savedDraft = draft;
            GapLabel.Clear();
            GapReason.Clear();
            CreateBagTab.IsSelected = true;
            Specification.Focus();
            Announce(draft == original ? "Draft opened." : "Draft opened. Relative source paths were resolved from the draft folder.");
        }
        catch (Exception error) { Announce(error.Message); }
    }

    private void SaveDraft(object sender, RoutedEventArgs e)
    {
        var picker = new SaveFileDialog { Title = "Save evidence package draft", Filter = "JSON files (*.json)|*.json",
            DefaultExt = ".json", AddExtension = true, OverwritePrompt = false };
        try
        {
            if (HasUnfinishedGap())
                throw new InvalidOperationException("Add or clear the unfinished requirement before saving the draft.");
            CheckDraft(Specification.Text);
            if (picker.ShowDialog(this) != true) return;
            var draft = Specification.Text;
            using (var output = new FileStream(picker.FileName, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(output))
                writer.Write(draft);
            savedDraft = draft;
            Announce("Draft saved.");
        }
        catch (Exception error) { Announce(error.Message); }
    }

    private bool CanDiscardDraft() =>
        (Specification.Text == savedDraft && !HasUnfinishedGap()) ||
        MessageBox.Show(this, "Discard unsaved draft changes?", Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private bool HasUnfinishedGap() => GapLabel.Text.Length != 0 || GapReason.Text.Length != 0;

    private static string CheckDraft(string draft, string? sourceFolder = null)
    {
        if (JsonNode.Parse(draft) is not JsonObject spec || spec["items"] is not JsonArray items ||
            spec["requirements"] is not JsonObject checklist || checklist["requirements"] is not JsonArray)
            throw new InvalidOperationException("A draft must contain an items array and a requirements checklist.");
        var resolved = false;
        foreach (var item in items)
        {
            var source = item!["source"]!.GetValue<string>();
            if (sourceFolder is not null && !string.IsNullOrWhiteSpace(source) && !Path.IsPathRooted(source))
            {
                item["source"] = Path.GetFullPath(source, sourceFolder);
                resolved = true;
            }
            else
            {
                RequiredPath(source, "item source");
            }
        }
        return resolved ? spec.ToJsonString(Pretty) : draft;
    }

    private void AddFiles(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "Add evidence files", Multiselect = true };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            var spec = JsonNode.Parse(Specification.Text)!.AsObject();
            var items = spec["items"]!.AsArray();
            var checklist = spec["requirements"]!["requirements"]!.AsArray();
            foreach (var path in picker.FileNames)
            {
                var id = Guid.NewGuid().ToString();
                items.Add(new JsonObject { ["id"] = id, ["role"] = "original", ["source"] = path,
                    ["original_filename"] = Path.GetFileName(path), ["source_note"] = "Selected by operator",
                    ["parents"] = new JsonArray() });
                checklist.Add(new JsonObject { ["id"] = $"item-{id}", ["label"] = $"Include {Path.GetFileName(path)}",
                    ["importance"] = "required", ["status"] = "present", ["evidence_ids"] = new JsonArray(JsonValue.Create(id)) });
            }
            Specification.Text = spec.ToJsonString(Pretty);
            Announce("Files and checklist entries added.");
        }
        catch (Exception error) { Announce(error.Message); }
    }

    private void AddGap(object sender, RoutedEventArgs e)
    {
        var label = GapLabel.Text.Trim();
        var reason = GapReason.Text.Trim();
        if (label.Length == 0 || reason.Length == 0)
        {
            Announce("Enter a requirement label and the reason evidence is missing.");
            return;
        }
        try
        {
            var spec = JsonNode.Parse(Specification.Text)!.AsObject();
            spec["requirements"]!["requirements"]!.AsArray().Add(new JsonObject
            {
                ["id"] = $"gap-{Guid.NewGuid()}", ["label"] = label, ["reason"] = reason,
                ["importance"] = "required", ["status"] = "missing", ["evidence_ids"] = new JsonArray()
            });
            Specification.Text = spec.ToJsonString(Pretty);
            GapLabel.Clear();
            GapReason.Clear();
            GapLabel.Focus();
            Announce("Required gap added to the checklist.");
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or NullReferenceException)
        {
            Announce("Restore the checklist structure in the specification JSON before adding a gap.");
        }
    }

    private async void Inspect(object sender, RoutedEventArgs e) => await Run("inspect");
    private async void Verify(object sender, RoutedEventArgs e) => await Run("verify");
    private async void Publish(object sender, RoutedEventArgs e) => await Run("publish");
    private async void Create(object sender, RoutedEventArgs e) => await Run("create");

    private void ReviewCreated(object sender, RoutedEventArgs e)
    {
        if (createdBag is not { } created) return;
        if (!Directory.Exists(created.Path))
        {
            ReviewCreatedButton.IsEnabled = false;
            Announce("The created bag folder has moved. Choose its current location in Review bag.");
            return;
        }
        Bag.Text = created.Path;
        Pin.Text = created.Pin;
        Workspace.SelectedIndex = 0;
        Bag.Focus();
        Announce("Created bag and its original pin loaded. Choose Verify to check them.");
    }

    private void CancelOperation(object sender, RoutedEventArgs e)
    {
        CancelOperationButton.IsEnabled = false;
        operation?.Cancel();
    }

    private void ReviewPublished(object sender, RoutedEventArgs e)
    {
        if (publishedBag is not { } published) return;
        if (!Directory.Exists(published.Path))
        {
            ReviewPublishedButton.IsEnabled = false;
            Announce("The published copy has moved. Choose its current location in Review bag.");
            return;
        }
        Bag.Text = published.Path;
        Pin.Text = published.Pin;
        Bag.Focus();
        Announce(published.Pin.Length == 0
            ? "Published copy loaded. Enter an expected pin if available, then choose Verify."
            : "Published copy and expected pin loaded. Choose Verify to check them.");
    }

    private async Task Run(string verb)
    {
        if (operation is not null) return;
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        CancelOperationButton.IsEnabled = true;
        CancelOperationButton.Visibility = Visibility.Visible;
        var focused = Keyboard.FocusedElement as UIElement;
        VerifierInputs.IsEnabled = Workspace.IsEnabled = false;
        Report.Clear();
        if (verb == "create")
        {
            createdBag = null;
            ReviewCreatedButton.IsEnabled = false;
        }
        if (verb == "publish")
        {
            publishedBag = null;
            ReviewPublishedButton.IsEnabled = false;
        }
        string? temporary = null;
        try
        {
            Announce($"Running {verb}…");
            var args = new List<string> { verb };
            string? outputPath = null;
            if (verb == "create")
            {
                if (HasUnfinishedGap())
                    throw new InvalidOperationException("Add or clear the unfinished requirement before creating the bag.");
                CheckDraft(Specification.Text);
                outputPath = NewOutputFolder(Destination.Text, "bag");
                temporary = Path.GetTempFileName();
                await File.WriteAllTextAsync(temporary, Specification.Text);
                args.Add(temporary);
            }
            else
            {
                args.Add(RequiredPath(Bag.Text, "source bag folder"));
                if (verb == "publish") outputPath = NewOutputFolder(Publication.Text, "publication");
            }
            if (outputPath is not null) args.Add(outputPath);
            if (verb != "inspect")
            {
                var verifier = RequiredPath(Verifier.Text, "BagIt verifier script");
                if (!File.Exists(verifier)) throw new InvalidOperationException("Select an existing BagIt verifier script.");
                args.AddRange(["--bagit-script", verifier]);
                if (verb != "create" && !string.IsNullOrWhiteSpace(Pin.Text))
                {
                    var expectedPin = Pin.Text.Trim();
                    if (expectedPin.Length != 64 || !expectedPin.All(Uri.IsHexDigit))
                        throw new InvalidOperationException("Enter a SHA-256 pin with exactly 64 hexadecimal characters.");
                    args.AddRange(["--expected-tag-sha256", expectedPin.ToLowerInvariant()]);
                }
            }
            var (exit, result) = await Engine.Run(args, cancellation.Token);
            if (verb == "create" && exit is 0 or 1 && outputPath is not null &&
                result.TryGetProperty("tagmanifest_sha256", out var digest) && digest.GetString() is { } createdPin)
            {
                createdBag = (outputPath, createdPin);
                ReviewCreatedButton.IsEnabled = true;
            }
            if (verb == "publish" && exit is 0 or 1 && outputPath is not null &&
                result.TryGetProperty("published", out var published) && published.ValueKind == JsonValueKind.True)
            {
                publishedBag = (outputPath, Pin.Text.Trim());
                ReviewPublishedButton.IsEnabled = true;
            }
            Report.Text = JsonSerializer.Serialize(result, Pretty);
            var summary = new List<string>();
            if (result.TryGetProperty("bagit", out var bagit)) summary.Add($"BagIt {bagit}");
            if (result.TryGetProperty("pin", out var pin)) summary.Add($"Pin {pin.ToString().Replace('_', ' ')}");
            if (result.TryGetProperty("profile", out var profile)) summary.Add($"Profile {profile.ToString().Replace('_', ' ')}");
            if (result.TryGetProperty("requirements", out var requirements) &&
                requirements.ValueKind == JsonValueKind.Object)
            {
                if (requirements.TryGetProperty("status", out var status))
                    summary.Add($"Requirements {status}");
                if (requirements.TryGetProperty("error", out var checklistError))
                    summary.Add(checklistError.ToString());
            }
            if (result.TryGetProperty("profile_error", out var profileError)) summary.Add(profileError.ToString());
            if (result.TryGetProperty("verifier_error", out var verifierError)) summary.Add(verifierError.ToString());
            if (result.TryGetProperty("error", out var error)) summary.Add(error.ToString());
            var outcome = (verb, exit) switch
            {
                ("create", 0 or 1) => $"Bag created at {outputPath}.",
                ("publish", 0 or 1) => $"Bag published at {outputPath}.",
                ("verify", 0 or 1) => "Verification finished.",
                ("inspect", 0 or 1) => "Inspection finished.",
                ("create", _) => "Bag creation failed.",
                ("publish", _) => "Bag publication failed.",
                ("verify", _) => "Verification failed.",
                _ => "Inspection failed."
            };
            Announce($"{outcome} {string.Join(" · ", summary)}".TrimEnd());
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Announce(verb is "create" or "publish"
                ? "Operation canceled. Check the destination before retrying."
                : "Operation canceled.");
        }
        catch (Exception error) { Announce(error.Message); }
        finally
        {
            operation = null;
            CancelOperationButton.Visibility = Visibility.Collapsed;
            VerifierInputs.IsEnabled = Workspace.IsEnabled = true;
            if (temporary is not null) File.Delete(temporary);
            if (IsActive) focused?.Focus();
        }
    }

    private static string NewOutputFolder(string input, string purpose)
    {
        var path = RequiredPath(input, $"new {purpose} folder");
        if (Path.Exists(path))
            throw new InvalidOperationException($"Choose a new {purpose} folder. The selected path already exists.");
        if (!Directory.Exists(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path))))
            throw new InvalidOperationException($"Choose an existing parent folder for the new {purpose} folder.");
        return path;
    }

    private static string RequiredPath(string input, string label) =>
        Path.IsPathFullyQualified(input.Trim()) ? input.Trim() :
            throw new InvalidOperationException($"Enter an absolute path for {label}.");

    private void Announce(string message)
    {
        Status.Text = message;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
