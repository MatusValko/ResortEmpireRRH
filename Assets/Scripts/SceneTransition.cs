using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class SceneTransition : MonoBehaviour
{
    public static SceneTransition Instance { get; private set; }

    [Header("References")]
    [SerializeField] private Material wipeMaterial;
    [SerializeField] private Image wipeImage;

    [Header("Animation Settings")]
    [SerializeField] private float transitionDuration = 0.5f;
    [SerializeField] private float maxRadius = 1.4f;
    [SerializeField] private float minRadius = -0.03f;

    private Material _runtimeMaterial;
    private bool _isTransitioning;

    private static readonly int RadiusProp = Shader.PropertyToID("_Radius");
    private static readonly int CenterProp = Shader.PropertyToID("_Center");

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        // Переносимо об'єкт у корінь сцени, щоб DontDestroyOnLoad точно спрацював
        transform.SetParent(null);
        Instance = this;
        DontDestroyOnLoad(gameObject);

        SetupWipeUI();

        SetRadius(maxRadius);
        wipeImage.raycastTarget = false;
    }

    private void SetupWipeUI()
    {
        Material sourceMat = wipeMaterial != null
            ? wipeMaterial
            : (wipeImage != null ? wipeImage.material : null);

        // Якщо панель не призначена або лежить у чужому Canvas, створюємо власну всередині себе
        if (wipeImage == null || !wipeImage.transform.IsChildOf(transform))
        {
            Canvas canvas = GetComponent<Canvas>();
            if (canvas == null)
            {
                canvas = gameObject.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 999;
                gameObject.AddComponent<CanvasScaler>();
            }

            GameObject imgObj = new GameObject("WipeImage");
            imgObj.transform.SetParent(transform, false);

            RectTransform rect = imgObj.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            wipeImage = imgObj.AddComponent<Image>();
        }

        if (sourceMat != null)
        {
            _runtimeMaterial = Instantiate(sourceMat);
            wipeImage.material = _runtimeMaterial;
        }
    }

    public void LoadScene(string sceneName)
    {
        if (_isTransitioning) return;
        StartCoroutine(TransitionRoutine(sceneName, new Vector2(0.5f, 0.5f)));
    }

    public void LoadSceneFromScreenPoint(string sceneName, Vector2 screenPosition)
    {
        if (_isTransitioning) return;
        Vector2 uvCenter = new Vector2(
            screenPosition.x / Screen.width,
            screenPosition.y / Screen.height
        );
        StartCoroutine(TransitionRoutine(sceneName, uvCenter));
    }

    private IEnumerator TransitionRoutine(string sceneName, Vector2 uvCenter)
    {
        _isTransitioning = true;
        wipeImage.raycastTarget = true;

        if (_runtimeMaterial != null)
            _runtimeMaterial.SetVector(CenterProp, new Vector4(uvCenter.x, uvCenter.y, 0f, 0f));

        yield return AnimateRadius(maxRadius, minRadius, transitionDuration);

        Time.timeScale = 1f;

        AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName);
        while (loadOp != null && !loadOp.isDone)
        {
            yield return null;
        }

        yield return null;

        yield return AnimateRadius(minRadius, maxRadius, transitionDuration);

        if (wipeImage != null)
            wipeImage.raycastTarget = false;

        _isTransitioning = false;
    }

    private IEnumerator AnimateRadius(float from, float to, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float easedT = t * t * (3f - 2f * t);
            SetRadius(Mathf.Lerp(from, to, easedT));
            yield return null;
        }
        SetRadius(to);
    }

    private void SetRadius(float value)
    {
        if (_runtimeMaterial != null)
            _runtimeMaterial.SetFloat(RadiusProp, value);
    }
}