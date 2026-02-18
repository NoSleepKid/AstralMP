using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class Client : MonoBehaviour
{
    public static Client Instance { get; private set; }
    private UdpClient udp;
    private CancellationTokenSource cts;
    private IPEndPoint server;
    public ulong MyID;
    private bool running;

    private void Awake()
    {
        // Only allow one instance in the scene at a time
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public async Task StartClient(string serverIP = "127.0.0.1", int serverPort = 7777)
    {
        udp = new UdpClient(0);
        cts = new CancellationTokenSource();
        running = true;
        server = new IPEndPoint(IPAddress.Parse(serverIP), serverPort);

        // send connect packet
        var ask = new P(M.C);
        var askBytes = ask.S();
        await udp.SendAsync(askBytes, askBytes.Length, server);

        // wait for ID
        var result = await udp.ReceiveAsync(cts.Token);
        var reply = P.U(result.Buffer);

        if (reply.T == M.W)
        {
            if (reply.D == null || reply.D.Length < 8)
            {
                Debug.LogError($"[CLIENT] Welcome packet data too short: {reply.D?.Length ?? 0} bytes, expected 8.");
                return;
            }

            MyID = BitConverter.ToUInt64(reply.D, 0);
            Debug.Log($"[CLIENT] ID: {MyID}");
        }
        else
        {
            Debug.LogError($"[CLIENT] Unexpected packet type during handshake: {reply.T}");
            return;
        }

        _ = HeartbeatLoop();
        _ = ListenLoop();
    }

    private async Task HeartbeatLoop()
    {
        var hb = new P(M.H);
        while (running && !cts.IsCancellationRequested)
        {
            var hbBytes = hb.S();
            await udp.SendAsync(hbBytes, hbBytes.Length, server);
            await Task.Delay(5000, cts.Token);
        }
    }

    private async Task ListenLoop()
    {
        while (running)
        {
            try
            {
                var r = await udp.ReceiveAsync(cts.Token);
                var msg = P.U(r.Buffer);

                if (msg.T == M.R)
                {
                    if (msg.D.Length > 0 && msg.D[0] == 5)
                    {
                        using var ms = new MemoryStream(msg.D, 1, msg.D.Length - 1);
                        using var br = new BinaryReader(ms);
                        ulong senderID = br.ReadUInt64();
                        int len = br.ReadInt32();
                        byte[] voice = br.ReadBytes(len);
                        VoiceChat.Instance?.ReceiveVoice(senderID, voice);
                        
                        
// In Client.ListenLoop, inside the voice branch:
                        Debug.Log($"[VOICE] Received voice packet from server, D.Length={msg.D.Length}");

                    }
                    else
                        RPCManager.Instance?.HandleRPC(msg);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Debug.LogError($"[CLIENT] ListenLoop error: {ex}"); }
            
            
        }
    }

    public async void SendRPC(string methodName, byte[] data, List<ulong> targets)
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write(targets.Count);
        foreach (var id in targets) w.Write(id);
        w.Write(methodName);
        w.Write(data.Length);
        w.Write(data);
        var packet = new P(M.R, m.ToArray());
        var bytes = packet.S();
        _ = udp.SendAsync(bytes, bytes.Length, server);
    }

    public async void SendVoice(ulong senderID, byte[] pcm)
    {
        if (!Resources.Load<AstralOnlineConfiguration>("Astral/AstralOnline/AstralMPConfig").enableVoiceChat) return;
        
        const int MaxPacket = 256;
        for (int i = 0; i < pcm.Length; i += MaxPacket)
        {
            int len = Math.Min(MaxPacket, pcm.Length - i);
            using var m = new MemoryStream();
            using var w = new BinaryWriter(m);
            w.Write((byte)5);
            w.Write(senderID);
            w.Write(len);
            w.Write(pcm, i, len);
            var packet = new P(M.R, m.ToArray());
            var bytes = packet.S();
            _ = udp.SendAsync(bytes, bytes.Length, server);
        }
        
        // In Client.SendVoice, before the send loop:
        Debug.Log($"[VOICE] Sending {pcm.Length} bytes");
    }

    private void OnDestroy() => Shutdown();
    private void OnApplicationQuit() => Shutdown();

    private void Shutdown()
    {
        running = false;
        cts?.Cancel();
        try { udp?.Close(); } catch { }
        if (Instance == this) Instance = null;
    }
}
