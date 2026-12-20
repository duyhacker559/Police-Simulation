using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Audio;

public class OptionsController : MonoBehaviour
{
    [Header("Audio")]
    public AudioMixer audioMixer;
    public AudioMixer VFXaudioMixer;
    public Slider volumeSlider;
    public Slider VFXvolumeSlider;
    public Toggle muteToggle;

    [Header("Graphics")]
    public Toggle fullscreenToggle;

    [Header("UI")]
    public GameObject optionsPanel;
    public Button backButton;

    // Setting được lưu bằng PlayerPrefs: dùng chung cho mọi prefab OptionsController (Menu / Game) và giữ qua đổi scene, tắt game
    private const string KeyVolume = "Options_Volume";
    private const string KeyVfx = "Options_VFXVolume";
    private const string KeyMute = "Options_Mute";
    private const string KeyFullscreen = "Options_Fullscreen";
    private const float DefaultVolume = 0.8f;

    void Start()
    {
        // Nạp setting đã lưu (chưa có thì dùng mặc định) rồi áp lên mixer / màn hình
        float volume = PlayerPrefs.GetFloat(KeyVolume, DefaultVolume);
        float vfx = PlayerPrefs.GetFloat(KeyVfx, DefaultVolume);
        bool mute = PlayerPrefs.GetInt(KeyMute, 0) == 1;
        bool fullscreen = PlayerPrefs.GetInt(KeyFullscreen, Screen.fullScreen ? 1 : 0) == 1;

        volumeSlider.SetValueWithoutNotify(volume);
        VFXvolumeSlider.SetValueWithoutNotify(vfx);
        muteToggle.SetIsOnWithoutNotify(mute);
        fullscreenToggle.SetIsOnWithoutNotify(fullscreen);

        ApplyVolume(volume);
        ApplyVfxVolume(vfx);
        AudioListener.volume = mute ? 0f : 1f;
        if (Screen.fullScreen != fullscreen) SetFullscreen(fullscreen);   // không đổi nếu đã đúng, tránh set lại độ phân giải mỗi scene

        // Gắn sự kiện
        volumeSlider.onValueChanged.AddListener(SetVolume);
        VFXvolumeSlider.onValueChanged.AddListener(VFXSetVolume);
        muteToggle.onValueChanged.AddListener(SetMute);
        fullscreenToggle.onValueChanged.AddListener(SetFullscreen);
        backButton.onClick.AddListener(CloseOptions);

        CloseOptions();
    }

    // AUDIO
    public void SetVolume(float volume)
    {
        ApplyVolume(volume);
        PlayerPrefs.SetFloat(KeyVolume, volume);
    }

    public void VFXSetVolume(float volume)
    {
        ApplyVfxVolume(volume);
        PlayerPrefs.SetFloat(KeyVfx, volume);
    }

    public void SetMute(bool mute)
    {
        AudioListener.volume = mute ? 0f : 1f;
        PlayerPrefs.SetInt(KeyMute, mute ? 1 : 0);
    }

    private void ApplyVolume(float volume)
    {
        audioMixer.SetFloat("Master", Mathf.Log10(Mathf.Max(volume, 0.0001f)) * 20);
    }

    private void ApplyVfxVolume(float volume)
    {
        VFXaudioMixer.SetFloat("Master", Mathf.Log10(Mathf.Max(volume, 0.0001f)) * 20);
    }

    // GRAPHICS
    public void SetFullscreen(bool isFullscreen)
    {
        PlayerPrefs.SetInt(KeyFullscreen, isFullscreen ? 1 : 0);
        if (isFullscreen)
        {
            Screen.fullScreen = true;
        }
        else
        {
            Screen.SetResolution(1280, 720, false); 
        }
    }

    // UI
    public void OpenOptions()
    {
        optionsPanel.SetActive(true);
        RefreshUI();
    }

    /// <summary>Đọc lại trạng thái thật (mixer, mute, fullscreen) và đặt lại vị trí slider / toggle, không kích hoạt sự kiện.</summary>
    public void RefreshUI()
    {
        if (audioMixer != null && volumeSlider != null && audioMixer.GetFloat("Master", out float db))
            volumeSlider.SetValueWithoutNotify(DbToSlider(db, volumeSlider));

        if (VFXaudioMixer != null && VFXvolumeSlider != null && VFXaudioMixer.GetFloat("Master", out float vfxDb))
            VFXvolumeSlider.SetValueWithoutNotify(DbToSlider(vfxDb, VFXvolumeSlider));

        if (muteToggle != null) muteToggle.SetIsOnWithoutNotify(AudioListener.volume <= 0f);
        if (fullscreenToggle != null) fullscreenToggle.SetIsOnWithoutNotify(Screen.fullScreen);
    }

    // Ngược lại với Mathf.Log10(volume) * 20
    private static float DbToSlider(float db, Slider slider)
    {
        return Mathf.Clamp(Mathf.Pow(10f, db / 20f), slider.minValue, slider.maxValue);
    }

    public void CloseOptions()
    {
        optionsPanel.SetActive(false);
    }
}
