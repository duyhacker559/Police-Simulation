using System;
using TMPro;
using UnityEngine;

namespace PoliceInterrogation.UI
{
    /// <summary>
    /// Row widget inside the Canvas state simulator representing one DealSO item.
    /// </summary>
    public sealed class RAGTestDealRowUI : MonoBehaviour
    {
        public TMP_Text statusText;
        public UnityEngine.UI.Button acceptButton;
        public UnityEngine.UI.Button fulfillButton;

        private DealSO _deal;
        private Action<DealSO> _onAccept;
        private Action<string> _onFulfill;

        public void Bind(DealSO deal, Action<DealSO> onAccept, Action<string> onFulfill)
        {
            _deal = deal;
            _onAccept = onAccept;
            _onFulfill = onFulfill;

            if (acceptButton != null)
            {
                acceptButton.onClick.RemoveAllListeners();
                acceptButton.onClick.AddListener(() => _onAccept?.Invoke(_deal));
            }

            if (fulfillButton != null)
            {
                fulfillButton.onClick.RemoveAllListeners();
                fulfillButton.onClick.AddListener(() =>
                {
                    if (_deal != null) _onFulfill?.Invoke(_deal.Id);
                });
            }
        }

        public void Refresh(DealStatus status)
        {
            if (statusText != null && _deal != null)
            {
                statusText.text = $"{_deal.Id} [{status}]";
            }
        }
    }
}
