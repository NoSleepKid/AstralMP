using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Concentus.Structs;
using Concentus.Enums;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class VoiceChat : MonoBehaviour
{
    public static VoiceChat Instance { get; private set; }
    public ulong MyID => Client.Instance?.MyID ?? 0;

    private const int SampleRate = 8000;
    private const int Channels = 1;
    private const int FrameSize = 160; // 20ms
    private const int MaxBufferFrames = 10;

    private AudioClip micClip;
    private bool recording;

    private OpusEncoder encoder;
    private OpusDecoder decoder = new OpusDecoder(SampleRate, Channels);

    private class PlayerVoice
    {
        public AudioSource source;
        public float[] buffer = new float[FrameSize * MaxBufferFrames];
        public int writePos = 0;
    }

    private Dictionary<ulong, PlayerVoice> players = new();

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        encoder = OpusEncoder.Create(SampleRate, Channels, OpusApplication.OPUS_APPLICATION_VOIP);
        StartMic();
    }

    private void StartMic()
    {
        if (Microphone.devices.Length == 0)
        {
            Debug.LogError("[VOICE] No microphone found!");
            enabled = false;
            return;
        }

        micClip = Microphone.Start(null, true, 1, SampleRate);
        recording = true;
        _ = CaptureLoop();
    }

    private async Task CaptureLoop()
    {
        int lastPos = 0;
        var floatBuffer = new float[FrameSize];
        var opusBuffer = new byte[400]; // max Opus frame size

        while (recording)
        {
            await Task.Delay(10);
            int pos = Microphone.GetPosition(null);
            if (pos < 0) continue;

            int diff = pos - lastPos;
            if (diff < 0) diff += micClip.samples;

            while (diff >= FrameSize)
            {
                micClip.GetData(floatBuffer, lastPos);
                lastPos = (lastPos + FrameSize) % micClip.samples;
                diff -= FrameSize;

                int encoded = encoder.Encode(floatBuffer, 0, FrameSize, opusBuffer, 0, opusBuffer.Length);
                byte[] outBytes = new byte[encoded];
                Array.Copy(opusBuffer, outBytes, encoded);

                Client.Instance?.SendVoice(MyID, outBytes);
            }
        }
    }

    public void ReceiveVoice(ulong sender, byte[] opusFrame)
    {
        if (sender == MyID) return;

        if (!players.TryGetValue(sender, out var pv))
        {
            pv = CreatePlayerSource(sender);
            players[sender] = pv;
        }

        float[] decoded = new float[FrameSize];
        int decodedSamples = decoder.Decode(opusFrame, 0, opusFrame.Length, decoded, 0, FrameSize, false);
        PushToBuffer(pv, decoded, decodedSamples);
    }

    private PlayerVoice CreatePlayerSource(ulong id)
    {
        GameObject g = new GameObject("Voice_" + id);
        g.transform.SetParent(transform);

        var a = g.AddComponent<AudioSource>();
        a.spatialBlend = 0;
        a.loop = true;
        a.clip = AudioClip.Create("V_" + id, FrameSize * MaxBufferFrames, Channels, SampleRate, false, (data) =>
        {
            if (!players.TryGetValue(id, out var pv)) return;
            for (int i = 0; i < data.Length; i++)
            {
                if (pv.writePos < pv.buffer.Length)
                {
                    data[i] = pv.buffer[pv.writePos];
                    pv.buffer[pv.writePos] = 0f; // clear after playback
                    pv.writePos++;
                }
                else data[i] = 0f; // silence if nothing left
            }
            pv.writePos %= pv.buffer.Length;
        });

        a.Play();

        return new PlayerVoice { source = a };
    }

    private void PushToBuffer(PlayerVoice pv, float[] pcm, int count)
    {
        for (int i = 0; i < count; i++)
        {
            pv.buffer[pv.writePos] = pcm[i];
            pv.writePos = (pv.writePos + 1) % pv.buffer.Length;
        }
    }

    public void RemovePlayer(ulong id)
    {
        if (players.TryGetValue(id, out var pv))
        {
            Destroy(pv.source.gameObject);
            players.Remove(id);
        }
    }

    private void OnDestroy()
    {
        recording = false;
        if (Microphone.IsRecording(null)) Microphone.End(null);
        foreach (var pv in players.Values)
            if (pv.source != null) Destroy(pv.source.gameObject);
        players.Clear();
    }

    // ---------- BEep BROADCAST ----------
    public void SendBeep(float durationSeconds = 0.2f, float frequency = 1000f)
    {
        int samplesCount = (int)(SampleRate * durationSeconds);
        float[] beepPcm = new float[samplesCount];

        // generate sine wave beep
        for (int i = 0; i < samplesCount; i++)
            beepPcm[i] = Mathf.Sin(2 * Mathf.PI * frequency * i / SampleRate) * 0.5f;

        var opusBuffer = new byte[400];
        int offset = 0;

        while (offset < samplesCount)
        {
            int chunkSize = Mathf.Min(FrameSize, samplesCount - offset);
            int encoded = encoder.Encode(beepPcm, offset, chunkSize, opusBuffer, 0, opusBuffer.Length);
            byte[] outBytes = new byte[encoded];
            Array.Copy(opusBuffer, outBytes, encoded);

            Client.Instance?.SendVoice(MyID, outBytes);
            offset += chunkSize;
        }
    }

    private void Update()
    {
        SendBeep(0.5f);
    }
}
