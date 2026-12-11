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
            public TMP_Text Status;
            public Button Action;
            public TMP_Text ActionLabel;
            public Button Energy;
            public TMP_Text EnergyLabel;

            [NonSerialized] public VipRequest Request;
        }

        [Header("VIP Access")]
        [SerializeField] private Button AccessButton;
        [SerializeField] private TMP_Text AccessText;

        [Header("S6 · VIP Offer")]
        [SerializeField] private GameObject Offer;
        [SerializeField] private TMP_Text OfferDetails;
        [SerializeField] private Button AcceptButton;
        [SerializeField] private Button DeferButton;
        [SerializeField] private Button DeclineButton;

        [Header("S7 · Request Board")]
        [SerializeField] private GameObject Board;
        [SerializeField] private RectTransform BoardPanel;
        [SerializeField] private Image BoardShade;
        [SerializeField] private Button BoardCloseButton;
        [SerializeField] private TMP_Text Resources;
        [SerializeField] private TMP_Text Satisfaction;
        [SerializeField] private RectTransform SatisfactionFill;
        [SerializeField] private Button ServeAllButton;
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

            if (vip == null || Rows == null || Rows.Length != vip.Requests.Length)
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
            AcceptButton.onClick.AddListener(AcceptVip);
            DeferButton.onClick.AddListener(DeferPendingOffer);
            DeclineButton.onClick.AddListener(DeclineVip);
            BoardCloseButton.onClick.AddListener(() => SetVipExpanded(false));
            ServeAllButton.onClick.AddListener(ServeAllVip);
            FinishButton.onClick.AddListener(FinishVip);
            for (int i = 0; i < Rows.Length; i++)
            {
                VipRow row = Rows[i];
                row.Request = vip.Requests[i];
                row.Action.onClick.AddListener(() => UseVipRequest(row.Request));
                row.Energy.onClick.AddListener(() => BoostVipRequest(row.Request));
            }
        }


        internal void Hide()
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
            if (!_vip.HasOffer && !active)
            {
                _vipExpanded = false;
                _confirmVipFinish = false;
                Hide();
                return;
            }

            if (_wave.State == WaveState.WavePaused || _windows.IsWindowOpen
                || (_wave.State == WaveState.WaveActive && _vip.HasOffer))
            {
                Hide();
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
            string details = $"Nízka náročnosť · {Mathf.CeilToInt(_vip.DurationSeconds)} s";
            int materialRequests = 0;
            int missingRequired = 0;
            int missingBonus = 0;
            foreach (VipRequest request in _vip.Requests)
            {
                bool buildingAvailable = IsVipBuildingAvailable(request.Service);
                bool chefMissing = request.RequiresChef && !_vip.ChefAvailable;
                string readiness = request.RequiresChef && buildingAvailable && !chefMissing
                    ? "Budova aj šéfkuchár dostupní"
                    : DescribeVipReadiness(!buildingAvailable, chefMissing);
                string service = request.IsBonus ? $"Bonus · {ResortHud.DisplayName(request.Service)}" : ResortHud.DisplayName(request.Service);
                details += $"\n{service}: {readiness}";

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
                + $"\nOdmena: {_vip.MinimumCoins:N0} – {_vip.MaximumCoins:N0} Coins";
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
            VipResult preview = _vip.GetResultPreview();
            long energy = _economy.Energy.Balance;
            Resources.text = $"Zostáva {Mathf.CeilToInt(_vip.RemainingSeconds)} s   ·   Materials: {_vip.Materials}   ·   Energy: {energy}";
            string rating = preview.IsPerfectStay ? "Perfect Stay" : $"{preview.Stars}/5";
            decimal shownSatisfaction = decimal.Floor(preview.Satisfaction * 10m) / 10m;
            Satisfaction.text = $"Spokojnosť: {shownSatisfaction:0.#} %   ·   {rating}   ·   Odmena teraz: {preview.TotalCoins:N0} Coins";
            Vector2 fillAnchor = SatisfactionFill.anchorMax;
            fillAnchor.x = (float)preview.Satisfaction / 100f;
            SatisfactionFill.anchorMax = fillAnchor;

            bool anyReady = false;
            foreach (VipRow row in Rows)
            {
                RefreshVipRow(row, energy);
                anyReady |= row.Request.State == VipRequestState.Ready;
            }

            ServeAllButton.interactable = anyReady;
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
                status += $"\nLimit {request.QualityCap} % · {DescribeVipReadiness(request.IsMissingBuilding, request.IsMissingChef)}";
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


        private static string DescribeVipReadiness(bool missingBuilding, bool missingChef)
        {
            if (missingBuilding && missingChef)
                return "Chýba budova aj šéfkuchár";
            if (missingBuilding)
                return "Chýba budova";
            if (missingChef)
                return "Chýba šéfkuchár";

            return "Pripravené";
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


        private void ServeAllVip()
        {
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
            if (_confirmVipFinish || _vip.AllRequiredCompleted)
                _vip.TryFinish();
            else
                _confirmVipFinish = true;

            Refresh();
        }
    }
}
