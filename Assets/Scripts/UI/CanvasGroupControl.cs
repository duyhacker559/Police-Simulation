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

    int version = 0;
    bool isClosing = false;
    public void Open()
    {
        version++;               // huỷ lệnh Close đang chờ
        isClosing = false;
        gameObject.SetActive(true);
        animator.SetBool("Show", true);
    }

    public void Toggle()
    {
        if (gameObject.activeSelf && !isClosing) Close();
        else Open();
    }

    public async void Close()
    {
        if (isClosing || !gameObject.activeSelf) return;
        isClosing = true;
        int v = ++version;
        animator.SetBool("Show", false);
        await Task.Delay((int)(closeTime * 1000));
        if (this == null || v != version) return;
        gameObject.SetActive(false);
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
