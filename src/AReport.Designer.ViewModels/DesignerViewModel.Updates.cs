using System.Globalization;
using System.Windows.Input;
using AReport.Designer.Mvvm;
using AReport.Designer.Services;

namespace AReport.Designer;

// "A newer designer is available": found once at start-up, offered to the person, never downloaded without a click.
public sealed partial class DesignerViewModel
{
    private IUpdateChecker? _updateChecker;
    private Version _currentVersion = new(0, 0, 0);
    private UpdateInfo? _availableUpdate;
    private bool _updateHidden;

    public ICommand DownloadUpdateCommand { get; private set; } = null!;
    public ICommand ViewReleaseNotesCommand { get; private set; } = null!;
    public ICommand RemindLaterCommand { get; private set; } = null!;
    public ICommand SkipUpdateCommand { get; private set; } = null!;
    public ICommand CheckForUpdatesCommand { get; private set; } = null!;

    private void InitializeUpdateCommands()
    {
        DownloadUpdateCommand = new RelayCommand(DownloadUpdate);
        ViewReleaseNotesCommand = new RelayCommand(ViewReleaseNotes);
        RemindLaterCommand = new RelayCommand(RemindLater);
        SkipUpdateCommand = new RelayCommand(SkipUpdate);
        CheckForUpdatesCommand = new RelayCommand(() => _ = CheckForUpdatesAsync(manual: true));
    }

    /// <summary>Gives the view-model the service that asks GitHub, and the version that is running.</summary>
    public void UseUpdateChecker(IUpdateChecker checker, Version current)
    {
        _updateChecker = checker;
        _currentVersion = current;
        OnPropertyChanged(nameof(VersionLabel));
    }

    public string VersionLabel => $"Version {AppVersion.Format(_currentVersion)}";

    /// <summary>The Help guide has a check box for this. Off means no request is ever made at start-up.</summary>
    public bool CheckForUpdatesOnStartup
    {
        get => _settings.Current.CheckForUpdates;
        set
        {
            if (_settings.Current.CheckForUpdates == value) return;
            _settings.Current.CheckForUpdates = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    public UpdateInfo? AvailableUpdate => _availableUpdate;

    /// <summary>True while the update banner should be on screen.</summary>
    public bool IsUpdateAvailable => _availableUpdate is not null && !_updateHidden;

    public string UpdateTitle => _availableUpdate is null ? "" : $"Version {AppVersion.Format(_availableUpdate.Version)} of A-Report Designer is available";

    public string UpdateDetail
    {
        get
        {
            if (_availableUpdate is null) return "";
            var text = $"You are using {AppVersion.Format(_currentVersion)}.";
            if (_availableUpdate.PublishedAt is { } when) text += $" Released {when.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}.";
            return text;
        }
    }

    public string UpdateDownloadLabel => _availableUpdate is { HasInstaller: false } ? "Open download page" : "Download";

    /// <summary>Runs at start-up. Silent when updates are switched off, when offline, or when there is nothing new.</summary>
    public Task StartupUpdateCheckAsync(CancellationToken cancellationToken = default) =>
        CheckForUpdatesOnStartup ? CheckForUpdatesAsync(manual: false, cancellationToken) : Task.CompletedTask;

    /// <summary>
    /// Asks for the latest release. A manual check (Help button) always answers in the status bar and ignores a skipped
    /// version; the start-up check says nothing unless there is something new that was not skipped.
    /// </summary>
    public async Task CheckForUpdatesAsync(bool manual, CancellationToken cancellationToken = default)
    {
        if (_updateChecker is null) return;

        UpdateCheckResult result;
        try
        {
            result = await _updateChecker.CheckAsync(_currentVersion, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result = new UpdateCheckResult(UpdateCheckStatus.Failed);
        }

        switch (result)
        {
            case { Status: UpdateCheckStatus.UpdateAvailable, Update: { } update }:
                if (!manual && _settings.Current.SkippedUpdateVersion == AppVersion.Format(update.Version)) return;
                _availableUpdate = update;
                _updateHidden = false;
                if (manual) Status = $"Version {AppVersion.Format(update.Version)} is available.";
                break;
            case { Status: UpdateCheckStatus.UpToDate }:
                if (manual) Status = $"You have the latest version ({AppVersion.Format(_currentVersion)}).";
                return;
            default:
                if (manual) Status = "Could not check for updates. Check your internet connection and try again.";
                return;
        }

        RaiseUpdate();
    }

    private void DownloadUpdate()
    {
        if (_availableUpdate is null) return;
        try
        {
            _shell.OpenExternally(_availableUpdate.DownloadUrl);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            _shell.ShowError("Download", $"The download page could not be opened: {ex.Message}\nOpen {_availableUpdate.PageUrl} in your browser instead.");
            return;
        }

        Status = _availableUpdate.HasInstaller
            ? "The installer is downloading in your browser. Close the designer and run it when it finishes."
            : "The release page is open in your browser.";
        _updateHidden = true;
        RaiseUpdate();
    }

    private void ViewReleaseNotes()
    {
        if (_availableUpdate is null) return;
        try
        {
            _shell.OpenExternally(_availableUpdate.PageUrl);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            _shell.ShowError("Release notes", $"The release page could not be opened: {ex.Message}");
        }
    }

    private void RemindLater()
    {
        _updateHidden = true;
        RaiseUpdate();
    }

    private void SkipUpdate()
    {
        if (_availableUpdate is null) return;
        _settings.Current.SkippedUpdateVersion = AppVersion.Format(_availableUpdate.Version);
        _settings.Save();
        Status = $"Version {_settings.Current.SkippedUpdateVersion} skipped. You will hear about newer versions.";
        _updateHidden = true;
        RaiseUpdate();
    }

    private void RaiseUpdate()
    {
        OnPropertyChanged(nameof(AvailableUpdate));
        OnPropertyChanged(nameof(IsUpdateAvailable));
        OnPropertyChanged(nameof(UpdateTitle));
        OnPropertyChanged(nameof(UpdateDetail));
        OnPropertyChanged(nameof(UpdateDownloadLabel));
    }
}
