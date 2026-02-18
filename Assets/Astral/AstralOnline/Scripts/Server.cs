using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using UnityEngine;

public class Server : MonoBehaviour
{
    private UdpClient u;
    private Dictionary<IPEndPoint, ulong> endpointToId = new();
    private Dictionary<ulong, IPEndPoint> idToEndpoint = new();
    private Dictionary<IPEndPoint, DateTime> lastSeen = new();
    private const float TIMEOUT = 15f;
    private System.Random rng = new();

    public async Task Run()
    {
        u = new UdpClient(7777);
        Debug.Log("[SERVER] Listening on 7777");
        _ = CleanupLoop();

        while (true)
        {
            try
            {
                var r = await u.ReceiveAsync();
                var ep = r.RemoteEndPoint;
                lastSeen[ep] = DateTime.UtcNow;

                var msg = P.U(r.Buffer);

                if (msg.T == M.C)
                {
                    if (endpointToId.TryGetValue(ep, out ulong existingId))
                    {
                        var pktBytes = new P(M.W, BitConverter.GetBytes(existingId)).S();
                        await u.SendAsync(pktBytes, pktBytes.Length, ep);
                        continue;
                    }

                    ulong id;
                    do
                    {
                        byte[] buf = new byte[8];
                        rng.NextBytes(buf);
                        id = BitConverter.ToUInt64(buf, 0);
                    } while (id == 0 || idToEndpoint.ContainsKey(id));

                    endpointToId[ep] = id;
                    idToEndpoint[id] = ep;
                    lastSeen[ep] = DateTime.UtcNow;

                    var newIdPacket = new P(M.W, BitConverter.GetBytes(id)).S();
                    await u.SendAsync(newIdPacket, newIdPacket.Length, ep);
                    Debug.Log($"[SERVER] NEW CONNECT {id} ({ep})");
                }
                else if (msg.T == M.R && msg.D.Length > 0)
                {
                    if (msg.D[0] == 5) // voice
                        ForwardVoice(msg.D);
                    else
                        HandleRPC(msg, ep);
                }
            }
            catch (Exception ex) { Debug.LogError($"[SERVER] Error: {ex}"); }
        }
    }

    private void ForwardVoice(byte[] data)
    {
        if (!Resources.Load<AstralOnlineConfiguration>("Astral/AstralOnline/AstralMPConfig").enableVoiceChat) return;
        
        Debug.Log(Resources.Load<AstralOnlineConfiguration>("Astral/AstralOnline/AstralMPConfig").enableVoiceChat);
        
        using var ms = new MemoryStream(data, 1, data.Length - 1);
        using var br = new BinaryReader(ms);
        ulong senderID = br.ReadUInt64();
        int len = br.ReadInt32();
        byte[] voice = br.ReadBytes(len);

        foreach (var kvp in endpointToId)
        {
            if (kvp.Value != senderID)
            {
                using var outData = new MemoryStream();
                using var w = new BinaryWriter(outData);
                w.Write((byte)5);
                w.Write(senderID);
                w.Write(len);
                w.Write(voice);
                // Wrap in P packet so client P.U() can deserialize it correctly
                var packet = new P(M.R, outData.ToArray()).S();
                _ = u.SendAsync(packet, packet.Length, kvp.Key);
            }
        }
        
    }

    private void HandleRPC(P packet, IPEndPoint from)
    {
        using var m = new MemoryStream(packet.D);
        using var r = new BinaryReader(m);
        int count = r.ReadInt32();
        var targets = new List<ulong>();
        for (int i = 0; i < count; i++) targets.Add(r.ReadUInt64());
        string methodName = r.ReadString();
        int dataLen = r.ReadInt32();
        byte[] data = r.ReadBytes(dataLen);

        foreach (var id in targets)
        {
            if (idToEndpoint.TryGetValue(id, out var targetEp))
            {
                // Build the inner payload the client's RPCManager expects
                using var outData = new MemoryStream();
                using var w = new BinaryWriter(outData);
                w.Write(methodName);
                w.Write(dataLen);
                w.Write(data);

                // Wrap in P(M.R) — without this, P.U() on the client reads the
                // method name bytes as the length field, producing garbage like 1,042,980,796
                var forwardPacket = new P(M.R, outData.ToArray()).S();
                _ = u.SendAsync(forwardPacket, forwardPacket.Length, targetEp);
            }
        }
    }

    private async Task CleanupLoop()
    {
        while (true)
        {
            await Task.Delay(1000);
            var now = DateTime.UtcNow;
            var dead = new List<IPEndPoint>();

            foreach (var kvp in lastSeen)
                if ((now - kvp.Value).TotalSeconds > TIMEOUT)
                    dead.Add(kvp.Key);

            foreach (var ep in dead)
            {
                if (endpointToId.TryGetValue(ep, out var id))
                {
                    Debug.Log($"[SERVER] DISCONNECT {id} ({ep}) — TIMEOUT");
                    endpointToId.Remove(ep);
                    idToEndpoint.Remove(id);
                }
                lastSeen.Remove(ep);
            }
        }
    }

    private void OnDestroy() => u?.Close();
}
