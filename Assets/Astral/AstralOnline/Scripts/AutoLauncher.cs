using UnityEngine;
using System.Threading.Tasks;

[DefaultExecutionOrder(-1000)]
public class AutoLauncher : MonoBehaviour
{
    private void Awake()
    {
        bool isServer = Application.isBatchMode; // ONLY -batchmode = server

        if (isServer)
        {
            Debug.Log("[LAUNCHER] SERVER MODE");
            var s = gameObject.GetComponent<Server>() ?? gameObject.AddComponent<Server>();
            s.enabled = true;
            RunServer(s);
        }
        else
        {
            Debug.Log("[LAUNCHER] CLIENT MODE");
            var c = gameObject.GetComponent<Client>() ?? gameObject.AddComponent<Client>();
            c.enabled = true;
            RunClient(c);
        }
    }

    private async void RunServer(Server s) => await s.Run();
    private async void RunClient(Client c) => await c.StartClient();
}