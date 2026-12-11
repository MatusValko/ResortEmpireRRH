using UnityEngine;
using UnityEngine.UI;

public class SettingsMenuUI : MonoBehaviour
{
    [Header("UI Controls")]
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private Slider uiSlider;
    [SerializeField] private Toggle vibrationToggle;

    private void OnEnable()
    {
        if (AudioManager.Instance == null) return;

        // Встановлюємо значення без виклику подій OnValueChanged
        if (musicSlider != null)
        {
            musicSlider.SetValueWithoutNotify(AudioManager.Instance.MusicVolume);
            musicSlider.onValueChanged.AddListener(OnMusicSliderChanged);
        }

        if (sfxSlider != null)
        {
            sfxSlider.SetValueWithoutNotify(AudioManager.Instance.SfxVolume);
            sfxSlider.onValueChanged.AddListener(OnSfxSliderChanged);
        }

        if (vibrationToggle != null)
        {
            vibrationToggle.SetIsOnWithoutNotify(AudioManager.Instance.IsVibrationEnabled);
            vibrationToggle.onValueChanged.AddListener(OnVibrationToggleChanged);
        }

        if (uiSlider != null)
        {
            uiSlider.SetValueWithoutNotify(AudioManager.Instance.UIVolume);
            uiSlider.onValueChanged.AddListener(OnUIVolumeSliderChanged);
        }
    }

    private void OnDisable()
    {
        if (musicSlider != null)
            musicSlider.onValueChanged.RemoveListener(OnMusicSliderChanged);

        if (sfxSlider != null)
            sfxSlider.onValueChanged.RemoveListener(OnSfxSliderChanged);

        if (vibrationToggle != null)
            vibrationToggle.onValueChanged.RemoveListener(OnVibrationToggleChanged);

        if (uiSlider != null)
            uiSlider.onValueChanged.RemoveListener(OnUIVolumeSliderChanged);
    }

    private void OnMusicSliderChanged(float value)
    {
        AudioManager.Instance?.SetMusicVolume(value);
    }

    private void OnSfxSliderChanged(float value)
    {
        AudioManager.Instance?.SetSfxVolume(value);
    }

    private void OnVibrationToggleChanged(bool isOn)
    {
        AudioManager.Instance?.SetVibration(isOn);
    }

    private void OnUIVolumeSliderChanged(float value)
    {
        AudioManager.Instance?.SetUIVolume(value);
    }
}