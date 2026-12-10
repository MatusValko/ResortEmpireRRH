using UnityEngine;

namespace ResortEmpire.Vip
{
    [CreateAssetMenu(fileName = "VipVisitSettings", menuName = "Resort Empire/VIP Visit Settings")]
    public sealed class VipVisitSettings : ScriptableObject
    {
        [SerializeField, Min(1)] private int SuccessfulWavesRequired = 3;

        [SerializeField, Min(1f)] private float DurationSeconds = 90f;

        [SerializeField, Min(0)] private int BaseCoins = 2500;


        internal VipVisit CreateVisit()
        {
            float duration = float.IsFinite(DurationSeconds) ? Mathf.Max(1f, DurationSeconds) : 1f;
            return new VipVisit(Mathf.Max(1, SuccessfulWavesRequired), duration, Mathf.Max(0, BaseCoins));
        }
    }
}
