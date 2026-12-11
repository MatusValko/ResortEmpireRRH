using UnityEngine;
using UnityEngine.Audio;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Audio Mixer")]
    [SerializeField] private AudioMixer mainMixer;
    [SerializeField] private string musicVolumeParam = "MusicVolume";
    [SerializeField] private string sfxVolumeParam = "SFXVolume";
    [SerializeField] private string uiVolumeParam = "UIVolume";

    [Header("Audio Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;

    // Ключі для збереження в PlayerPrefs
    private const string MusicPrefKey = "Settings_MusicVolume";
    private const string SfxPrefKey = "Settings_SFXVolume";

     private const string UIPrefKey = "Settings_UIVolume";
    private const string VibrationPrefKey = "Settings_Vibration";

    public float MusicVolume { get; private set; } = 0.8f;
    public float SfxVolume { get; private set; } = 0.8f;
    public float UIVolume { get; private set; } = 0.8f;
    public bool IsVibrationEnabled { get; private set; } = true;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        MusicVolume = PlayerPrefs.GetFloat(MusicPrefKey, 0.8f);
        SfxVolume = PlayerPrefs.GetFloat(SfxPrefKey, 0.8f);
        UIVolume = PlayerPrefs.GetFloat(UIPrefKey, 0.8f);
        IsVibrationEnabled = PlayerPrefs.GetInt(VibrationPrefKey, 1) == 1;
    }

    private void Start()
    {
        ApplyVolumeToMixer(musicVolumeParam, MusicVolume);
        ApplyVolumeToMixer(sfxVolumeParam, SfxVolume);
        ApplyVolumeToMixer(uiVolumeParam, UIVolume);
    }

    private void LoadSettings()
    {
        MusicVolume = PlayerPrefs.GetFloat(MusicPrefKey, 0.8f);
        SfxVolume = PlayerPrefs.GetFloat(SfxPrefKey, 0.8f);
        UIVolume = PlayerPrefs.GetFloat(UIPrefKey, 0.8f);
        IsVibrationEnabled = PlayerPrefs.GetInt(VibrationPrefKey, 1) == 1;


        ApplyVolumeToMixer(musicVolumeParam, MusicVolume);
        ApplyVolumeToMixer(uiVolumeParam, UIVolume);
        ApplyVolumeToMixer(sfxVolumeParam, SfxVolume);
    }

    public void SetMusicVolume(float value)
    {
        MusicVolume = Mathf.Clamp(value, 0.0001f, 1f);
        ApplyVolumeToMixer(musicVolumeParam, MusicVolume);
        PlayerPrefs.SetFloat(MusicPrefKey, MusicVolume);
        PlayerPrefs.Save();
    }

    public void SetSfxVolume(float value)
    {
        SfxVolume = Mathf.Clamp(value, 0.0001f, 1f);
        ApplyVolumeToMixer(sfxVolumeParam, SfxVolume);
        PlayerPrefs.SetFloat(SfxPrefKey, SfxVolume);
        PlayerPrefs.Save();
    }

    public void SetVibration(bool isEnabled)
    {
        IsVibrationEnabled = isEnabled;
        PlayerPrefs.SetInt(VibrationPrefKey, isEnabled ? 1 : 0);
        PlayerPrefs.Save();

        if (isEnabled)
        {
            Vibrate();
        }
    }

    public void SetUIVolume(float value)
    {
        UIVolume = Mathf.Clamp(value, 0.0001f, 1f);
        ApplyVolumeToMixer(uiVolumeParam, UIVolume);
        PlayerPrefs.SetFloat(UIPrefKey, UIVolume);
        PlayerPrefs.Save();
    }

    private void ApplyVolumeToMixer(string parameterName, float linearValue)
    {
        float dB = Mathf.Log10(Mathf.Clamp(linearValue, 0.0001f, 1f)) * 20f;
        mainMixer.SetFloat(parameterName, dB);
    }

    public void PlayMusic(AudioClip clip, bool loop = true)
    {
        if (clip == null || musicSource == null) return;
        if (musicSource.clip == clip && musicSource.isPlaying) return;

        musicSource.clip = clip;
        musicSource.loop = loop;
        musicSource.Play();
    }

    public void PlaySFX(AudioClip clip, float volumeScale = 1f)
    {
        if (clip == null || sfxSource == null) return;
        sfxSource.PlayOneShot(clip, volumeScale);
    }

    public void Vibrate()
    {
        if (!IsVibrationEnabled) return;

#if UNITY_ANDROID || UNITY_IOS
        Handheld.Vibrate();
#endif
    }
}