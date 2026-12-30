using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using TransitGames.Core.Updates;
using TransitGames.UI.Resources;

namespace TransitGames.App.Updates;

/// <summary>
/// Keeps the app up to date from the releases of the project: looks for a new version when the app is opened,
/// downloads it in advance over Wi-Fi, and installs it when the user agrees (see <see cref="UpdatePrompt"/>).
/// </summary>
public sealed partial class UpdateService : ObservableObject
{
    private const string AutomaticKey = "update.automatic";
    private const string LastCheckKey = "update.lastCheck";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(3);

    private readonly UpdateFeed _feed;
    private readonly IUpdateInstaller _installer;
    private readonly IPreferences _preferences;
    private readonly IConnectivity _connectivity;
    private readonly ILogger<UpdateService> _logger;
    private readonly SemaphoreSlim _downloadLock = new(1, 1);
    private readonly Version _installed;
    private readonly string _installedText;

    public UpdateService(
        UpdateFeed feed, IUpdateInstaller installer, IPreferences preferences, IConnectivity connectivity, IAppInfo app, ILogger<UpdateService> logger)
    {
        _feed = feed;
        _installer = installer;
        _preferences = preferences;
        _connectivity = connectivity;
        _logger = logger;
        _installed = app.Version;
        _installedText = app.VersionString;
    }

    private static string Folder => Path.Combine(FileSystem.CacheDirectory, "updates");

    public bool IsSupported => _installer.IsSupported;

    public bool IsAutomatic
    {
        get => _preferences.Get(AutomaticKey, true);
        set => _preferences.Set(AutomaticKey, value);
    }

    public string InstalledText => string.Format(UiStrings.UpdateInstalledFormat, _installedText);

    /// <summary>The new version, when there is one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate), nameof(BannerText))]
    public partial AppRelease? Available { get; private set; }

    /// <summary>Of a running download, from 0 to 1.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BannerText))]
    public partial double? Progress { get; private set; }

    /// <summary>The system is replacing the app, which takes a while on slow phones.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BannerText))]
    public partial bool IsInstalling { get; private set; }

    public bool HasUpdate => Available is not null;

    public string? BannerText => Available is not { } release ? null
        : IsInstalling ? string.Format(UiStrings.UpdateInstallingFormat, release.Version)
        : Progress is { } progress ? string.Format(UiStrings.UpdateDownloadingFormat, release.Version, progress)
        : string.Format(UiStrings.UpdateAvailableFormat, release.Version);

    public static UpdateFeed CreateFeed()
    {
        var url = typeof(UpdateService).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "UpdateFeed").Value!;
        return new UpdateFeed(new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, new Uri(url));
    }

    /// <summary>Quietly, and not more often than every few hours; without internet it just tries again next time.</summary>
    public async Task CheckAutomaticallyAsync()
    {
        var sinceLast = DateTime.UtcNow - _preferences.Get(LastCheckKey, DateTime.MinValue);
        if (!IsSupported || !IsAutomatic || Available is null && sinceLast < CheckInterval && sinceLast >= TimeSpan.Zero)
        {
            return;
        }

        try
        {
            if (Available is null)
            {
                await CheckAsync();
            }

            if (Available is { } release && _connectivity.ConnectionProfiles.Any(p => p is ConnectionProfile.WiFi or ConnectionProfile.Ethernet))
            {
                _ = DownloadQuietlyAsync(release);
            }
        }
        catch (Exception ex)
        {
            _logger.LogInformation(ex, "Looking for an update failed");
        }
    }

    /// <exception cref="HttpRequestException">No connection.</exception>
    public async Task CheckAsync()
    {
        Available = await _feed.FindNewerAsync(_installed);
        if (Available is null)
        {
            // Remembered only when there is nothing new: otherwise the next start would not offer the update.
            _preferences.Set(LastCheckKey, DateTime.UtcNow);
            DeleteDownloads(except: null);
        }
    }

    public bool IsDownloaded(AppRelease release) => File.Exists(PathOf(release));

    /// <summary>Downloads the update when needed and hands it to the system, which closes the app to replace it.</summary>
    /// <returns>What the system objected to, or null.</returns>
    /// <exception cref="HttpRequestException">The download failed.</exception>
    /// <exception cref="InvalidDataException">The download is damaged.</exception>
    public async Task<string?> InstallAsync(AppRelease release)
    {
        await DownloadAsync(release);
        IsInstalling = true;
        try
        {
            return await _installer.InstallAsync(PathOf(release));
        }
        finally
        {
            IsInstalling = false;
        }
    }

    private static string PathOf(AppRelease release) => Path.Combine(Folder, $"{release.Version}.apk");

    private async Task DownloadAsync(AppRelease release)
    {
        await _downloadLock.WaitAsync();
        try
        {
            if (IsDownloaded(release))
            {
                return;
            }

            Directory.CreateDirectory(Folder);
            DeleteDownloads(except: PathOf(release));
            Progress = 0;
            await _feed.DownloadAsync(release, PathOf(release), new Progress<double>(p => Progress = Progress is null ? null : p));
        }
        finally
        {
            Progress = null;
            _downloadLock.Release();
        }
    }

    private async Task DownloadQuietlyAsync(AppRelease release)
    {
        try
        {
            await DownloadAsync(release);
        }
        catch (Exception ex)
        {
            _logger.LogInformation(ex, "Downloading the update in advance failed"); // again when the user installs it
        }
    }

    private void DeleteDownloads(string? except)
    {
        try
        {
            foreach (var file in Directory.Exists(Folder) ? Directory.GetFiles(Folder) : [])
            {
                if (file != except)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogInformation(ex, "Old updates stay in the cache");
        }
    }
}
