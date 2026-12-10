using System;
using System.Collections.Generic;

using ResortEmpire.Services;
using ResortEmpire.Vip;
using ResortEmpire.Waves;
using TMPro;
using UnityEngine;

namespace ResortEmpire.UI
{
    internal sealed partial class ResortHud
    {
        private sealed class VipRow
        {
            public VipRequest Request;
            public TMP_Text Status;
            public UnityEngine.UI.Button Action;
            public TMP_Text ActionLabel;
            public UnityEngine.UI.Button Energy;
            public TMP_Text EnergyLabel;
        }

        private readonly List<VipRow> _vipRows = new();
        private UnityEngine.UI.Button _vipAccess;
        private TMP_Text _vipAccessText;
        private RectTransform _vipOffer;
        private TMP_Text _vipOfferDetails;
        private RectTransform _vipBoard;
        private RectTransform _vipBoardPanel;
        private UnityEngine.UI.Image _vipBoardShade;
        private TMP_Text _vipResources;
        private TMP_Text _vipSatisfaction;
        private RectTransform _vipSatisfactionFill;
        private UnityEngine.UI.Button _vipServeAll;
        private TMP_Text _vipFinishLabel;
        private TMP_Text _vipFinishHint;
        private bool _vipExpanded;
        private bool _confirmVipFinish;
        private bool _vipBoardAlongsideWave;


        private void CreateVipUi(RectTransform area)
        {
            if (_vip == null)
                return;

            _vipAccess = Action(area, "VIP Access", "VIP návšteva", Amber, () => SetVipExpanded(!_vipExpanded), out _vipAccessText);
            AnchorVip((RectTransform)_vipAccess.transform, 120f, 238f, 54f);
            _vipOffer = Box(area, "VIP Visit Card", Panel, true);
            AnchorVip(_vipOffer, 182f, 440f, 300f);
            TMP_Text title = Text(_vipOffer, "Heading", "Travel Blogger", 32, 22, TextAlignmentOptions.MidlineLeft);
            Place(title.rectTransform, 0.04f, 0.78f, 0.96f, 0.96f);
            _vipOfferDetails = Text(_vipOffer, "Details", string.Empty, 25, 16, TextAlignmentOptions.MidlineLeft);
            Place(_vipOfferDetails.rectTransform, 0.04f, 0.26f, 0.96f, 0.77f);

            UnityEngine.UI.Button accept = Action(_vipOffer, "Primary", "Prijať", Amber, AcceptVip, out _);
            Place((RectTransform)accept.transform, 0.04f, 0.06f, 0.32f, 0.23f);
            UnityEngine.UI.Button defer = Action(_vipOffer, "Secondary", "Neskôr", Surface, DeferVip, out _);
            Place((RectTransform)defer.transform, 0.36f, 0.06f, 0.64f, 0.23f);
            UnityEngine.UI.Button decline = Action(_vipOffer, "Decline", "Odmietnuť", Surface, DeclineVip, out _);
            Place((RectTransform)decline.transform, 0.68f, 0.06f, 0.96f, 0.23f);

            CreateVipBoard(area);
            HideVip();
        }


