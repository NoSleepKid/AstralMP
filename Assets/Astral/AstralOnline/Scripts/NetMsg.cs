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
        // Minimum valid packet is 5 bytes: 1 type + 4 length
        if (b == null || b.Length < 5)
        {
            UnityEngine.Debug.LogError($"[NetMsg] Packet too short to deserialize: {b?.Length ?? 0} bytes.");
            return new P(M.C); // return a safe default
        }

        using var m = new MemoryStream(b);
        using var r = new BinaryReader(m);
        var type = (M)r.ReadByte();
        int dataLen = r.ReadInt32();

        // Guard against dataLen claiming more bytes than actually exist
        int remaining = (int)(m.Length - m.Position);
        if (dataLen < 0 || dataLen > remaining)
        {
            UnityEngine.Debug.LogError($"[NetMsg] Packet data length mismatch: claims {dataLen} bytes, only {remaining} available.");
            return new P(type); // return typed but empty
        }

        return new P(type, r.ReadBytes(dataLen));
    }
}
