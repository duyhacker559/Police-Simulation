using System;
using TMPro;
using UnityEngine;

namespace PoliceInterrogation.UI
{
    /// <summary>
    /// Row widget inside the Canvas state simulator representing one EvidenceSO item.
    /// </summary>
    public sealed class RAGTestEvidenceRowUI : MonoBehaviour
    {
        public UnityEngine.UI.Toggle ownedToggle;
        public TMP_Text labelText;
        public UnityEngine.UI.Button presentButton;
        public TMP_Text presentButtonText;
        public UnityEngine.UI.Button analyzeButton;
        public TMP_Text analyzeButtonText;

        private string _evidenceId;
        private Action<string, bool> _onOwnedChanged;
        private Action<string> _onPresentClicked;
        private Action<string> _onAnalyzeClicked;

        public void Bind(
            string evidenceId,
            string title,
            bool supportsAnalysisStage,
            Action<string, bool> onOwnedChanged,
            Action<string> onPresentClicked,
            Action<string> onAnalyzeClicked)
        {
            _evidenceId = evidenceId;
            _onOwnedChanged = onOwnedChanged;
            _onPresentClicked = onPresentClicked;
            _onAnalyzeClicked = onAnalyzeClicked;

            if (labelText != null) labelText.text = $"{evidenceId}: {title}";

            if (ownedToggle != null)
            {
                ownedToggle.onValueChanged.RemoveAllListeners();
                ownedToggle.onValueChanged.AddListener(val => _onOwnedChanged?.Invoke(_evidenceId, val));
            }

            if (presentButton != null)
            {
                presentButton.onClick.RemoveAllListeners();
                presentButton.onClick.AddListener(() => _onPresentClicked?.Invoke(_evidenceId));
            }

            if (analyzeButton != null)
            {
                analyzeButton.gameObject.SetActive(supportsAnalysisStage);
                analyzeButton.onClick.RemoveAllListeners();
                analyzeButton.onClick.AddListener(() => _onAnalyzeClicked?.Invoke(_evidenceId));
            }
        }

        public void Refresh(bool owned, bool presented, bool analyzed, bool supportsAnalysisStage)
        {
            if (ownedToggle != null) ownedToggle.SetIsOnWithoutNotify(owned);

            if (presentButton != null) presentButton.interactable = owned && !presented;
            if (presentButtonText != null) presentButtonText.text = presented ? "Presented" : "Present";

            if (analyzeButton != null)
            {
                analyzeButton.gameObject.SetActive(supportsAnalysisStage);
                analyzeButton.interactable = owned && !analyzed;
            }
            if (analyzeButtonText != null)
            {
                analyzeButtonText.text = analyzed ? "Analyzed" : "Analyze";
            }
        }
    }
}
