using UnityEngine;

public class MainMenuUI : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created

    public static MainMenuUI Instance;

    [SerializeField] private Animator animator;
    [SerializeField] private Animator loadingScreenAnimator;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }

        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }
    }

    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    public void PlayButton()
    {
        animator.SetTrigger("ShowPlay");
    }

    public void ShowSoloPanel()
    {
        animator.SetTrigger("ShowSolo");
    }
    public void ShowMultiplayerPanel()
    {
        animator.SetTrigger("ShowMultiplayer");
    }

    public void BackToMain()
    {
        animator.SetTrigger("ShowMain");
    }

    public void LoadingScene()
    {
        loadingScreenAnimator.SetTrigger("Show");
    }
}
