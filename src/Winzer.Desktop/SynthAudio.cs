using System.IO;
using System.Media;
using Winzer.Presentation;

namespace Winzer.Desktop;

/// <summary>
/// Kurze Klänge ohne Audiodateien: Jeder Klang ist eine Folge von Tönen, die einmal als WAV im Speicher
/// erzeugt und dann abgespielt wird – wie die Web-Audio-Klänge des Originals.
/// </summary>
public sealed class SynthAudio : IAudio
{
    const int SampleRate = 22_050;

    readonly Dictionary<Sound, SoundPlayer> players = [];

    public bool Muted { get; set; }

    public void Play(Sound sound)
    {
        if (Muted) return;
        try
        {
            if (!players.TryGetValue(sound, out var player))
            {
                player = new SoundPlayer(new MemoryStream(Render(Scores.All[sound])));
                player.Load();
                players[sound] = player;
            }
            player.Play();
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or TimeoutException)
        {
            // Kein Audiogerät: Das Spiel bleibt stumm
        }
    }

    static byte[] Render(Note[] notes)
    {
        var samples = new List<short>();
        foreach (var note in notes)
        {
            var count = (int)(note.Seconds * SampleRate);
            for (var i = 0; i < count; i++)
            {
                // Weicher Ein- und Ausklang gegen Knacken
                var envelope = Math.Min(1, Math.Min(i / 200.0, (count - i) / (count * 0.6)));
                samples.Add((short)(Math.Sin(2 * Math.PI * note.Frequency * i / SampleRate) * note.Volume * envelope * short.MaxValue));
            }
        }
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var dataSize = samples.Count * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // Mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataSize);
        foreach (var sample in samples) writer.Write(sample);
        writer.Flush();
        return stream.ToArray();
    }
}
