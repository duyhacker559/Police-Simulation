using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

public class CanvasGroupControl : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created

    [SerializeField] private Animator animator;
    [SerializeField] private float closeTime = 0.5f;
    [SerializeField] private List<ScrollRect> scrollRects;

    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
    }

    private void OnEnable()
    {
        animator.SetBool("Show", true);
        foreach (var scrollRect in scrollRects)
        {
            if (scrollRect != null)
            {
                scrollRect.horizontalScrollbar.value = 0f;
                scrollRect.verticalScrollbar.value = 0f;
            }
        }
    }

    bool isToggling = false;
    public void Toggle()
    {
        if (isToggling) return;
        isToggling=true;
        if (gameObject.activeSelf)
        {
            Close();
        } else
        {
            gameObject.SetActive(true);
        }
        isToggling = false;
    }

    bool isClosing = false;
    public async void Close()
    {
        if (isClosing) return;
        if (this.gameObject.activeSelf == false) return;
        isClosing = true;
        animator.SetBool("Show", false);
        await Task.Delay((int)(closeTime * 1000));
        this.gameObject.SetActive(false);
        isClosing = false;
    }

    public void SetCanvasGroupAlpha(float alpha)
    {
        CanvasGroup canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup != null)
        {
            canvasGroup.alpha = alpha;
        }
    }

    public void SetCanvasGroupInteractable_On()
    {
        CanvasGroup canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup != null)
        {
            canvasGroup.interactable = true;
        }
    }

    public void SetCanvasGroupInteractable_Off()
    {
        CanvasGroup canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup != null)
        {
            canvasGroup.interactable = false;
        }
    }

    public void SetCanvasGroupBlocksRaycasts_On()
    {
        CanvasGroup canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup != null)
        {
            canvasGroup.blocksRaycasts = true;
        }
    }

    public void SetCanvasGroupBlocksRaycasts_Off()
    {
        CanvasGroup canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup != null)
        {
            canvasGroup.blocksRaycasts = false;
        }
    }


}
