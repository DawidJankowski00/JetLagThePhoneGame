using Android.App;
using Android.Content;
using Android.Content.PM;
using TransitGames.App.Notifications;
using TransitGames.UI.Resources;
using AndroidUri = Android.Net.Uri;
using Application = Android.App.Application;

namespace TransitGames.App.Updates;

/// <summary>
/// Installs an update with the package installer of the system. From Android 12 an app may replace itself without a
/// question; earlier versions show the usual dialog. The system refuses packages signed with another key.
/// </summary>
public sealed class AndroidUpdateInstaller : IUpdateInstaller
{
    private static Context Context => Application.Context;

    public bool IsSupported => true;

    public bool IsAllowed => Context.PackageManager!.CanRequestPackageInstalls();

    public void OpenPermissionSettings() => Context.StartActivity(
        new Intent(Android.Provider.Settings.ActionManageUnknownAppSources, AndroidUri.Parse("package:" + Context.PackageName)).AddFlags(ActivityFlags.NewTask));

    public async Task<string?> InstallAsync(string packagePath)
    {
        var installer = Context.PackageManager!.PackageInstaller;
        using var parameters = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        parameters.SetAppPackageName(Context.PackageName);
        parameters.SetSize(new FileInfo(packagePath).Length);
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            parameters.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);
        }

        var id = installer.CreateSession(parameters);
        using var session = installer.OpenSession(id);
        try
        {
            await using (var package = File.OpenRead(packagePath))
            await using (var target = session.OpenWrite("update", 0, package.Length))
            {
                await package.CopyToAsync(target);
                session.Fsync(target);
            }

            var result = InstallResultReceiver.Expect(id);
            var flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            var callback = PendingIntent.GetBroadcast(Context, id, new Intent(Context, typeof(InstallResultReceiver)), flags)!;
            session.Commit(callback.IntentSender);
            return await result;
        }
        catch
        {
            session.Abandon();
            throw;
        }
    }
}

/// <summary>Receives what became of an installation: a question for the user, or the final result.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class InstallResultReceiver : BroadcastReceiver
{
    private static (int Id, TaskCompletionSource<string?> Result)? s_expected;

    internal static Task<string?> Expect(int sessionId)
    {
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        s_expected = (sessionId, result);
        return result.Task;
    }

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent is null || context is null || s_expected is not { } expected || intent.GetIntExtra(PackageInstaller.ExtraSessionId, -1) != expected.Id)
        {
            return;
        }

        var status = (PackageInstallStatus)intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        switch (status)
        {
            case PackageInstallStatus.PendingUserAction:
                if (Question(intent) is { } question)
                {
                    context.StartActivity(question.AddFlags(ActivityFlags.NewTask));
                }

                break;
            case PackageInstallStatus.Success or PackageInstallStatus.FailureAborted:
                expected.Result.TrySetResult(null);
                break;
            default:
                expected.Result.TrySetResult(intent.GetStringExtra(PackageInstaller.ExtraStatusMessage) ?? status.ToString());
                break;
        }
    }

    private static Intent? Question(Intent intent) => OperatingSystem.IsAndroidVersionAtLeast(33)
        ? intent.GetParcelableExtra(Intent.ExtraIntent, Java.Lang.Class.FromType(typeof(Intent))) as Intent
#pragma warning disable CA1422 // the only way before Android 13
        : intent.GetParcelableExtra(Intent.ExtraIntent) as Intent;
#pragma warning restore CA1422
}

/// <summary>After an update the system leaves the app closed: a notification opens the new version.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
[IntentFilter([Intent.ActionMyPackageReplaced])]
public sealed class UpdatedReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is not null && intent?.Action == Intent.ActionMyPackageReplaced)
        {
            AndroidNotificationScheduler.Post(context, "app.updated", string.Format(UiStrings.UpdateDoneFormat, AppInfo.VersionString), UiStrings.UpdateDoneBody);
        }
    }
}
