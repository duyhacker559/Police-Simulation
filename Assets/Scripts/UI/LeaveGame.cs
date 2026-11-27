using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

public class LeaveGame : SimulationBehaviour
{
    public void BackToMenu()
    {
        StartCoroutine(ShutdownAndReturn());
    }

    private IEnumerator ShutdownAndReturn()
    {
        NetworkRunner runner = FindObjectOfType<NetworkRunner>();
        if (runner != null)
        {
            var task = runner.Shutdown();
            while (!task.IsCompleted)
                yield return null;
        }
        SceneManager.LoadScene("Start");
    }
}
