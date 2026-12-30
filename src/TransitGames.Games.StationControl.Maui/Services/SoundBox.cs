using Microsoft.Extensions.Logging;
using Plugin.Maui.Audio;

namespace TransitGames.Games.StationControl.Maui.Services;

public enum GameSound
{
    /// <summary>A chip drops into the validator.</summary>
    Tick,
    Taken,
    Success,
    Failure,
}

/// <summary>Short sounds made of plain tones, computed here so that no recording is needed. Can be switched off.</summary>
public sealed class SoundBox(IPreferences preferences, ILogger<SoundBox> logger)
{
    private const string EnabledKey = "stationcontrol.sounds";
    private const int Rate = 22050;

    private readonly Dictionary<GameSound, IAudioPlayer> _players = [];

    public bool IsEnabled
    {
        get => preferences.Get(EnabledKey, true);
        set => preferences.Set(EnabledKey, value);
    }

    public void Play(GameSound sound)
    {
        try
        {
            if (sound is GameSound.Tick or GameSound.Taken)
            {
                HapticFeedback.Default.Perform(HapticFeedbackType.Click);
            }
            else
            {
                HapticFeedback.Default.Perform(HapticFeedbackType.LongPress);
            }

            if (!IsEnabled)
            {
                return;
            }

            if (!_players.TryGetValue(sound, out var player))
            {
                _players[sound] = player = AudioManager.Current.CreatePlayer(new MemoryStream(Wave(NotesOf(sound))));
                player.Volume = 0.5;
            }

            player.Stop();
            player.Play();
        }
        catch (Exception ex)
        {
            logger.LogInformation(ex, "No sound");
        }
    }

    /// <summary>Frequency (Hz) and length (ms) of the tones.</summary>
    private static (double Hertz, int Milliseconds)[] NotesOf(GameSound sound) => sound switch
    {
        GameSound.Tick => [(1250, 45)],
        GameSound.Taken => [(520, 80), (780, 120)],
        GameSound.Success => [(523, 110), (659, 110), (784, 220)],
        _ => [(330, 160), (247, 260)],
    };

    private static byte[] Wave((double Hertz, int Milliseconds)[] notes)
    {
        var samples = notes.SelectMany(n =>
        {
            var length = Rate * n.Milliseconds / 1000;
            return Enumerable.Range(0, length).Select(i =>
            {
                var fade = Math.Min(1, Math.Min(i / 120.0, (length - i) / (length * 0.6)));
                return (short)(Math.Sin(2 * Math.PI * n.Hertz * i / Rate) * fade * 11000);
            });
        }).ToArray();

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + samples.Length * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples.Length * 2);
        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
