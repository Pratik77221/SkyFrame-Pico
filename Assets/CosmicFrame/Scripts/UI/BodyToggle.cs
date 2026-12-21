using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>Sun / Moon switch: which body the alignment is worked out for.</summary>
    public class BodyToggle : MonoBehaviour
    {
        public AlignmentController alignment;
        public Button sunButton, moonButton;
        [Tooltip("Tinted fill and cyan outline shown behind the selected segment.")]
        public GameObject sunSelected, moonSelected;
        public TMP_Text sunLabel, moonLabel;

        void Awake()
        {
            sunButton.onClick.AddListener(() => Pick(SkyBody.Sun));
            moonButton.onClick.AddListener(() => Pick(SkyBody.Moon));
        }

        void OnEnable()
        {
            alignment.Updated += Refresh;
            Refresh();
        }

        void OnDisable() => alignment.Updated -= Refresh;

        void Pick(SkyBody b)
        {
            Sfx.Play(SfxId.Tap);
            alignment.SetBody(b);
            Refresh();
        }

        void Refresh()
        {
            bool sun = alignment.body == SkyBody.Sun;
            if (sunSelected.activeSelf != sun) sunSelected.SetActive(sun);
            if (moonSelected.activeSelf == sun) moonSelected.SetActive(!sun);
            if (sunLabel != null) sunLabel.fontStyle = sun ? FontStyles.Bold : FontStyles.Normal;
            if (moonLabel != null) moonLabel.fontStyle = sun ? FontStyles.Normal : FontStyles.Bold;
        }
    }
}
