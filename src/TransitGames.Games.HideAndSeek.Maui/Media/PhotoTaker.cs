using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics.Platform;
using TransitGames.Core.Sync;

namespace TransitGames.Games.HideAndSeek.Maui.Media;

/// <summary>
/// Takes a photo for an answer: small enough for the server, upright, and without any metadata — the camera writes
/// its GPS position into the file, which would give the hiding place away.
/// </summary>
public sealed class PhotoTaker(IMediaPicker picker, ILogger<PhotoTaker> logger)
{
    private const int MaxSide = 1600;

    /// <summary>Null when the user cancelled.</summary>
    /// <exception cref="PermissionException">The camera is not allowed.</exception>
    public async Task<byte[]?> TakeAsync()
    {
        var options = new MediaPickerOptions { MaximumWidth = MaxSide, MaximumHeight = MaxSide, CompressionQuality = 80, RotateImage = true, PreserveMetaData = false };
        var file = picker.IsCaptureSupported
            ? await picker.CapturePhotoAsync(options)
            : (await picker.PickPhotosAsync(options)).FirstOrDefault();
        if (file is null)
        {
            return null;
        }

        byte[] data;
        await using (var stream = await file.OpenReadAsync())
        {
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            data = copy.ToArray();
        }

        Forget(file.FullPath);
        return await Task.Run(() => JpegMetadata.Strip(Shrink(data)));
    }

    /// <summary>Encodes again only what is not a small JPEG yet (some cameras ignore the options).</summary>
    private static byte[] Shrink(byte[] data)
    {
        if (JpegMetadata.IsJpeg(data) && data.Length <= OnlineMedia.MaxBytes / 2)
        {
            return data;
        }

        using var stream = new MemoryStream(data);
        using var image = PlatformImage.FromStream(stream);
        using var small = image.Downsize(MaxSide, disposeOriginal: false);
        return small.AsBytes(ImageFormat.Jpeg, 0.75f);
    }

    /// <summary>The original still has the position; it lies in our cache, not in the gallery.</summary>
    private void Forget(string path)
    {
        try
        {
            if (path.StartsWith(FileSystem.CacheDirectory, StringComparison.Ordinal))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogInformation(ex, "The original photo stays in the cache");
        }
    }
}
