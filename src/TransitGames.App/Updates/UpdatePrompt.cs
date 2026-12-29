using Microsoft.Extensions.Logging;
using TransitGames.Core.Sessions;
using TransitGames.Core.Updates;
using TransitGames.UI.Resources;
using TransitGames.UI.Services;

namespace TransitGames.App.Updates;

/// <summary>The questions around an update: offering it, the permission to install, and what went wrong.</summary>
public sealed class UpdatePrompt(
    UpdateService updates, IUpdateInstaller installer, GameSessionManager sessions, IDialogService dialogs, IPreferences preferences, ILogger<UpdatePrompt> logger)
{
    private const string OfferedKey = "update.offered";
    private bool _isAsking;

    /// <summary>Asks by itself, but only once per version; later the button on the start screen remains.</summary>
    public async Task OfferOnceAsync()
    {
        if (updates.Available is { } release && preferences.Get(OfferedKey, string.Empty) != release.Version.ToString())
        {
            preferences.Set(OfferedKey, release.Version.ToString());
            await AskAndInstallAsync();
        }
    }

    public async Task CheckNowAsync()
    {
        try
        {
            await updates.CheckAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException)
        {
            logger.LogInformation(ex, "Looking for an update failed");
            await dialogs.AlertAsync(UiStrings.SettingsUpdates, UiStrings.UpdateCheckFailed);
            return;
        }

        if (updates.HasUpdate)
        {
            await AskAndInstallAsync();
        }
        else
        {
            await dialogs.AlertAsync(UiStrings.SettingsUpdates, UiStrings.UpdateNone);
        }
    }

    public async Task AskAndInstallAsync()
    {
        if (_isAsking || updates.Available is not { } release)
        {
            return;
        }

        _isAsking = true;
        try
        {
            if (!await dialogs.ConfirmAsync(string.Format(UiStrings.UpdateAvailableFormat, release.Version), Describe(release), UiStrings.UpdateInstall, UiStrings.UpdateLater))
            {
                return;
            }

            if (!installer.IsAllowed)
            {
                if (await dialogs.ConfirmAsync(UiStrings.SettingsUpdates, UiStrings.UpdatePermission, UiStrings.UpdateOpenSettings, UiStrings.UpdateLater))
                {
                    installer.OpenPermissionSettings(); // back in the app, the button on the start screen goes on
                }

                return;
            }

            if (await updates.InstallAsync(release) is { } problem)
            {
                await dialogs.AlertAsync(UiStrings.SettingsUpdates, string.Format(UiStrings.UpdateInstallFailedFormat, problem));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
        {
            logger.LogWarning(ex, "The update could not be downloaded");
            await dialogs.AlertAsync(UiStrings.SettingsUpdates, UiStrings.UpdateDownloadFailed);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The update could not be installed");
            await dialogs.AlertAsync(UiStrings.SettingsUpdates, string.Format(UiStrings.UpdateInstallFailedFormat, ex.Message));
        }
        finally
        {
            _isAsking = false;
        }
    }

    private string Describe(AppRelease release)
    {
        const double Megabyte = 1024 * 1024;
        var parts = new List<string>();
        if (release.Notes.Length > 0)
        {
            parts.Add(release.Notes);
        }

        if (sessions.Current is { Status: not SessionStatus.Finished })
        {
            parts.Add(UiStrings.UpdateDuringGame);
        }

        parts.Add(updates.IsDownloaded(release) ? UiStrings.UpdateWillClose : string.Format(UiStrings.UpdateSizeFormat, release.Size / Megabyte) + " " + UiStrings.UpdateWillClose);
        return string.Join("\n\n", parts);
    }
}