        private void CreateVipBoard(RectTransform area)
        {
            _vipBoard = Box(area, "VIP Request Board", new Color(0f, 0f, 0f, 0.24f), false, false);
            Place(_vipBoard, 0f, 0f, 1f, 1f);
            _vipBoardShade = _vipBoard.GetComponent<UnityEngine.UI.Image>();
            RectTransform panel = _vipBoardPanel = Box(_vipBoard, "Panel", Panel, true);
            Place(panel, 0.08f, 0.08f, 0.92f, 0.92f);

            TMP_Text title = Text(panel, "Heading", "Travel Blogger · VIP požiadavky", 42, 24, TextAlignmentOptions.MidlineLeft);
            Place(title.rectTransform, 0.03f, 0.88f, 0.78f, 0.98f);
            UnityEngine.UI.Button close = Action(panel, "Close", "Zavrieť", Surface, () => SetVipExpanded(false), out _);
            Place((RectTransform)close.transform, 0.82f, 0.89f, 0.97f, 0.97f);
            _vipResources = Text(panel, "Resources", string.Empty, 28, 16, TextAlignmentOptions.MidlineLeft);
            Place(_vipResources.rectTransform, 0.03f, 0.79f, 0.97f, 0.88f);
            _vipSatisfaction = Text(panel, "Satisfaction", string.Empty, 28, 16, TextAlignmentOptions.MidlineLeft);
            Place(_vipSatisfaction.rectTransform, 0.03f, 0.71f, 0.97f, 0.79f);
            RectTransform track = Box(panel, "Satisfaction Track", Track, false, false);
            Place(track, 0.03f, 0.68f, 0.97f, 0.71f);
            _vipSatisfactionFill = Progress(track);
            TMP_Text thresholds = Text(panel, "Rating Thresholds", "2/5: 25 %   ·   3/5: 50 %   ·   4/5: 70 %   ·   5/5: 90 %   ·   Perfect Stay: 100 %",
                23, 12, TextAlignmentOptions.MidlineLeft);
            Place(thresholds.rectTransform, 0.03f, 0.61f, 0.97f, 0.68f);

            float width = 0.96f / _vip.Requests.Length;
            for (int i = 0; i < _vip.Requests.Length; i++)
            {
                VipRequest request = _vip.Requests[i];
                float left = 0.03f + i * width;
                CreateVipRow(panel, request, left, left + width - 0.02f);
            }

            _vipServeAll = Action(panel, "Serve All", "Obslúžiť všetko", Amber, ServeAllVip, out _);
            Place((RectTransform)_vipServeAll.transform, 0.03f, 0.045f, 0.24f, 0.16f);
            _vipFinishHint = Text(panel, "Finish Hint", string.Empty, 22, 14, TextAlignmentOptions.Center);
            Place(_vipFinishHint.rectTransform, 0.26f, 0.035f, 0.71f, 0.17f);
            UnityEngine.UI.Button finish = Action(panel, "Finish", "Ukončiť návštevu", Surface, FinishVip, out _vipFinishLabel);
            Place((RectTransform)finish.transform, 0.73f, 0.045f, 0.97f, 0.16f);
        }


        private void CreateVipRow(RectTransform parent, VipRequest request, float left, float right)
        {
            RectTransform card = Box(parent, request.Name, Surface);
            Place(card, left, 0.20f, right, 0.60f);
            TMP_Text heading = Text(card, "Heading", request.IsBonus ? $"Bonus · {request.Name}" : request.Name,
                32, 17, TextAlignmentOptions.MidlineLeft);
            Place(heading.rectTransform, 0.06f, 0.76f, 0.94f, 0.96f);
            var row = new VipRow { Request = request };
            row.Status = Text(card, "Status", string.Empty, 23, 15, TextAlignmentOptions.MidlineLeft);
            Place(row.Status.rectTransform, 0.06f, 0.43f, 0.94f, 0.75f);
            row.Action = Action(card, "Request Action", string.Empty, Amber, () => UseVipRequest(request), out row.ActionLabel);
            Place((RectTransform)row.Action.transform, 0.06f, 0.24f, 0.94f, 0.42f);
            row.Energy = Action(card, "Energy Action", string.Empty, Panel, () => BoostVipRequest(request), out row.EnergyLabel);
            Place((RectTransform)row.Energy.transform, 0.06f, 0.045f, 0.94f, 0.22f);
            _vipRows.Add(row);
        }


        private static void AnchorVip(RectTransform rect, float offset, float width, float height)
        {
            rect.anchorMin = Vector2.up;
            rect.anchorMax = Vector2.up;
            rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(48f, -offset);
            rect.sizeDelta = new Vector2(width, height);
        }


        private void HideVip()
        {
            if (_vip == null)
                return;

            _vipAccess.gameObject.SetActive(false);
            _vipOffer.gameObject.SetActive(false);
            _vipBoard.gameObject.SetActive(false);
        }


