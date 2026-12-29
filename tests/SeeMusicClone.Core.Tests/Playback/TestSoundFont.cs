using System.Text;
using MeltySynth;

namespace SeeMusicClone.Core.Tests.Playback;

/// <summary>Builds a minimal .sf2 in memory: one preset playing a looped full-scale square wave.</summary>
internal static class TestSoundFont
{
    private const int Period = 100;
    private const int SampleLength = Period * 20;

    public static SoundFont Create() => new(new MemoryStream(Build()));

    /// <summary>Writes the test SoundFont to disk, for code that takes a .sf2 path.</summary>
    public static string WriteTo(string path)
    {
        File.WriteAllBytes(path, Build());
        return path;
    }

    private static byte[] Build()
    {
        var info = List("INFO",
            Chunk("ifil", w => { w.Write((short)2); w.Write((short)1); }),
            Chunk("isng", w => w.Write(Name("EMU8000", 8))),
            Chunk("INAM", w => w.Write(Name("Test", 8))));

        var samples = List("sdta", Chunk("smpl", w =>
        {
            for (int i = 0; i < SampleLength; i++)
                w.Write((short)(i % Period < Period / 2 ? 30000 : -30000));
            for (int i = 0; i < 46; i++)
                w.Write((short)0);
        }));

        var presets = List("pdta",
            Chunk("phdr", w => { Preset(w, "Piano", 0); Preset(w, "EOP", 1); }),
            Chunk("pbag", w => { Pair(w, 0, 0); Pair(w, 1, 0); }),
            Chunk("pmod", w => w.Write(new byte[10])),
            Chunk("pgen", w => { Pair(w, 41, 0); Pair(w, 0, 0); }),
            Chunk("inst", w =>
            {
                w.Write(Name("Piano", 20)); w.Write((short)0);
                w.Write(Name("EOI", 20)); w.Write((short)1);
            }),
            Chunk("ibag", w => { Pair(w, 0, 0); Pair(w, 2, 0); }),
            Chunk("imod", w => w.Write(new byte[10])),
            Chunk("igen", w => { Pair(w, 54, 1); Pair(w, 53, 0); Pair(w, 0, 0); }),
            Chunk("shdr", w =>
            {
                Sample(w, "Square", SampleLength, Period, SampleLength - Period, 48000, 60, 1);
                Sample(w, "EOS", 0, 0, 0, 0, 0, 0);
            }));

        return Chunk("RIFF", w =>
        {
            w.Write(Encoding.ASCII.GetBytes("sfbk"));
            w.Write(info);
            w.Write(samples);
            w.Write(presets);
        });
    }

    private static void Preset(BinaryWriter w, string name, short bag)
    {
        w.Write(Name(name, 20));
        w.Write((short)0); // program
        w.Write((short)0); // bank
        w.Write(bag);
        w.Write(new byte[12]);
    }

    private static void Sample(BinaryWriter w, string name, int end, int loopStart, int loopEnd, int rate, byte key, short type)
    {
        w.Write(Name(name, 20));
        w.Write(0);
        w.Write(end);
        w.Write(loopStart);
        w.Write(loopEnd);
        w.Write(rate);
        w.Write(key);
        w.Write((byte)0);
        w.Write((short)0);
        w.Write(type);
    }

    private static void Pair(BinaryWriter w, short first, short second)
    {
        w.Write(first);
        w.Write(second);
    }

    private static byte[] Name(string text, int length) => Encoding.ASCII.GetBytes(text.PadRight(length, '\0'));

    private static byte[] List(string type, params byte[][] chunks) => Chunk("LIST", w =>
    {
        w.Write(Encoding.ASCII.GetBytes(type));
        foreach (var chunk in chunks) w.Write(chunk);
    });

    private static byte[] Chunk(string id, Action<BinaryWriter> writeBody)
    {
        using var body = new MemoryStream();
        using (var w = new BinaryWriter(body, Encoding.ASCII, leaveOpen: true)) writeBody(w);
        return [.. Encoding.ASCII.GetBytes(id), .. BitConverter.GetBytes((int)body.Length), .. body.ToArray()];
    }
}
