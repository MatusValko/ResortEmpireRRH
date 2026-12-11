using System;

using ResortEmpire.Services;
using UnityEngine;

namespace ResortEmpire.Vip
{
    [DisallowMultipleComponent]
    public sealed class VipServiceRegistry : MonoBehaviour
    {
        [SerializeField] private VipFacility[] Facilities = Array.Empty<VipFacility>();


        public bool IsRegistered(ServiceType service)
        {
            return FindFacility(service, availableOnly: false);
        }


        public bool IsAvailable(ServiceType service)
        {
            return isActiveAndEnabled && FindFacility(service, availableOnly: true);
        }


        internal VipFacility FindPurchase()
        {
            if (!isActiveAndEnabled || Facilities == null)
                return null;

            return Array.Find(Facilities, facility => facility != null && facility.CanPurchase);
        }


        private bool FindFacility(ServiceType service, bool availableOnly)
        {
            if (Facilities == null)
                return false;

            foreach (VipFacility facility in Facilities)
            {
                if (facility != null && facility.Type == service && (!availableOnly || facility.IsAvailable))
                    return true;
            }

            return false;
        }
    }
}
