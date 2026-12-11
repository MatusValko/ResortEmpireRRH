using ResortEmpire.Economy;
using ResortEmpire.Services;
using UnityEngine;

namespace ResortEmpire.Vip
{
    [DisallowMultipleComponent]
    public sealed class VipFacility : MonoBehaviour
    {
        [SerializeField] private ServiceType Service;

        [SerializeField] private bool Unlocked;

        [SerializeField, Min(0)] private int UnlockReputation;

        [SerializeField, Min(0)] private int UnlockCoins;


        private bool _unlocking;

        public ServiceType Type => Service;
        public bool IsAvailable => Unlocked && isActiveAndEnabled;
        internal bool CanPurchase => enabled && !Unlocked
            && (transform.parent == null || transform.parent.gameObject.activeInHierarchy)
            && (Price > 0 || ReputationRequired > 0);
        internal int ReputationRequired => Mathf.Max(0, UnlockReputation);
        internal int Price => Mathf.Max(0, UnlockCoins);


        public void SetUnlocked(bool unlocked)
        {
            Unlocked = unlocked;
        }


        internal bool TryPurchase(long reputation, CoinWallet wallet)
        {
            if (!CanPurchase || _unlocking || reputation < ReputationRequired || wallet == null)
                return false;

            _unlocking = true;
            try
            {
                if (Price > 0 && !wallet.TrySpend(Price))
                    return false;

                SetUnlocked(true);
                gameObject.SetActive(true);
                return true;
            }
            finally
            {
                _unlocking = false;
            }
        }
    }
}
