using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;

public class RPCManager : MonoBehaviour
{
    public static RPCManager Instance { get; private set; }

    private Dictionary<string, MethodInfo> rpcs = new();

    private void Awake()
    {
        if (Instance != null && Instance != this) Destroy(gameObject);
        else { Instance = this; DontDestroyOnLoad(gameObject); }

        foreach (var method in GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            var attr = method.GetCustomAttribute<AstralMPRPC>();
            if (attr != null)
            {
                rpcs[method.Name] = method;
                Debug.Log($"[RPC] Registered: {method.Name}");
            }
        }
    }

    public void Call(string methodName, byte[] data, List<ulong> targets)
    {
        Client.Instance?.SendRPC(methodName, data, targets);
    }

    public void HandleRPC(P packet)
    {
        using var m = new MemoryStream(packet.D);
        using var r = new BinaryReader(m);
        string name = r.ReadString();
        int len = r.ReadInt32();
        byte[] data = r.ReadBytes(len);

        if (rpcs.TryGetValue(name, out var method))
        {
            method.Invoke(this, new object[] { data });
        }
    }
}