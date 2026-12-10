using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// Base ScriptableObject for all authored interrogation and investigation data assets.
    /// Provides a stable identifier, data version, optional display title, and designer notes.
    /// </summary>
    public abstract class GameDataSO : ScriptableObject
    {
        [SerializeField]
        private string id;

        [SerializeField]
        private int dataVersion = 1;

        [SerializeField]
        private string displayTitle;

        [SerializeField, TextArea(2, 5)]
        private string designerNotes;

        /// <summary>
        /// Stable unique identifier persisted across asset renames and moves.
        /// </summary>
        public string Id => id;

        /// <summary>
        /// Schema/content revision number for this asset.
        /// </summary>
        public int DataVersion => dataVersion;

        /// <summary>
        /// Optional designer-facing label; falls back to asset name when unset.
        /// </summary>
        public virtual string DisplayName =>
            !string.IsNullOrWhiteSpace(displayTitle) ? displayTitle : name;

        /// <summary>
        /// Internal authoring notes not intended for player display.
        /// </summary>
        public string DesignerNotes => designerNotes;

        protected virtual void OnValidate()
        {
            if (dataVersion < 1)
            {
                dataVersion = 1;
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// Explicitly assigns the stable asset identifier from Editor tooling.
        /// Does not run automatically on every OnValidate to preserve authored stability.
        /// </summary>
        public void SetIdEditor(string newId, bool incrementVersion = false)
        {
            id = newId != null ? newId.Trim() : string.Empty;
            if (incrementVersion)
            {
                dataVersion = Mathf.Max(1, dataVersion + 1);
            }
        }

        /// <summary>
        /// Sets the optional display title from Editor tooling.
        /// </summary>
        public void SetDisplayTitleEditor(string title)
        {
            displayTitle = title;
        }

        /// <summary>
        /// Sets designer notes from Editor tooling.
        /// </summary>
        public void SetDesignerNotesEditor(string notes)
        {
            designerNotes = notes;
        }

        [ContextMenu("Generate Stable ID (If Empty)")]
        private void GenerateIdIfEmptyContextMenu()
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                Debug.Log($"[{name}] Asset already has stable ID '{id}'.", this);
                return;
            }

            UnityEditor.Undo.RecordObject(this, "Generate Stable ID");
            id = $"{GetType().Name.ToUpperInvariant()}_{System.Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant()}";
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif
    }
}
