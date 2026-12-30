using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using kcsj.I18n;
using kcsj.Models;
using kcsj.Services;

namespace kcsj.Views;

public partial class DataInputWindow : Window
{
    private static FilePickerFileType CreateTextFileType() => new(
        Localization.Get("DataInput_TextFileType"))
    {
        Patterns = ["*.txt"],
        MimeTypes = ["text/plain"]
    };

    private TabControl TabsControl => this.FindControl<TabControl>("DataTabs")!;
    private TextBlock StatusControl => this.FindControl<TextBlock>("InputStatusText")!;
    private TextBox KnownPathControl => this.FindControl<TextBox>("KnownPathTextBox")!;
    private TextBox ObservationPathControl => this.FindControl<TextBox>("ObservationPathTextBox")!;
    private TextBox KnownPreviewControl => this.FindControl<TextBox>("KnownPreviewTextBox")!;
    private TextBox ObservationPreviewControl => this.FindControl<TextBox>("ObservationPreviewTextBox")!;
    private TextBox ManualKnownControl => this.FindControl<TextBox>("ManualKnownTextBox")!;
    private TextBox ManualObservationControl => this.FindControl<TextBox>("ManualObservationTextBox")!;

    private List<KnownPoint> _fileKnownPoints = [];
    private List<Observation> _fileObservations = [];

    public DataInputWindow()
        : this(0)
    {
    }

    public DataInputWindow(int selectedTab)
    {
        AvaloniaXamlLoader.Load(this);
        TabsControl.SelectedIndex = Math.Clamp(selectedTab, 0, 1);
    }

    private async void BrowseKnownFile_Click(object? sender, RoutedEventArgs e)
    {
        string? path = await PickTextFileAsync(Localization.Get("DataInput_PickKnownFileTitle"));
        if (path is not null)
        {
            KnownPathControl.Text = path;
            _fileKnownPoints = [];
        }
    }

    private async void BrowseObservationFile_Click(object? sender, RoutedEventArgs e)
    {
        string? path = await PickTextFileAsync(Localization.Get("DataInput_PickObservationFileTitle"));
        if (path is not null)
        {
            ObservationPathControl.Text = path;
            _fileObservations = [];
        }
    }

    private async Task<string?> PickTextFileAsync(string title)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter = [CreateTextFileType(), FilePickerFileTypes.All]
            });

        return files.FirstOrDefault()?.Path.LocalPath;
    }

    private async void PreviewFiles_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            LoadFileData();
            ShowFilePreview();
            StatusControl.Text = Localization.Format(
                "DataInput_PreviewComplete",
                _fileKnownPoints.Count,
                _fileObservations.Count);
            LogService.AddLog(Localization.Get("Log_FilePreviewSuccess"));
        }
        catch (Exception exception)
        {
            ClearFilePreview();
            LogService.AddLog(Localization.Format("Log_DataPreviewFailed", exception.Message));
            await DialogWindow.ShowMessageAsync(
                this,
                Localization.Get("Dialog_DataPreviewFailedTitle"),
                exception.Message);
        }
    }

    private async void ImportFiles_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            LoadFileData();
            DataStore.SetData(
                _fileKnownPoints,
                _fileObservations,
                "DataSource_FileImport");
            LogService.AddLog(Localization.Get("Log_FileImportSuccess"));
            Close(true);
        }
        catch (Exception exception)
        {
            LogService.AddLog(Localization.Format("Log_ImportFailed", exception.Message));
            await DialogWindow.ShowMessageAsync(
                this,
                Localization.Get("Dialog_ImportFailedTitle"),
                exception.Message);
        }
    }

    private async void PreviewManual_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            (List<KnownPoint> knownPoints, List<Observation> observations) = ParseManualData();
            StatusControl.Text = Localization.Format(
                "DataInput_ManualCheckPassed",
                knownPoints.Count,
                observations.Count);
            await DialogWindow.ShowMessageAsync(
                this,
                Localization.Get("DataInput_ManualPreviewTitle"),
                InputParser.BuildKnownPointsPreview(knownPoints) + "\n" +
                InputParser.BuildObservationsPreview(observations));
        }
        catch (Exception exception)
        {
            LogService.AddLog(Localization.Format("Log_ManualCheckFailed", exception.Message));
            await DialogWindow.ShowMessageAsync(
                this,
                Localization.Get("DataInput_InputErrorTitle"),
                exception.Message);
        }
    }

    private async void SaveManual_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            (List<KnownPoint> knownPoints, List<Observation> observations) = ParseManualData();
            DataStore.SetData(
                knownPoints,
                observations,
                "DataSource_ManualInput");
            LogService.AddLog(Localization.Get("Log_ManualDataSaved"));
            Close(true);
        }
        catch (Exception exception)
        {
            LogService.AddLog(Localization.Format("Log_ManualSaveError", exception.Message));
            await DialogWindow.ShowMessageAsync(
                this,
                Localization.Get("DataInput_InputErrorTitle"),
                exception.Message);
        }
    }

    private void LoadFileData()
    {
        string knownPath = KnownPathControl.Text?.Trim() ?? string.Empty;
        string observationPath = ObservationPathControl.Text?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(knownPath))
        {
            throw new InvalidOperationException(
                Localization.Get("DataInput_SelectKnownFileFirst"));
        }

        if (string.IsNullOrWhiteSpace(observationPath))
        {
            throw new InvalidOperationException(
                Localization.Get("DataInput_SelectObservationFileFirst"));
        }

        _fileKnownPoints = InputParser.ReadKnownPointsFile(knownPath);
        _fileObservations = InputParser.ReadObservationsFile(observationPath);
    }

    private void ShowFilePreview()
    {
        KnownPreviewControl.Text = InputParser.BuildKnownPointsPreview(_fileKnownPoints);
        ObservationPreviewControl.Text = InputParser.BuildObservationsPreview(_fileObservations);
    }

    private void ClearFilePreview()
    {
        _fileKnownPoints = [];
        _fileObservations = [];
        KnownPreviewControl.Text = string.Empty;
        ObservationPreviewControl.Text = string.Empty;
    }

    private (List<KnownPoint> KnownPoints, List<Observation> Observations) ParseManualData() =>
        (
            InputParser.ParseKnownPointsText(ManualKnownControl.Text ?? string.Empty),
            InputParser.ParseObservationsText(ManualObservationControl.Text ?? string.Empty)
        );

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
