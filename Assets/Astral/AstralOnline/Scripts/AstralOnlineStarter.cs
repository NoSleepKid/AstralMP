using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AstralOnlineStarter
{
    public static void StartAstralOnline()
    {
        // Check if the scene is already loaded
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.name == "AstralOnlineManager")
            {
                Debug.LogError("Astral Online has already been initialized!");
                return; // Stop here — don't load the scene again
            }
        }

        // Load the scene additively
        SceneManager.LoadScene("AstralOnlineManager", LoadSceneMode.Additive);
    }
}
