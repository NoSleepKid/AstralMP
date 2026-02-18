using UnityEngine;

public class ServerRun : MonoBehaviour
{
    async void Start() { await new Server().Run(); }
}