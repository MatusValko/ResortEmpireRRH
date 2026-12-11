using System;

using ResortEmpire.Economy;
using ResortEmpire.Services;
using ResortEmpire.Vip;
using ResortEmpire.Waves;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ResortEmpire.UI
{
    [DisallowMultipleComponent]
    public sealed class VipHudView : MonoBehaviour
    {
        [Serializable]
        private sealed class VipRow
        {
            public TMP_Text Heading;
            public TMP_Text Status;
            public Button Action;
            public TMP_Text ActionLabel;
            public Button Energy;
            public TMP_Text EnergyLabel;

            [NonSerialized] public VipRequest Request;
            [NonSerialized] public VipStaffRole StaffRole;
        }

        [Header("VIP Access")]
        [SerializeField] private Button AccessButton;
        [SerializeField] private TMP_Text AccessText;
        [SerializeField] private Button PreparationButton;

        [Header("S6 · VIP Offer")]
        [SerializeField] private GameObject Offer;
        [SerializeField] private TMP_Text OfferHeading;
        [SerializeField] private TMP_Text OfferDetails;
        [SerializeField] private Button AcceptButton;
        [SerializeField] private Button DeferButton;
        [SerializeField] private Button DeclineButton;

        [Header("S7 · Request Board")]
        [SerializeField] private GameObject Board;
        [SerializeField] private RectTransform BoardPanel;
        [SerializeField] private Image BoardShade;
        [SerializeField] private Button BoardCloseButton;
        [SerializeField] private TMP_Text BoardHeading;
        [SerializeField] private TMP_Text Resources;
        [SerializeField] private TMP_Text Satisfaction;
        [SerializeField] private RectTransform SatisfactionFill;
        [SerializeField] private TMP_Text RatingThresholds;
        [SerializeField] private Button ServeAllButton;
        [SerializeField] private TMP_Text ServeAllLabel;
        [SerializeField] private Button FinishButton;
        [SerializeField] private TMP_Text FinishLabel;
        [SerializeField] private TMP_Text FinishHint;
        [SerializeField] private VipRow[] Rows;
        [SerializeField] private Vector2 AlongsideWaveAnchorMin = new(0.035f, 0.12f);
        [SerializeField] private Vector2 AlongsideWaveAnchorMax = new(0.74f, 0.81f);


        private ResortHud _hud;
        private LandscapeLayout _layout;
        private ResortWindows _windows;
        private WaveController _wave;
        private VipVisit _vip;
        private VipServiceRegistry _vipServices;
        private EconomyBehaviour _economy;
        private Vector2 _centeredAnchorMin;
        private Vector2 _centeredAnchorMax;
        private Vector2 _boardOffsetMin;
        private Vector2 _boardOffsetMax;
        private bool _vipExpanded;
        private bool _preparing;
        private bool _confirmVipFinish;
        private bool _vipBoardAlongsideWave;


        internal void Bind(ResortHud hud, LandscapeLayout layout, ResortWindows windows, WaveController wave,
            VipVisit vip, VipServiceRegistry vipServices, EconomyBehaviour economy)
        {
            _hud = hud;
            _layout = layout;
            _windows = windows;
            _wave = wave;
            _vipServices = vipServices;
            _economy = economy;
            Hide();

            if (vip == null || Rows == null || Rows.Length == 0)
            {
                if (vip != null)
                    Debug.LogError("Match the S7 request cards to the configured VIP requests.", this);

                return;
            }

            _vip = vip;
            _centeredAnchorMin = BoardPanel.anchorMin;
            _centeredAnchorMax = BoardPanel.anchorMax;
            _boardOffsetMin = BoardPanel.offsetMin;
            _boardOffsetMax = BoardPanel.offsetMax;

            AccessButton.onClick.AddListener(() => SetVipExpanded(!_vipExpanded));
            PreparationButton.onClick.AddListener(OpenPreparation);
            AcceptButton.onClick.AddListener(AcceptVip);
            DeferButton.onClick.AddListener(DeferPendingOffer);
            DeclineButton.onClick.AddListener(DeclineVip);
            BoardCloseButton.onClick.AddListener(CloseBoard);
            ServeAllButton.onClick.AddListener(ServeAllVip);
            FinishButton.onClick.AddListener(FinishVip);
            for (int i = 0; i < Rows.Length; i++)
            {
                VipRow row = Rows[i];
                row.Action.onClick.AddListener(() => UseRowAction(row));
                row.Energy.onClick.AddListener(() =>
                {
                    if (row.Request != null)
                        BoostVipRequest(row.Request);
                });
            }
        }


        internal void Hide()
        {
            if (PreparationButton != null)
                PreparationButton.gameObject.SetActive(false);
            HideVisit();
        }


        private void HideVisit()
        {
            if (AccessButton != null)
                AccessButton.gameObject.SetActive(false);
            if (Offer != null)
                Offer.SetActive(false);
            if (Board != null)
                Board.SetActive(false);
        }


        internal void Refresh(bool refreshDetails = true)
        {
            if (_vip == null)
                return;

            bool active = _vip.State == VipVisitState.Active;
            bool canPrepare = _vip.HasCatalog && !active && !_wave.IsSequenceComplete
                && _wave.State == WaveState.AwaitingWave && !_windows.IsWindowOpen;
            if (!canPrepare)
                _preparing = false;

            PreparationButton.gameObject.SetActive(canPrepare && !_preparing);
            if (_preparing)
            {
                AccessButton.gameObject.SetActive(false);
                Offer.SetActive(false);
                Board.SetActive(true);
                FitVipBoard();
                if (refreshDetails)
                    RefreshPreparation();

                return;
            }

            if (!_vip.HasOffer && !active)
            {
                _vipExpanded = false;
                _confirmVipFinish = false;
                HideVisit();
                return;
            }

            if (_wave.State == WaveState.WavePaused || _windows.IsWindowOpen
                || (_wave.State == WaveState.WaveActive && _vip.HasOffer))
            {
                HideVisit();
                return;
            }

            AccessButton.gameObject.SetActive(!active || !_vipExpanded);
            Offer.SetActive(_vip.HasOffer && _vipExpanded);
            Board.SetActive(active && _vipExpanded);
            if (active && _vipExpanded)
                FitVipBoard();

            if (!refreshDetails)
                return;

            AccessText.text = active ? $"VIP · {Mathf.CeilToInt(_vip.RemainingSeconds)} s" : "VIP návšteva";
            if (!_vipExpanded)
                return;

            if (active)
                RefreshVipBoard();
            else
                RefreshVipOffer();
        }


        private void RefreshVipOffer()
        {
            OfferHeading.text = _vip.GuestName;
            string details = $"{_vip.Difficulty} · {Mathf.CeilToInt(_vip.DurationSeconds)} s";
            int materialRequests = 0;
            int missingRequired = 0;
            int missingBonus = 0;
            foreach (VipRequest request in _vip.Requests)
            {
                bool buildingAvailable = IsVipBuildingAvailable(request.Service);
                bool staffMissing = !_vip.HasStaff(request.StaffRole);
                string readiness = request.StaffRole != VipStaffRole.None && buildingAvailable && !staffMissing
                    ? $"Budova + {StaffName(request.StaffRole)}"
                    : DescribeVipReadiness(!buildingAvailable, staffMissing, request.StaffRole);
                string label = request.IsBonus ? $"Bonus · {request.Name}" : request.Name;
                details += $"\n{label}: {readiness}";

                if (!request.UsesMaterials)
                    continue;

                materialRequests++;
                if (request.State != VipRequestState.Missing)
                    continue;

                if (request.IsBonus)
                    missingBonus++;
                else
                    missingRequired++;
            }

            string missing = missingRequired > 0
                ? $" · Chýba {missingRequired} pre povinné{(missingBonus > 0 ? $" a {missingBonus} pre bonus" : string.Empty)}"
                : missingBonus > 0 ? $" · Chýba {missingBonus} pre bonus" : string.Empty;
            OfferDetails.text = details + $"\nMaterials: {Math.Min(_vip.Materials, materialRequests)}/{materialRequests}{missing}"
                + $"\nOdmena: {_vip.MinimumCoins:N0} – {_vip.MaximumCoins:N0} Coins"
                + (_vip.HasCatalog ? $" · +{_vip.ReputationReward} Reputation" : string.Empty);
        }


        private void FitVipBoard()
        {
            bool alongsideWave = _wave.State == WaveState.WaveActive;
            if (_vipBoardAlongsideWave == alongsideWave)
                return;

            _vipBoardAlongsideWave = alongsideWave;
            if (BoardShade != null)
                BoardShade.enabled = !alongsideWave;
            BoardPanel.anchorMin = alongsideWave ? AlongsideWaveAnchorMin : _centeredAnchorMin;
            BoardPanel.anchorMax = alongsideWave ? AlongsideWaveAnchorMax : _centeredAnchorMax;
            BoardPanel.offsetMin = _boardOffsetMin;
            BoardPanel.offsetMax = _boardOffsetMax;
        }


        private void RefreshVipBoard()
        {
            BoardHeading.text = $"{_vip.GuestName} · VIP požiadavky";
            RatingThresholds.gameObject.SetActive(true);
            ServeAllLabel.text = "Obslúžiť všetko";
            VipResult preview = _vip.GetResultPreview();
            long energy = _economy.Energy.Balance;
            Resources.text = $"Zostáva {Mathf.CeilToInt(_vip.RemainingSeconds)} s   ·   Materials: {_vip.Materials}   ·   Energy: {energy}";
            string rating = preview.IsPerfectStay ? "Perfect Stay" : $"{preview.Stars}/5";
            decimal shownSatisfaction = decimal.Floor(preview.Satisfaction * 10m) / 10m;
            Satisfaction.text = $"Spokojnosť: {shownSatisfaction:0.#} %   ·   {rating}   ·   Odmena teraz: {preview.TotalCoins:N0} Coins";
            SetProgress((float)preview.Satisfaction / 100f);

            bool anyReady = false;
            for (int i = 0; i < Rows.Length; i++)
            {
                VipRow row = Rows[i];
                row.Request = i < _vip.Requests.Length ? _vip.Requests[i] : null;
                row.Heading.transform.parent.gameObject.SetActive(row.Request != null);
                if (row.Request == null)
                    continue;

                row.Heading.text = row.Request.IsBonus ? $"Bonus · {row.Request.Name}" : row.Request.Name;
                RefreshVipRow(row, energy);
                anyReady |= row.Request.State == VipRequestState.Ready;
            }

            ServeAllButton.interactable = anyReady;
            FinishButton.gameObject.SetActive(true);
            FinishButton.interactable = true;
            FinishLabel.text = _confirmVipFinish ? "Potvrdiť ukončenie" : "Ukončiť návštevu";
            FinishHint.text = _confirmVipFinish ? "Nevybavené povinné požiadavky získajú 0 % kvality." : string.Empty;
        }


        private void RefreshVipRow(VipRow row, long energy)
        {
            VipRequest request = row.Request;
            string status = request.State switch
            {
                VipRequestState.Missing => "Chýbajú Materials",
                VipRequestState.Ready => "Pripravené",
                VipRequestState.InProgress => $"Prebieha · {Mathf.CeilToInt(request.RemainingSeconds)} s",
                _ => $"Hotovo · {request.CompletedQuality} %"
            };
            if (request.State != VipRequestState.Completed && request.QualityCap < 100)
                status += $"\nLimit {request.QualityCap} % · {DescribeVipReadiness(request.IsMissingBuilding, request.IsMissingStaff, request.StaffRole)}";
            if (request.IsBonus)
                status += $"\nBonus: +{_vip.BonusCoins:N0} Coins";

            row.Status.text = status;
            bool missing = request.State == VipRequestState.Missing;
            bool ready = request.State == VipRequestState.Ready;
            row.Action.gameObject.SetActive(missing || ready);
            row.Action.interactable = ready || _economy.Wallet.CanAfford(_vip.MaterialRefillCoins);
            row.ActionLabel.text = missing ? $"Doplniť · {_vip.MaterialRefillCoins} Coins" : "Obslúžiť";

            row.Energy.gameObject.SetActive(request.CanBoostQuality || request.CanSpeedUp);
            row.Energy.interactable = energy >= _vip.EnergyCost;
            row.EnergyLabel.text = request.CanBoostQuality
                ? $"Zvýšiť kvalitu · {_vip.EnergyCost} Energy"
                : $"Zrýchliť · {_vip.EnergyCost} Energy";
        }


        private bool IsVipBuildingAvailable(ServiceType service)
        {
            return Array.Exists(_layout.HudDestinations, destination => destination != null
                && destination.Service == service && destination.IsAvailable)
                || (_vipServices != null && _vipServices.IsAvailable(service));
        }


        private static string DescribeVipReadiness(bool missingBuilding, bool missingStaff, VipStaffRole role)
        {
            if (missingBuilding && missingStaff)
                return $"Chýba budova aj {StaffName(role)}";
            if (missingBuilding)
                return "Chýba budova";
            if (missingStaff)
                return $"Chýba {StaffName(role)}";

            return "Pripravené";
        }


        private static string StaffName(VipStaffRole role) => role switch
        {
            VipStaffRole.Chef => "Šéfkuchár",
            VipStaffRole.Butler => "Butler",
            VipStaffRole.Captain => "Kapitán",
            _ => string.Empty
        };


        private void SetProgress(float progress)
        {
            Vector2 anchor = SatisfactionFill.anchorMax;
            anchor.x = Mathf.Clamp01(progress);
            SatisfactionFill.anchorMax = anchor;
        }


        private void OpenPreparation()
        {
            _preparing = true;
            SetVipExpanded(false);
        }


        private void CloseBoard()
        {
            _preparing = false;
            SetVipExpanded(false);
        }


        private void RefreshPreparation()
        {
            BoardHeading.text = "Príprava VIP";
            Resources.text = $"Materials: {_vip.Materials}   ·   Energy: {_economy.Energy.Balance}";
            int? next = _vip.NextReputationThreshold(_economy.Reputation);
            Satisfaction.text = next.HasValue
                ? $"Reputation: {_economy.Reputation}/{next.Value} · Ďalší VIP hosť"
                : $"Reputation: {_economy.Reputation} · Všetci VIP dostupní";
            SetProgress(next.HasValue ? (float)_economy.Reputation / next.Value : 1f);
            RatingThresholds.gameObject.SetActive(false);

            for (int i = 0; i < Rows.Length; i++)
            {
                VipRow row = Rows[i];
                row.Request = null;
                row.StaffRole = (VipStaffRole)(i + 1);
                int price = _vip.HirePrice(row.StaffRole);
                row.Heading.transform.parent.gameObject.SetActive(price > 0);
                row.Heading.text = StaffName(row.StaffRole);
                bool hired = _vip.HasStaff(row.StaffRole);
                row.Status.text = hired ? "Najato" : "K dispozícii na najatie";
                row.Action.gameObject.SetActive(!hired);
                row.Action.interactable = price > 0 && _economy.Wallet.CanAfford(price);
                row.ActionLabel.text = $"Najať · {price} Coins";
                row.Energy.gameObject.SetActive(false);
            }

            ServeAllLabel.text = $"Kúpiť Materials · {_vip.MaterialRefillCoins} Coins";
            ServeAllButton.interactable = _economy.Wallet.CanAfford(_vip.MaterialRefillCoins);

            VipFacility facility = _vipServices != null ? _vipServices.FindPurchase() : null;
            FinishButton.gameObject.SetActive(facility != null);
            FinishHint.text = facility != null
                ? $"{facility.Type} · {facility.ReputationRequired} Reputation"
                : "Tím a Materials zostávajú k dispozícii aj pre ďalších VIP.";
            if (facility != null)
            {
                FinishButton.interactable = _economy.Reputation >= facility.ReputationRequired && _economy.Wallet.CanAfford(facility.Price);
                FinishLabel.text = $"Odomknúť · {facility.Price} Coins";
            }
        }


        private void SetVipExpanded(bool expanded)
        {
            _vipExpanded = expanded;
            _confirmVipFinish = false;
            if (expanded)
                _hud.CloseBuilding();

            Refresh();
        }


        private void AcceptVip()
        {
            if (_vip.TryAccept(IsVipBuildingAvailable))
                SetVipExpanded(true);
        }


        internal void DeferPendingOffer()
        {
            if (_vip != null && _vip.TryDefer())
                SetVipExpanded(false);
        }


        private void DeclineVip()
        {
            if (_vip.TryDecline())
                SetVipExpanded(false);
        }


        private void UseVipRequest(VipRequest request)
        {
            if (request.State == VipRequestState.Missing)
                _vip.TryFix(request, _economy.Wallet);
            else
                _vip.TryStart(request);

            _confirmVipFinish = false;
            Refresh();
        }


        private void UseRowAction(VipRow row)
        {
            if (_preparing)
            {
                _vip.TryHire(row.StaffRole, _economy.Wallet);
                Refresh();
            }
            else if (row.Request != null)
                UseVipRequest(row.Request);
        }


        private void ServeAllVip()
        {
            if (_preparing)
                _vip.TryBuyMaterial(_economy.Wallet);
            else
                _vip.ServeAll();
            _confirmVipFinish = false;
            Refresh();
        }


        private void BoostVipRequest(VipRequest request)
        {
            _vip.TryBoost(request, _economy.Energy);
            _confirmVipFinish = false;
            Refresh();
        }


        private void FinishVip()
        {
            if (_preparing)
            {
                _vipServices?.FindPurchase()?.TryPurchase(_economy.Reputation, _economy.Wallet);
                Refresh();
                return;
            }

            if (_confirmVipFinish || _vip.AllRequiredCompleted)
                _vip.TryFinish();
            else
                _confirmVipFinish = true;

            Refresh();
        }
    }
}
