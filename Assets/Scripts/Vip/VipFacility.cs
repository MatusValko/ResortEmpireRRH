using ResortEmpire.Services;
using UnityEngine;

namespace ResortEmpire.Vip
{
    [DisallowMultipleComponent]
    public sealed class VipFacility : MonoBehaviour
    {
        [SerializeField] private ServiceType Service;

        [SerializeField] private bool Unlocked;


        public ServiceType Type => Service;
        public bool IsAvailable => Unlocked && isActiveAndEnabled;


        public void SetUnlocked(bool unlocked)
        {
            Unlocked = unlocked;
        }
    }
}
