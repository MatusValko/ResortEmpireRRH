using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ResortEmpire.UI
{
    [DisallowMultipleComponent]
    public sealed class VipResultView : MonoBehaviour
    {
        [SerializeField] private RectTransform SafeArea;

        [SerializeField] private RectTransform Window;

        [SerializeField] private TMP_Text Title;

        [SerializeField] private TMP_Text Details;

        [SerializeField] private Button ClaimButton;

        [SerializeField] private ScrollRect ResultsScroll;


        private Vector2 _authoredWindowSize;


        internal Button Claim => ClaimButton;
        internal ScrollRect Scroll => ResultsScroll;


        internal void InitializeLayout()
        {
            _authoredWindowSize = Window.sizeDelta;
        }


        internal void FitTo(RectTransform safeArea)
        {
            SafeArea.anchorMin = safeArea.anchorMin;
            SafeArea.anchorMax = safeArea.anchorMax;
            Vector2 size = safeArea.rect.size;
            Window.sizeDelta = new Vector2(Mathf.Min(_authoredWindowSize.x, Mathf.Max(0f, size.x - 48f)),
                Mathf.Min(_authoredWindowSize.y, Mathf.Max(0f, size.y - 48f)));
        }


        internal void SetContent(string title, string details)
        {
            Title.text = title;
            Details.text = details;
        }
    }
}
