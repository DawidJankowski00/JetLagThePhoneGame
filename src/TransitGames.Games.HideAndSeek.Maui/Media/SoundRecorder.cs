using Plugin.Maui.Audio;
using TransitGames.UI.Services;

namespace TransitGames.Games.HideAndSeek.Maui.Media;

/// <summary>Records and plays the sound of a station. WAV, because both platforms can write and read it.</summary>
public sealed class SoundRecorder(IAudioManager audio)
{
    /// <summary>30 seconds of 16-bit mono at this rate stay below the size limit of the server.</summary>
    private static readonly AudioRecorderOptions Options = new()
    {
        SampleRate = 16_000,
        Channels = ChannelType.Mono,
        BitDepth = BitDepth.Pcm16bit,
        Encoding = Plugin.Maui.Audio.Encoding.Wav,
    };

    private IAudioRecorder? _recorder;
    private IAudioPlayer? _player;

    public static TimeSpan Length { get; } = TimeSpan.FromSeconds(30);

    public bool IsRecording => _recorder?.IsRecording == true;

    /// <summary>False when the microphone is not allowed or missing.</summary>
    public async Task<bool> StartAsync()
    {
        if (await PermissionRequests.EnsureAsync<Permissions.Microphone>() != PermissionStatus.Granted)
        {
            return false;
        }

        StopPlaying();
        _recorder = audio.CreateRecorder(Options);
        if (!_recorder.CanRecordAudio)
        {
            return false;
        }

        await _recorder.StartAsync(Options);
        return true;
    }

    public async Task<byte[]?> StopAsync()
    {
        if (_recorder is not { IsRecording: true } recorder)
        {
            return null;
        }

        var source = await recorder.StopAsync();
        _recorder = null;
        await using var stream = source.GetAudioStream();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    public void Play(byte[] sound)
    {
        StopPlaying();
        _player = audio.CreatePlayer(new MemoryStream(sound));
        _player.Play();
    }

    public void StopPlaying()
    {
        _player?.Stop();
        _player?.Dispose();
        _player = null;
    }
}
