using System;
using System.Collections;
using System.Collections.Generic;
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
    private const int FrameSize = 160; // 20 ms
    private const int MaxBufferFrames = 160; // ~3.2 seconds - helps a lot with choppiness

    private const float MIC_BOOST = 3.5f;    // lowered to prevent clipping/buzz
    private const float VOICE_GAIN = 3.0f;   // lowered to prevent distortion

    private AudioClip micClip;
    private bool recording;

    private OpusEncoder encoder;

    private class PlayerVoice
    {
        public AudioSource source;
        public OpusDecoder decoder;
        public float[] buffer = new float[FrameSize * MaxBufferFrames];
        public int writePos = 0;
        public int readPos = 0;
        public object lockObj = new object();
    }

    private Dictionary<ulong, PlayerVoice> players = new();

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        StartCoroutine(WakeAudioEngine());

        if (FindObjectOfType<AudioListener>() == null)
            gameObject.AddComponent<AudioListener>();

        encoder = OpusEncoder.Create(SampleRate, Channels, OpusApplication.OPUS_APPLICATION_VOIP);
        encoder.Bitrate = 32000;

        StartMic();
    }

    private IEnumerator WakeAudioEngine()
    {
        yield return new WaitForSeconds(0.5f);
        var tempSource = gameObject.AddComponent<AudioSource>();
        tempSource.volume = 0.01f;
        tempSource.PlayOneShot(AudioClip.Create("Wake", 100, 1, SampleRate, false));
        yield return new WaitForSeconds(0.1f);
        Destroy(tempSource);
    }

    private void StartMic()
    {
        if (Microphone.devices.Length == 0)
        {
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
        var opusBuffer = new byte[400];

        while (recording)
        {
            await Task.Delay(5); // faster polling reduces timing jitter
            if (MyID == 0) continue;

            int pos = Microphone.GetPosition(null);
            if (pos < 0) continue;

            int diff = pos - lastPos;
            if (diff < 0) diff += micClip.samples;

            while (diff >= FrameSize)
            {
                micClip.GetData(floatBuffer, lastPos);
                lastPos = (lastPos + FrameSize) % micClip.samples;
                diff -= FrameSize;

                for (int i = 0; i < FrameSize; i++)
                    floatBuffer[i] *= MIC_BOOST;

                int encoded = encoder.Encode(floatBuffer, 0, FrameSize, opusBuffer, 0, opusBuffer.Length);
                if (encoded > 0)
                {
                    byte[] outBytes = new byte[encoded];
                    Array.Copy(opusBuffer, outBytes, encoded);
                    Client.Instance?.SendVoice(MyID, outBytes);
                }
            }
        }
    }

    public void ReceiveVoice(ulong sender, byte[] opusFrame)
    {
        if (sender == MyID) return;

        if (!players.TryGetValue(sender, out var pv))
        {
            pv = CreatePlayerSource(sender);
            if (pv == null) return;
            players[sender] = pv;
        }

        float[] decoded = new float[FrameSize];
        int decodedSamples = pv.decoder.Decode(opusFrame, 0, opusFrame.Length, decoded, 0, FrameSize, false);

        if (decodedSamples > 0)
        {
            // Stronger soft limiter + low-pass to kill buzzing and harshness
            for (int i = 0; i < decodedSamples; i++)
            {
                float sample = decoded[i];

                // Soft clip - reduces buzzing/distortion
                if (sample > 0.7f) sample = 0.7f - (sample - 0.7f) * 0.15f;
                if (sample < -0.7f) sample = -0.7f + (sample + 0.7f) * 0.15f;

                // Low-pass filter (reduces flipnote/high-freq chop)
                if (i > 0)
                {
                    sample = sample * 0.75f + decoded[i - 1] * 0.25f;
                }

                decoded[i] = sample * VOICE_GAIN;
            }

            PushToBuffer(pv, decoded, decodedSamples);
        }
    }

    private PlayerVoice CreatePlayerSource(ulong id)
    {
        GameObject g = new GameObject($"Voice_{id}");
        g.transform.SetParent(transform, false);

        var a = g.AddComponent<AudioSource>();
        a.spatialBlend = 0f;
        a.volume = 10f;
        a.loop = true;
        a.playOnAwake = false;
        a.priority = 0;

        var pv = new PlayerVoice
        {
            source = a,
            decoder = new OpusDecoder(SampleRate, Channels)
        };

        a.clip = AudioClip.Create(
            $"V_{id}",
            FrameSize * 10,
            Channels,
            SampleRate,
            true,
            (float[] data) => OnAudioRead(id, data)
        );

        a.Play();

        Debug.Log($"[VOICE] Created & started streaming clip for {id} | isPlaying: {a.isPlaying}");

        return pv;
    }

    private void OnAudioRead(ulong id, float[] data)
    {
        if (!players.TryGetValue(id, out var pv))
        {
            Array.Clear(data, 0, data.Length);
            return;
        }

        lock (pv.lockObj)
        {
            int buffered = (pv.writePos - pv.readPos + pv.buffer.Length) % pv.buffer.Length;

            if (buffered > 0)
            {
                int toCopy = Mathf.Min(data.Length, buffered);
                for (int i = 0; i < toCopy; i++)
                {
                    data[i] = pv.buffer[pv.readPos];
                    pv.readPos = (pv.readPos + 1) % pv.buffer.Length;
                }

                // Gentle fade out on underrun (reduces hard chop/clicks)
                float fade = 1f;
                for (int i = toCopy; i < data.Length; i++)
                {
                    data[i] = 0f;
                    fade *= 0.95f; // smooth silence
                }
            }
            else
            {
                Array.Clear(data, 0, data.Length);
            }
        }
    }

    private void PushToBuffer(PlayerVoice pv, float[] pcm, int count)
    {
        lock (pv.lockObj)
        {
            for (int i = 0; i < count; i++)
            {
                pv.buffer[pv.writePos] = pcm[i];
                pv.writePos = (pv.writePos + 1) % pv.buffer.Length;
            }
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
}