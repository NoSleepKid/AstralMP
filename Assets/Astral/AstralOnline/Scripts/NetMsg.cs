using System;
using System.IO;

public enum M : byte { C, W, H, R }

public struct P
{
    public M T; public byte[] D;
    public P(M t, byte[] d = null) { T = t; D = d ?? Array.Empty<byte>(); }

    public byte[] S()
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write((byte)T);
        w.Write(D.Length);
        w.Write(D);
        return m.ToArray();
    }

    public static P U(byte[] b)
    {
        using var m = new MemoryStream(b);
        using var r = new BinaryReader(m);
        return new P((M)r.ReadByte(), r.ReadBytes(r.ReadInt32()));
    }
}