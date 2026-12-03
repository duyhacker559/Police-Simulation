using UnityEngine;

public class StepSound : MonoBehaviour
{

    [SerializeField] private AudioSource source;          // 3D (Spatial Blend = 1) để nghe được cả người khác
    [SerializeField] private AudioClip[] clips;           // nhiều tiếng bước, mỗi lần chọn 1
    [SerializeField, Range(0f, 0.3f)] private float pitchJitter = 0.08f;
    [SerializeField, Range(0f, 0.3f)] private float volumeJitter = 0.1f;
    [SerializeField] private float baseVolume = 0.6f;
    [SerializeField] private float minInterval = 0.08f;   // chống 2 event dồn trong cùng khoảnh khắc (blend giữa clip)

    private int _last = -1;
    private float _lastTime;

    // Gọi từ Animation Event. Tuỳ chọn: float parameter làm hệ số âm lượng (vd. chạy to hơn)
    public void Step(float volumeScale)
    {
        if (source == null || clips == null || clips.Length == 0) return;
        if (Time.time - _lastTime < minInterval) return;
        _lastTime = Time.time;

        int i = Random.Range(0, clips.Length);
        if (clips.Length > 1 && i == _last) i = (i + 1) % clips.Length;   // không lặp lại tiếng vừa phát
        _last = i;

        source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        source.PlayOneShot(clips[i], baseVolume * (volumeScale <= 0f ? 1f : volumeScale)
                                     * (1f + Random.Range(-volumeJitter, volumeJitter)));
    }

    [SerializeField] public int emitAmount = 1;
    [SerializeField] ParticleSystem particle;
    [SerializeField] AudioSource sound;
    public void Emit(float volumeScale = 1f)
    {
        particle.Emit(emitAmount);
        Step(volumeScale);
    }
}
