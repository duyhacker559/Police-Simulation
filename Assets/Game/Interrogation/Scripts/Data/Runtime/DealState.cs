using System;

namespace PoliceInterrogation
{
    /// <summary>
    /// Runtime negotiation state for a single DealSO within a case playthrough.
    /// Separates acceptance, payment, fulfillment, and reward settlement to prevent duplicates.
    /// </summary>
    [Serializable]
    public class DealState
    {
        public string DealId;
        public string NPCId;
        public DealStatus Status = DealStatus.Available;
        public string AgreedTerms;
        public int AgreedPrice;
        public bool IsPaymentProcessed;
        public bool IsFulfilled;
        public bool IsRewarded;

        public DealState()
        {
        }

        public DealState(DealSO deal)
        {
            if (deal == null) throw new ArgumentNullException(nameof(deal));
            DealId = deal.Id;
            NPCId = deal.targetNPC != null ? deal.targetNPC.Id : string.Empty;
            Status = DealStatus.Available;
            AgreedPrice = deal.initialPrice;
        }

        public void Propose(int proposedPrice, string terms = null)
        {
            Status = DealStatus.Proposed;
            AgreedPrice = proposedPrice;
            if (!string.IsNullOrWhiteSpace(terms))
            {
                AgreedTerms = terms;
            }
        }

        public void Accept(int price, string terms = null)
        {
            Status = DealStatus.Accepted;
            AgreedPrice = price;
            if (!string.IsNullOrWhiteSpace(terms))
            {
                AgreedTerms = terms;
            }
        }

        public bool TryMarkPaymentProcessed()
        {
            if (IsPaymentProcessed) return false;
            IsPaymentProcessed = true;
            return true;
        }

        public void MarkFulfilled()
        {
            IsFulfilled = true;
            if (!IsRewarded)
            {
                Status = DealStatus.Fulfilled;
            }
        }

        public bool TryMarkRewarded(bool allowUnfulfilled = false)
        {
            if (IsRewarded) return false;
            if (!allowUnfulfilled && !IsFulfilled) return false;

            IsRewarded = true;
            Status = DealStatus.Rewarded;
            return true;
        }

        public void MarkBrokenPromise()
        {
            Status = DealStatus.BrokenPromise;
        }
    }
}
