using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public class EditorCameraRenderTexture : MonoBehaviour
{
    public RenderTexture targetTexture;
    public bool autoOnTransformChange = true;

    private Camera _cam;
    private Vector3 _lastPos;
    private Quaternion _lastRot;

    private void OnEnable()
    {
        _cam = GetComponent<Camera>();
        CacheTransform();
        RenderNow();
    }

    private void Update()
    {
        if (Application.isPlaying || !autoOnTransformChange) return;

        if (transform.position != _lastPos || transform.rotation != _lastRot)
        {
            CacheTransform();
            RenderNow();
        }
    }

    [ContextMenu("Render Now")]
    public void RenderNow()
    {
        if (_cam == null) _cam = GetComponent<Camera>();
        if (targetTexture == null) return;

        RenderTexture previousRT = _cam.targetTexture;
        _cam.targetTexture = targetTexture;
        _cam.Render();
        _cam.targetTexture = previousRT;
    }

    private void CacheTransform()
    {
        _lastPos = transform.position;
        _lastRot = transform.rotation;
    }
}