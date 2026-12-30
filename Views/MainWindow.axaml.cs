using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using kcsj.I18n;
using kcsj.Models;
using kcsj.Services;

namespace kcsj.Views;

public partial class MainWindow : Window
{
    private TextBox LogControl => this.FindControl<TextBox>("LogTextBox")!;
    private TextBlock DataStatusControl => this.FindControl<TextBlock>("DataStatusText")!;
    private ComboBox WeightModelControl => this.FindControl<ComboBox>("WeightModelComboBox")!;
    private ComboBox RobustMethodControl => this.FindControl<ComboBox>("RobustMethodComboBox")!;
    private LeastSquaresResult? _lastResult;

    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        LogService.OnLog += ShowLog;
        Closed += (_, _) => LogService.OnLog -= ShowLog;
        LogService.AddLog(Localization.Get("Log_AppStarted"));
        UpdateDataStatus();
    }

    private async void OpenDataInput_Click(object? sender, RoutedEventArgs e) =>
        await OpenDataInputAsync(0);

    private async void OpenFileInput_Click(object? sender, RoutedEventArgs e) =>
        await OpenDataInputAsync(0);

    private async void OpenManualInput_Click(object? sender, RoutedEventArgs e) =>
        await OpenDataInputAsync(1);

    private async Task OpenDataInputAsync(int selectedTab)
    {
        DataInputWindow window = new(selectedTab);
        bool saved = await window.ShowDialog<bool>(this);
        if (saved)
        {
            _lastResult = null;
            UpdateDataStatus();
        }
    }

    private void LanguageChinese_Click(object? sender, RoutedEventArgs e) =>
        SwitchLanguage("zh-CN");

    private void LanguageEnglish_Click(object? sender, RoutedEventArgs e) =>
        SwitchLanguage("en");

    private void SwitchLanguage(string cultureName)
    {
        Localization.SetLanguage(cultureName);
        UpdateDataStatus();
    }

    private async void CheckData_Click(object? sender, RoutedEventArgs e)
    {
        DataCheckResult result = DataCheck.Check(
            DataStore.KnownPoints,
            DataStore.Observations,
            BuildAdjustmentOptions());
        LogService.AddLog(result.ToLogText());

        string message = result.IsValid
            ? Localization.Get("DataCheck_PassedDialog")
            : Localization.Get("DataCheck_FailedDialog");
        await DialogWindow.ShowMessageAsync(
            this,
            Localization.Get("Action_CheckData"),
            message);
    }

    private async void RunAdjustment_Click(object? sender, RoutedEventArgs e) =>
        await RunAdjustmentAsync();

    private async Task<bool> RunAdjustmentAsync()
    {
        try
        {
            if (!DataStore.HasData)
            {
                await DialogWindow.ShowMessageAsync(
                    this,
                    Localization.Get("Action_RunAdjustment"),
                    Localization.Get("MainWindow_NoDataPrompt"));
                return false;
            }

            _lastResult = LeastSquaresAdjustmentService.Adjust(
                DataStore.KnownPoints,
                DataStore.Observations,
                BuildAdjustmentOptions());

            foreach ((string pointName, double elevation) in _lastResult.UnknownElevations)
            {
                double error = _lastResult.UnknownElevationErrors[pointName];
                LogService.AddLog(Localization.Format(
                    "Log_PointAdjusted",
                    pointName,
                    elevation,
                    FormatValue(error, 4)));
            }

            foreach (ObservationAdjustmentResult item in _lastResult.ObservationResults)
            {
                LogService.AddLog(Localization.Format(
                    "Log_ObservationAdjusted",
                    item.Index,
                    item.FromPoint,
                    item.ToPoint,
                    item.Residual,
                    item.AdjustedHeightDiff,
                    FormatValue(item.AdjustedHeightDiffError, 6),
                    FormatValue(item.StandardizedResidual, 3)));
            }

            await DialogWindow.ShowMessageAsync(
                this,
                Localization.Get("Action_RunAdjustment"),
                Localization.Get("Dialog_AdjustmentCompleted"));
            return true;
        }
        catch (Exception exception)
        {
            LogService.AddLog(Localization.Format("Log_AdjustmentFailed", exception.Message));
            await DialogWindow.ShowMessageAsync(
                this,
                Localization.Get("Dialog_AdjustmentFailedTitle"),
                exception.Message);
            return false;
        }
    }

    private async void ShowResult_Click(object? sender, RoutedEventArgs e)
    {
        LeastSquaresResult? result = await GetResultOrRunAdjustmentAsync();
        if (result is not null)
        {
            await new ResultWindow(result).ShowDialog(this);
        }
    }

    private async Task<LeastSquaresResult?> GetResultOrRunAdjustmentAsync()
    {
        if (_lastResult is not null)
        {
            return _lastResult;
        }

        bool shouldRun = await DialogWindow.ConfirmAsync(
            this,
            Localization.Get("ResultWindow_Title"),
            Localization.Get("Dialog_NoResultMessage"));

        return shouldRun && await RunAdjustmentAsync() ? _lastResult : null;
    }

    private async void ExportReport_Click(object? sender, RoutedEventArgs e)
    {
        LeastSquaresResult? result = await GetResultOrRunAdjustmentAsync();
        if (result is null)
        {
            return;
        }

        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions
            {
                Title = Localization.Get("Dialog_ExportFolderTitle"),
                AllowMultiple = false
            });

        string? outputFolder = folders.FirstOrDefault()?.Path.LocalPath;
        if (string.IsNullOrWhiteSpace(outputFolder))
        {
            return;
        }

        try
        {
            string heightPath = Path.Combine(outputFolder, "height.txt");
            string surveyPath = Path.Combine(outputFolder, "survey.txt");
            string reportPath = Path.Combine(outputFolder, "report.txt");

            await File.WriteAllTextAsync(heightPath, Report.BuildHeightText(result), Encoding.UTF8);
            await File.WriteAllTextAsync(surveyPath, Report.BuildSurveyText(result), Encoding.UTF8);
            await File.WriteAllTextAsync(
                reportPath,
                Report.BuildReportText(DataStore.KnownPoints, DataStore.Observations, result),
                Encoding.UTF8);

            LogService.AddLog(Localization.Format("Log_HeightFileExported", heightPath));
            LogService.AddLog(Localization.Format("Log_SurveyFileExported", surveyPath));
            LogService.AddLog(Localization.Format("Log_ReportFileExported", reportPath));

            bool shouldOpen = await DialogWindow.ConfirmAsync(
                this,
                Localization.Get("Action_ExportReport"),
                Localization.Get("Dialog_ExportCompletedMessage"));
            if (shouldOpen)
            {
                PlatformLauncher.OpenFolder(outputFolder);
            }
        }
        catch (Exception exception)
        {
            LogService.AddLog(Localization.Format("Log_ExportFailed", exception.Message));
            await DialogWindow.ShowMessageAsync(
                this,
                Localization.Get("Dialog_ExportFailedTitle"),
                exception.Message);
        }
    }

    private async void ClearData_Click(object? sender, RoutedEventArgs e)
    {
        bool confirmed = await DialogWindow.ConfirmAsync(
            this,
            Localization.Get("Dialog_ClearDataTitle"),
            Localization.Get("Dialog_ClearDataMessage"));
        if (!confirmed)
        {
            LogService.AddLog(Localization.Get("Log_ClearDataCancelled"));
            return;
        }

        DataStore.Clear();
        _lastResult = null;
        UpdateDataStatus();
    }

    private async void About_Click(object? sender, RoutedEventArgs e) =>
        await DialogWindow.ShowMessageAsync(
            this,
            Localization.Get("Menu_About"),
            Localization.Get("Dialog_AboutMessage"));

    private void ClearLog_Click(object? sender, RoutedEventArgs e) => LogControl.Text = string.Empty;

    private void ShowLog(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            LogControl.Text = string.IsNullOrEmpty(LogControl.Text)
                ? message
                : LogControl.Text + Environment.NewLine + message;
            LogControl.CaretIndex = LogControl.Text?.Length ?? 0;
        });
    }

    private void UpdateDataStatus()
    {
        DataStatusControl.Text = DataStore.HasData
            ? Localization.Format(
                "MainWindow_StatusData",
                DataStore.LocalizedDataSource,
                DataStore.KnownPoints.Count,
                DataStore.Observations.Count)
            : Localization.Get("MainWindow_StatusNoData");
    }

    private AdjustmentOptions BuildAdjustmentOptions() =>
        new()
        {
            WeightModel = WeightModelControl.SelectedIndex switch
            {
                1 => WeightModel.StationCount,
                2 => WeightModel.UnitWeight,
                3 => WeightModel.CustomWeight,
                _ => WeightModel.Distance
            },
            RobustWeighting = RobustMethodControl.SelectedIndex switch
            {
                1 => RobustWeightingMethod.Huber,
                2 => RobustWeightingMethod.TukeyBiweight,
                _ => RobustWeightingMethod.None
            }
        };

    private static string FormatValue(double value, int digits) =>
        double.IsFinite(value)
            ? value.ToString($"F{digits}")
            : Localization.Get("Common_NotAvailable");
}
