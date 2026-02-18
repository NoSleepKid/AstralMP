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
    private System.Random rng = new System.Random();

    public async Task Run()
    {
        u = new UdpClient(7777);
        Debug.Log("[SERVER] Listening on port 7777");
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
                        var pkt = new P(M.W, BitConverter.GetBytes(existingId)).S();
                        await u.SendAsync(pkt, pkt.Length, ep);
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
                    Debug.Log($"[SERVER] New client connected: ID {id} from {ep}");
                }
                else if (msg.T == M.R)
                {
                    if (msg.D.Length > 0 && msg.D[0] == 5)
                        ForwardVoice(msg.D);
                    else
                        HandleRPC(msg, ep);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SERVER] Main loop error: {ex.Message}");
            }
        }
    }

    private void ForwardVoice(byte[] data)
    {
        var config = Resources.Load<AstralOnlineConfiguration>("Astral/AstralOnline/AstralMPConfig");
        if (config == null || !config.enableVoiceChat) 
        {
            Debug.LogWarning("[SERVER] Voice chat disabled in config");
            return;
        }

        using var ms = new MemoryStream(data, 1, data.Length - 1);
        using var br = new BinaryReader(ms);
        ulong senderID = br.ReadUInt64();
        int len = br.ReadInt32();
        byte[] voice = br.ReadBytes(len);

        Debug.Log($"[SERVER] Voice from {senderID} | size {len} | known clients: {idToEndpoint.Count}");

        foreach (var kv in idToEndpoint)
        {
            Debug.Log($"[SERVER] Known client: ID {kv.Key} at {kv.Value}");
        }

        int forwarded = 0;
        foreach (var kvp in idToEndpoint)
        {
            if (kvp.Key != senderID)
            {
                Debug.Log($"[SERVER] Forwarding to ID {kvp.Key} at {kvp.Value}");

                using var outData = new MemoryStream();
                using var w = new BinaryWriter(outData);
                w.Write((byte)5);
                w.Write(senderID);
                w.Write(len);
                w.Write(voice);

                var packet = new P(M.R, outData.ToArray()).S();
                _ = u.SendAsync(packet, packet.Length, kvp.Value);
                forwarded++;
            }
        }

        Debug.Log($"[SERVER] Forwarded to {forwarded} clients");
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
                using var outData = new MemoryStream();
                using var w = new BinaryWriter(outData);
                w.Write(methodName);
                w.Write(dataLen);
                w.Write(data);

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
                    Debug.Log($"[SERVER] Client timeout disconnect: ID {id} from {ep}");
                    endpointToId.Remove(ep);
                    idToEndpoint.Remove(id);
                }
                lastSeen.Remove(ep);
            }
        }
    }

    private void OnDestroy()
    {
        u?.Close();
    }
}