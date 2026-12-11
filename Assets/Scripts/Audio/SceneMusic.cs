using UnityEngine;

public class SceneMusic : MonoBehaviour
{
    [SerializeField] private AudioClip sceneMusicClip;

    private void Start()
    {
        if (AudioManager.Instance != null && sceneMusicClip != null)
        {
            AudioManager.Instance.PlayMusic(sceneMusicClip, true);
        }
    }
}