        private void RefreshVip(bool refreshDetails = true)
        {
            if (_vip == null)
                return;

            bool active = _vip.State == VipVisitState.Active;
            if (!_vip.HasOffer && !active)
            {
                _vipExpanded = false;
                _confirmVipFinish = false;
                HideVip();
                return;
            }

            if (_wave.State == WaveState.WavePaused || _windows.IsWindowOpen)
            {
                HideVip();
                return;
            }

            _vipAccess.gameObject.SetActive(!active || !_vipExpanded);
            _vipOffer.gameObject.SetActive(_vip.HasOffer && _vipExpanded);
            _vipBoard.gameObject.SetActive(active && _vipExpanded);
            if (active && _vipExpanded)
                FitVipBoard();

            if (!refreshDetails)
                return;

            _vipAccessText.text = active ? $"VIP · {Mathf.CeilToInt(_vip.RemainingSeconds)} s" : "VIP návšteva";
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
                string service = request.IsBonus ? $"Bonus · {DisplayName(request.Service)}" : DisplayName(request.Service);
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
            _vipOfferDetails.text = details + $"\nMaterials: {Math.Min(_vip.Materials, materialRequests)}/{materialRequests}{missing}"
                + $"\nOdmena: {_vip.MinimumCoins:N0} – {_vip.MaximumCoins:N0} Coins";
        }


        private void FitVipBoard()
        {
            bool alongsideWave = _wave.State == WaveState.WaveActive;
            if (_vipBoardAlongsideWave == alongsideWave)
                return;

            _vipBoardAlongsideWave = alongsideWave;
            _vipBoardShade.enabled = !alongsideWave;
            if (alongsideWave)
                Place(_vipBoardPanel, 0.035f, 0.12f, 0.74f, 0.81f);
            else
                Place(_vipBoardPanel, 0.08f, 0.08f, 0.92f, 0.92f);
        }


        private void RefreshVipBoard()
        {
            VipResult preview = _vip.GetResultPreview();
            long energy = _economy.Energy.Balance;
            _vipResources.text = $"Zostáva {Mathf.CeilToInt(_vip.RemainingSeconds)} s   ·   Materials: {_vip.Materials}   ·   Energy: {energy}";
            string rating = preview.IsPerfectStay ? "Perfect Stay" : $"{preview.Stars}/5";
            decimal shownSatisfaction = decimal.Floor(preview.Satisfaction * 10m) / 10m;
            _vipSatisfaction.text = $"Spokojnosť: {shownSatisfaction:0.#} %   ·   {rating}   ·   Odmena teraz: {preview.Coins + preview.BonusCoins:N0} Coins";
            SetProgress(_vipSatisfactionFill, (float)preview.Satisfaction / 100f);

            bool anyReady = false;
            foreach (VipRow row in _vipRows)
            {
                RefreshVipRow(row, energy);
                anyReady |= row.Request.State == VipRequestState.Ready;
            }

            _vipServeAll.interactable = anyReady;
            _vipFinishLabel.text = _confirmVipFinish ? "Potvrdiť ukončenie" : "Ukončiť návštevu";
            _vipFinishHint.text = _confirmVipFinish ? "Nevybavené povinné požiadavky získajú 0 % kvality." : string.Empty;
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
                && destination.Service == service && destination.IsAvailable);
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
                CloseBuilding();

            RefreshVip();
        }


        private void AcceptVip()
        {
            if (_vip.TryAccept(IsVipBuildingAvailable))
                SetVipExpanded(true);
        }


        private void DeferVip()
        {
            if (_vip.TryDefer())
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
            RefreshVip();
        }


        private void ServeAllVip()
        {
            _vip.ServeAll();
            _confirmVipFinish = false;
            RefreshVip();
        }


        private void BoostVipRequest(VipRequest request)
        {
            _vip.TryBoost(request, _economy.Energy);
            _confirmVipFinish = false;
            RefreshVip();
        }


        private void FinishVip()
        {
            if (_confirmVipFinish || _vip.AllRequiredCompleted)
                _vip.TryFinish();
            else
                _confirmVipFinish = true;

            RefreshVip();
        }
    }
}
