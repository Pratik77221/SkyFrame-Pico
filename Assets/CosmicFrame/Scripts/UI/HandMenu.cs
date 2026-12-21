using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace CosmicFrame
{
    /// <summary>
    /// The app menu: sound, music, the guide, moving the map, resetting the layout. It opens with the
    /// left-hand menu gesture (palm towards the face, pinch), which the headset reports as the Start
    /// button, or with the gear on the Place panel. The same gesture, or its Close button, closes it.
    ///
    /// It opens in the Place panel's own spot and takes its place while open, exactly as the calendar
    /// does: nothing jumps towards the user, nothing else hides, and the map stays usable. If the user
    /// has moved the Place panel, the menu is wherever that panel is.
    /// </summary>
    public class HandMenu : MonoBehaviour
    {
        /// <summary>
        /// Whether a menu is blocking the app. The menu no longer does (it sits in the Place panel's spot,
        /// beside the map), so this is always false; the map tools still ask.
        /// </summary>
        public static bool AnyOpen => false;

        public GameObject panel;
        [Tooltip("Unused: the menu no longer dims the app.")]
        public GameObject scrim;
        public TablePlacement placement;
        public Walkthrough walkthrough;
        public PanelLayout layout;
        [Tooltip("The panel whose spot the menu opens in (Place). The menu's top edge sits on that panel's top edge.")]
        public RectTransform anchorPanel;
        [Tooltip("Hidden while the menu is open: the panels in that spot (Place and the map controls under it).")]
        public GameObject[] hideWhileOpen;
        [Tooltip("Closed when the menu opens, since it opens in the same spot.")]
        public DatePicker calendar;

        [Header("Sound")]
        public Button sfxToggle;
        public TMP_Text sfxToggleLabel;
        public Button sfxDown, sfxUp;
        public RectTransform sfxFill;
        [Header("Music")]
        public Button musicToggle;
        public TMP_Text musicToggleLabel;
        public Button musicDown, musicUp;
        public RectTransform musicFill;
        [Header("Actions")]
        public Button tutorialButton;
        public Button moveButton, resetPanelsButton, closeButton;
        [Tooltip("Width of a level bar when full, in panel units.")]
        public float barWidth = 120f;

        [Header("Level segments (instead of a bar), level readouts and the chosen look of the On switch")]
        public Image[] sfxSegments, musicSegments;
        public TMP_Text sfxLevelLabel, musicLevelLabel;
        public GameObject sfxOn, musicOn;
        public Color segmentOn = new Color(1f, 0.776f, 0.36f), segmentOff = new Color(1f, 1f, 1f, 0.19f);

        [Header("Only when there is no anchor panel: in front of the head (metres)")]
        public float distance = 0.44f;
        public float drop = 0.10f;

        public bool IsOpen => panel != null && panel.activeSelf;
        /// <summary>Raised each time the menu opens.</summary>
        public event Action Opened;
        /// <summary>How many times the menu has been opened this session.</summary>
        public int OpenCount { get; private set; }


        void Awake()
        {
            if (sfxToggle != null) sfxToggle.onClick.AddListener(() => { AppSettings.SfxOn = !AppSettings.SfxOn; Sfx.Play(SfxId.Tap); });
            if (sfxDown != null) sfxDown.onClick.AddListener(() => { AppSettings.SfxLevel--; Sfx.Play(SfxId.Tap); });
            if (sfxUp != null) sfxUp.onClick.AddListener(() => { AppSettings.SfxOn = true; AppSettings.SfxLevel++; Sfx.Play(SfxId.Tap); });
            if (musicToggle != null) musicToggle.onClick.AddListener(() => { AppSettings.MusicOn = !AppSettings.MusicOn; Sfx.Play(SfxId.Tap); });
            if (musicDown != null) musicDown.onClick.AddListener(() => { AppSettings.MusicLevel--; Sfx.Play(SfxId.Tap); });
            if (musicUp != null) musicUp.onClick.AddListener(() => { AppSettings.MusicOn = true; AppSettings.MusicLevel++; Sfx.Play(SfxId.Tap); });
            if (tutorialButton != null) tutorialButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Close(); if (walkthrough != null) walkthrough.Begin(); });
            if (moveButton != null) moveButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Close(); if (placement != null) placement.Begin(); });
            if (resetPanelsButton != null) resetPanelsButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Close(); if (layout != null) layout.ResetWings(); });
            if (closeButton != null) closeButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Close(); });
            if (panel != null) panel.SetActive(false);
            if (scrim != null) scrim.SetActive(false);
        }

        void OnEnable()
        {
            AppSettings.Changed += Render;
            Render();
        }

        void OnDisable()
        {
            AppSettings.Changed -= Render;
            if (IsOpen) Close();
            _placedFree = false;
        }

        InputAction _menuButton;

        void OnDestroy()
        {
            if (_menuButton != null) { _menuButton.Disable(); _menuButton.Dispose(); }
        }

        void Update()
        {
            // With hands this is the left-hand menu gesture; with controllers, the menu button.
            if (_menuButton == null)
            {
                _menuButton = new InputAction("menu", InputActionType.Button);
                _menuButton.AddBinding("<XRController>{LeftHand}/menuButton");
                _menuButton.AddBinding("<XRController>{LeftHand}/menu");
                _menuButton.AddBinding("<Keyboard>/m");
                _menuButton.Enable();
            }
            if (_menuButton.WasPressedThisFrame()) Toggle();
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (panel == null || IsOpen) return;
            // Nothing to put a menu beside until the map has been placed.
            if (placement != null && !placement.Spawned) return;
            if (placement != null && placement.Placing) placement.Cancel();
            if (calendar != null && calendar.IsOpen) calendar.Close();
            if (hideWhileOpen != null) foreach (var g in hideWhileOpen) Ui.Show(g, false);
            panel.SetActive(true);
            Follow();
            Render();
            Sfx.Play(SfxId.Tap);
            OpenCount++;
            Opened?.Invoke();
        }

        public void Close()
        {
            if (panel == null || !panel.activeSelf) return;
            panel.SetActive(false);
            if (scrim != null) scrim.SetActive(false);
            // The calendar hides the same panels while it is open; they come back when it closes.
            bool calendarOpen = calendar != null && calendar.IsOpen;
            if (hideWhileOpen != null && !calendarOpen) foreach (var g in hideWhileOpen) Ui.Show(g, true);
        }

        void LateUpdate()
        {
            if (IsOpen) Follow();
        }

        /// <summary>
        /// Keeps the menu in the Place panel's spot: same facing and size, top edges together. It follows
        /// that panel if the user carries the group somewhere else.
        /// </summary>
        void Follow()
        {
            var rt = (RectTransform)panel.transform;
            if (anchorPanel != null)
            {
                Vector3 top = anchorPanel.position + anchorPanel.up * (anchorPanel.rect.height * 0.5f * anchorPanel.lossyScale.y);
                rt.rotation = anchorPanel.rotation;
                rt.localScale = Vector3.one * (anchorPanel.lossyScale.x / Mathf.Max(1e-6f, rt.parent != null ? rt.parent.lossyScale.x : 1f));
                rt.position = top - anchorPanel.up * (rt.rect.height * 0.5f * rt.lossyScale.y);
                return;
            }
            // No anchor: straight ahead of the user, a little below eye level (once, when it opens).
            var cam = Camera.main;
            if (cam == null || _placedFree) return;
            _placedFree = true;
            Transform head = cam.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            Vector3 at = head.position + fwd.normalized * distance + Vector3.down * drop;
            rt.SetPositionAndRotation(at, Quaternion.LookRotation(at - head.position, Vector3.up));
        }

        bool _placedFree;

        void Render()
        {
            if (sfxToggleLabel != null) sfxToggleLabel.text = AppSettings.SfxOn ? "On" : "Off";
            if (musicToggleLabel != null) musicToggleLabel.text = AppSettings.MusicOn ? "On" : "Off";
            Bar(sfxFill, AppSettings.SfxOn ? AppSettings.SfxLevel : 0);
            Bar(musicFill, AppSettings.MusicOn ? AppSettings.MusicLevel : 0);
            Segments(sfxSegments, sfxLevelLabel, AppSettings.SfxOn, AppSettings.SfxLevel);
            Segments(musicSegments, musicLevelLabel, AppSettings.MusicOn, AppSettings.MusicLevel);
            Ui.Show(sfxOn, AppSettings.SfxOn);
            Ui.Show(musicOn, AppSettings.MusicOn);
            Ui.SetEnabled(sfxDown, AppSettings.SfxOn && AppSettings.SfxLevel > 0);
            Ui.SetEnabled(sfxUp, AppSettings.SfxLevel < AppSettings.MaxLevel || !AppSettings.SfxOn);
            Ui.SetEnabled(musicDown, AppSettings.MusicOn && AppSettings.MusicLevel > 0);
            Ui.SetEnabled(musicUp, AppSettings.MusicLevel < AppSettings.MaxLevel || !AppSettings.MusicOn);
        }

        void Segments(Image[] segments, TMP_Text label, bool on, int level)
        {
            int lit = on ? level : 0;
            if (segments != null)
                for (int i = 0; i < segments.Length; i++)
                    if (segments[i] != null) segments[i].color = i < lit ? segmentOn : segmentOff;
            if (label != null) label.text = on ? level + " / " + AppSettings.MaxLevel : "Off";
        }

        void Bar(RectTransform fill, int level)
        {
            if (fill == null) return;
            fill.gameObject.SetActive(level > 0);
            float w = barWidth * level / AppSettings.MaxLevel;
            fill.sizeDelta = new Vector2(Mathf.Max(fill.sizeDelta.y, w), fill.sizeDelta.y);
        }
    }
}
