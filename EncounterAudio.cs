using System;
using System.IO;

namespace Orphans;

internal static class EncounterAudio
{
    // PCM16 little-endian WAV. Limit the allocation before decoding an optional local file.
    internal static (float[] samples,int hz) Read(Stream stream)
    {
        using var r = new BinaryReader(stream,System.Text.Encoding.ASCII,true);
        if (stream.Length is < 44 or > 4_000_000 || r.ReadUInt32()!=0x46464952 ||
            r.ReadUInt32()!=stream.Length-8 || r.ReadUInt32()!=0x45564157) throw new InvalidDataException();
        int hz=0, channels=0;
        while (stream.Position+8<=stream.Length)
        {
            uint id=r.ReadUInt32(), size=r.ReadUInt32();
            long next=stream.Position+size+(size&1);
            if (next>stream.Length) throw new InvalidDataException();
            if (id==0x20746d66)
            {
                if (size<16 || r.ReadUInt16()!=1) throw new InvalidDataException();
                channels=r.ReadUInt16();
                hz=r.ReadInt32();
                if (channels is <1 or >2 || hz is <8000 or >48000 ||
                    r.ReadInt32()!=hz*channels*2 || r.ReadUInt16()!=channels*2 ||
                    r.ReadUInt16()!=16) throw new InvalidDataException();
            }
            if (id==0x61746164)
            {
                if (channels==0 || size==0 || size%(2*channels)!=0 ||
                    size>20*hz*channels*2) throw new InvalidDataException();
                var samples=new float[size/(2*channels)];
                for (int i=0;i<samples.Length;i++)
                {
                    int v=r.ReadInt16();
                    if (channels==2) v+=r.ReadInt16();
                    samples[i]=v/(32768f*channels);
                }
                return (samples,hz);
            }
            stream.Position=next;
        }
        throw new InvalidDataException();
    }
}
