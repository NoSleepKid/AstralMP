using UnityEngine;

[CreateAssetMenu(fileName = "AstralOnlineConfiguration", menuName = "Scriptable Objects/AstralOnlineConfiguration")]
public class AstralOnlineConfiguration : ScriptableObject
{
    [Tooltip("This enables the use of the localhost system, so when a clients connect to a server, It launches a server on itself and connects... to itself")]
    public bool enableLocalHost = false;
    [Tooltip("This enables the use of voice chat. When disabled, The server will not transfer any voice data. And if disabled on client, The client will not even bother to transfer voice data to the server to save banwidth.")]
    public bool enableVoiceChat = true;
    [Tooltip("This enables the use of text based chat. When disabled on the server side the server will not enable text to be transferred with text baqsed chat, This will not apply if you have your own custom voice chat implimented and that does not interface with this option in the configuration, That will not work and will bypass the use of this option, Rendering it useless.")]
    public bool enableTextChat = true;

    [Tooltip(
        "This enables the use of the astral replicator. By default this is disabled, but the replicator just replicates the scene across the session, Requires some setup but this might cause issues if enabled as it is currently in beta.")]
    public bool enableAstralReplicator = false;
}
