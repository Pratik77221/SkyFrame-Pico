using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>
    /// The saved plans list. It takes over the Place panel when opened: three plans to a page, each
    /// with a button to load it and one to delete it. A deleted plan can be brought back for a few seconds.
    /// </summary>
    public class SavedPlans : MonoBehaviour
    {
        public PlanStore store;
        public AlignmentController alignment;

        [Header("The two faces of the Place panel")]
        [Tooltip("Search, landmarks and their buttons: shown while the list is closed.")]
        public GameObject browseGroup;
        public GameObject savedGroup;
        public Button openButton, backButton;
        [Tooltip("The chosen look of the two tabs (Places / Saved plans).")]
        public GameObject placesTabOn, savedTabOn;

        [Header("Rows")]
        public Button[] rowButtons;
        public TMP_Text[] rowTitles, rowSubtitles;
        [Tooltip("Cyan outline on the row that is the plan on the table right now.")]
        public GameObject[] rowCurrent;
        public Button[] deleteButtons;
        public TMP_Text emptyLabel;
        [Tooltip("Says which plan was deleted, next to Undo.")]
        public TMP_Text deletedLabel;

        [Header("Paging")]
        public Button prevButton, nextButton;
        public TMP_Text pageLabel;
        [Tooltip("Takes the place of the page number for a few seconds after a plan is deleted.")]
        public Button undoButton;

        public bool IsOpen { get; private set; }
        public int Page => _page;

        int _page;

        int PerPage => rowButtons != null ? rowButtons.Length : 0;

        void Awake()
        {
            if (openButton != null) openButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Open(); });
            if (backButton != null) backButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Close(); });
            if (prevButton != null) prevButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); _page--; Refresh(); });
            if (nextButton != null) nextButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); _page++; Refresh(); });
            if (undoButton != null) undoButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); if (store != null) store.Undo(); });
            for (int i = 0; i < PerPage; i++)
            {
                int row = i;
                if (rowButtons[i] != null) rowButtons[i].onClick.AddListener(() => LoadRow(row));
                if (deleteButtons != null && i < deleteButtons.Length && deleteButtons[i] != null)
                    deleteButtons[i].onClick.AddListener(() => DeleteRow(row));
            }
            Ui.Show(savedGroup, false);
            Ui.Show(browseGroup, true);
            Tabs();
        }

        void Tabs()
        {
            Ui.Show(placesTabOn, !IsOpen);
            Ui.Show(savedTabOn, IsOpen);
        }

        void OnEnable()
        {
            if (store != null) store.Changed += Refresh;
            if (alignment != null) alignment.Updated += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            if (store != null) store.Changed -= Refresh;
            if (alignment != null) alignment.Updated -= Refresh;
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            _page = 0;
            Ui.Show(browseGroup, false);
            Ui.Show(savedGroup, true);
            Tabs();
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Ui.Show(savedGroup, false);
            Ui.Show(browseGroup, true);
            Tabs();
        }

        void LoadRow(int row)
        {
            int index = _page * PerPage + row;
            if (store == null || index >= store.Plans.Count) return;
            Sfx.Play(SfxId.Select);
            store.Load(index);
        }

        void DeleteRow(int row)
        {
            int index = _page * PerPage + row;
            if (store == null || index >= store.Plans.Count) return;
            Sfx.Play(SfxId.Tap);
            store.Delete(index);
        }

        void Refresh()
        {
            if (!IsOpen || store == null || PerPage == 0) return;
            int count = store.Plans.Count;
            int pages = Mathf.Max(1, Mathf.CeilToInt(count / (float)PerPage));
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int current = store.CurrentIndex;

            for (int i = 0; i < PerPage; i++)
            {
                int index = _page * PerPage + i;
                bool used = index < count;
                if (rowButtons[i] != null) Ui.Show(rowButtons[i].gameObject, used);
                if (deleteButtons != null && i < deleteButtons.Length && deleteButtons[i] != null) Ui.Show(deleteButtons[i].gameObject, used);
                if (!used) continue;
                SavedPlan p = store.Plans[index];
                if (rowTitles != null && i < rowTitles.Length && rowTitles[i] != null) rowTitles[i].text = p.Title;
                if (rowSubtitles != null && i < rowSubtitles.Length && rowSubtitles[i] != null) rowSubtitles[i].text = p.Subtitle;
                if (rowCurrent != null && i < rowCurrent.Length) Ui.Show(rowCurrent[i], index == current && !store.Loading);
            }

            bool undo = store.UndoAvailable;
            if (emptyLabel != null)
            {
                Ui.Show(emptyLabel.gameObject, count == 0 && (!undo || deletedLabel == null));
                if (deletedLabel == null) emptyLabel.text = undo ? "Plan deleted." : "No saved plans yet.\nUse Save on the result card.";
            }
            if (deletedLabel != null)
            {
                Ui.Show(deletedLabel.gameObject, undo);
                if (undo) deletedLabel.text = (store.DeletedTitle ?? "Plan") + " deleted.";
            }
            if (undoButton != null) Ui.Show(undoButton.gameObject, undo);
            if (pageLabel != null)
            {
                Ui.Show(pageLabel.gameObject, !undo);
                pageLabel.text = (_page + 1) + " of " + pages;
            }
            // The page row is only there when there is more than one page.
            if (prevButton != null) Ui.Show(prevButton.gameObject, pages > 1);
            if (nextButton != null) Ui.Show(nextButton.gameObject, pages > 1);
            if (pageLabel != null && pages <= 1) Ui.Show(pageLabel.gameObject, false);
            Ui.SetEnabled(prevButton, _page > 0);
            Ui.SetEnabled(nextButton, _page < pages - 1);
        }
    }
}
