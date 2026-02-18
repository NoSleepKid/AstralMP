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

        var ask = new P(M.C);
        var askBytes = ask.S();
        await udp.SendAsync(askBytes, askBytes.Length, server);

        try
        {
            var result = await udp.ReceiveAsync(cts.Token);
            var reply = P.U(result.Buffer);

            if (reply.T == M.W && reply.D.Length >= 8)
            {
                MyID = BitConverter.ToUInt64(reply.D, 0);
                Debug.Log($"[CLIENT] Connected with ID: {MyID}");
            }
            else
            {
                Debug.LogError($"[CLIENT] Handshake failed: type={reply.T}, data length={reply.D?.Length ?? 0}");
                return;
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[CLIENT] Handshake receive failed: {ex.Message}");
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
            try { await udp.SendAsync(hbBytes, hbBytes.Length, server); }
            catch { }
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
                    Debug.Log($"[CLIENT {MyID}] Received R packet | D.Length = {msg.D.Length} | First byte = {(msg.D.Length > 0 ? msg.D[0] : -1)}");

                    if (msg.D.Length > 0 && msg.D[0] == 5) // voice
                    {
                        using var ms = new MemoryStream(msg.D, 1, msg.D.Length - 1);
                        using var br = new BinaryReader(ms);
                        ulong senderID = br.ReadUInt64();
                        int len = br.ReadInt32();
                        byte[] voice = br.ReadBytes(len);

                        Debug.Log($"[CLIENT {MyID}] Decoded voice from {senderID} | size {voice.Length}");
                        VoiceChat.Instance?.ReceiveVoice(senderID, voice);
                    }
                    else
                    {
                        Debug.Log($"[CLIENT {MyID}] RPC packet received");
                        RPCManager.Instance?.HandleRPC(msg);
                    }
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Debug.LogError($"[CLIENT] Listen error: {ex.Message}"); }
        }
    }

    public void SendRPC(string methodName, byte[] data, List<ulong> targets)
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

    public void SendVoice(ulong senderID, byte[] opusData)
    {
        var config = Resources.Load<AstralOnlineConfiguration>("Astral/AstralOnline/AstralMPConfig");
        if (config == null || !config.enableVoiceChat) return;

        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write((byte)5);
        w.Write(senderID);
        w.Write(opusData.Length);
        w.Write(opusData);

        var packet = new P(M.R, m.ToArray());
        var bytes = packet.S();
        _ = udp.SendAsync(bytes, bytes.Length, server);
    }

    private void OnDestroy() => Shutdown();
    private void OnApplicationQuit() => Shutdown();

    private void Shutdown()
    {
        running = false;
        cts?.Cancel();
        try { udp?.Close(); } catch { }
        udp = null;
        if (Instance == this) Instance = null;
    }
}