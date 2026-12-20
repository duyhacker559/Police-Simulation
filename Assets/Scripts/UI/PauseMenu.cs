using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Fusion;
using System.Collections;

public class PauseMenu : SimulationBehaviour
{
    public GameObject pausePanel;
    public GameObject confirmExitPanel;
    public Button continueButton, exitButton, yesButton, noButton;

    void Start()
    {
        pausePanel.SetActive(false);
        confirmExitPanel.SetActive(false);
        continueButton.onClick.AddListener(ContinueGame);
        exitButton.onClick.AddListener(ShowConfirmExitPanel);
        noButton.onClick.AddListener(HideConfirmExitPanel);
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) && !PlayerUI.inInventory && !PlayerUI.inShop && !InteractionHUD.InterrogationOpen && !CityMapUI.BlocksPause && PlayerUI.EscHandledFrame != Time.frameCount)
        {
            if (!pausePanel.activeInHierarchy) pausePanel.SetActive(true);
            else pausePanel.SetActive(false);
        }
    }

    void ContinueGame() { pausePanel.SetActive(false); }
    void ShowConfirmExitPanel() { confirmExitPanel.SetActive(true); }
    void HideConfirmExitPanel() { confirmExitPanel.SetActive(false); pausePanel.SetActive(true); }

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
