using System.Globalization;
using System.Text;

using ResortEmpire.Buildings;
using ResortEmpire.Economy;
using ResortEmpire.Requests;
using ResortEmpire.Vip;
using ResortEmpire.Waves;
using UnityEngine;

namespace ResortEmpire.UI
{
    [DisallowMultipleComponent]
    public sealed class ResortWindows : MonoBehaviour
    {
        [SerializeField] private WaveControllerBehaviour Waves;

        [SerializeField] private RequestArrivalsBehaviour Requests;

        [SerializeField] private WorkersManagers Workers;

        [SerializeField] private EconomyBehaviour Economy;

        [SerializeField] private WaveResultsBehaviour Results;

        [SerializeField] private GameObject ModalOverlay;

        [SerializeField] private TMPro.TMP_Text WindowTitle;

        [SerializeField] private TMPro.TMP_Text WindowText;

        [SerializeField] private UnityEngine.UI.Button WindowButton;

        [SerializeField] private TMPro.TMP_Text WindowButtonText;

        [Tooltip("Second window button. Shown only when the window offers a choice, such as an upgrade.")]
        [SerializeField] private UnityEngine.UI.Button SecondaryButton;

        [SerializeField] private TMPro.TMP_Text SecondaryButtonText;

        [SerializeField] private UnityEngine.UI.ScrollRect WindowScroll;

        [SerializeField] private UnityEngine.UI.Button ResultPreviewButton;

        [SerializeField] private UnityEngine.UI.Button AreaButton;

        [SerializeField] private VipHudView VipHud;

        [SerializeField] private VipResultView VipComplete;


        private WaveController _wave;

        private WindowMode _mode;

        private ServiceBuilding _upgradeTarget;

        private string _upgradeName;

        private bool _workerInputBlocked;

        private bool _restoreWorkerInput;

        private ResortHud _hud;


        public bool CanOpenPreviews => isActiveAndEnabled && _wave != null && _wave.State == WaveState.AwaitingWave
            && !_wave.IsSequenceComplete && !IsWindowOpen;

        public bool CanMoveWorkers => isActiveAndEnabled && _wave != null && !_wave.IsSequenceComplete && !IsWindowOpen
            && (_wave.State == WaveState.AwaitingWave || _wave.State == WaveState.WaveActive);

        internal bool IsWindowOpen => ModalOverlay.activeSelf || (VipComplete != null && VipComplete.gameObject.activeSelf);


        private void OnEnable()
        {
            if (_wave != null)
                Subscribe();
        }


        private void Start()
        {
            if (Waves == null || Waves.Controller == null || Requests == null
                || Requests.Arrivals == null || Requests.Queues == null || Workers == null
                || Workers.UI == null || Economy == null || Results == null || ModalOverlay == null || WindowTitle == null
                || WindowText == null || WindowButton == null || WindowButtonText == null
                || SecondaryButton == null || SecondaryButtonText == null || WindowScroll == null
                || ResultPreviewButton == null || AreaButton == null)
            {
                Debug.LogError($"{nameof(ResortWindows)} on '{name}': Assign initialized systems and all window references.", this);
                enabled = false;

                return;
            }

            _wave = Waves.Controller;
            if (Waves.Vip != null && (VipHud == null || VipComplete == null))
                Debug.LogError($"{nameof(ResortWindows)} on '{name}': Assign the VIP views from the scene.", this);
            if (VipComplete != null)
                VipComplete.gameObject.SetActive(false);

            LandscapeLayout layout = GetComponent<LandscapeLayout>();
            if (layout != null && layout.isActiveAndEnabled)
            {
                EnergyBoostsBehaviour boosts = FindFirstObjectByType<EnergyBoostsBehaviour>();
                layout.BindVipResultView(VipComplete);
                _hud = new ResortHud(layout, this, _wave, Waves.Vip, Waves.VipServices, VipHud, Requests, Workers, Economy,
                    boosts, WindowTitle.font);
            }
            Subscribe();
        }


        private void LateUpdate()
        {
            if (_wave == null)
                return;

            ShowPendingResult();
            ResultPreviewButton.gameObject.SetActive(CanOpenPreviews);
            AreaButton.gameObject.SetActive(CanOpenPreviews);
            UpdateWorkerInput();
            _hud?.Refresh();
        }


        private void OnDisable()
        {
            _hud?.SetEnabled(false);
            if (_wave != null)
            {
                _wave.StateChanged -= OnStateChanged;
                _wave.SequenceCompleted -= OnSequenceCompleted;
            }

            if (ResultPreviewButton != null)
            {
                ResultPreviewButton.onClick.RemoveListener(ShowResultPreview);
                ResultPreviewButton.interactable = false;
            }

            if (AreaButton != null)
            {
                AreaButton.onClick.RemoveListener(ShowNewArea);
                AreaButton.interactable = false;
            }

            if (WindowButton != null)
                WindowButton.onClick.RemoveListener(OnWindowButtonClicked);

            if (SecondaryButton != null)
                SecondaryButton.onClick.RemoveListener(CloseWindow);

            if (ModalOverlay != null)
                ModalOverlay.SetActive(false);

            if (VipComplete != null)
            {
                VipComplete.Claim.onClick.RemoveListener(OnVipClaimClicked);
                VipComplete.gameObject.SetActive(false);
            }

            Waves?.Vip?.SetPaused(false);
            Waves?.SetVipResultOpen(false);
            RestoreWorkerInput();
        }


        public void ShowUpgrade(ServiceBuilding building, string displayName)
        {
            if (!CanOpenPreviews || building == null || Economy.Wallet == null)
                return;

            if (_hud != null)
            {
                _hud.OpenBuilding(building);
                return;
            }

            _upgradeTarget = building;
            _upgradeName = displayName;
            ShowWindow("Vylepšenie budovy", GetUpgradeText(), WindowMode.Upgrade);
        }


        private void Subscribe()
        {
            _hud?.SetEnabled(true);
            ResultPreviewButton.onClick.AddListener(ShowResultPreview);
            AreaButton.onClick.AddListener(ShowNewArea);
            WindowButton.onClick.AddListener(OnWindowButtonClicked);
            if (VipComplete != null)
                VipComplete.Claim.onClick.AddListener(OnVipClaimClicked);

            SecondaryButton.onClick.AddListener(CloseWindow);
            _wave.StateChanged += OnStateChanged;
            _wave.SequenceCompleted += OnSequenceCompleted;
            ResultPreviewButton.interactable = true;
            AreaButton.interactable = true;
            OnStateChanged(_wave.State);
        }


        private void OnStateChanged(WaveState state)
        {
            if (IsWindowOpen && _mode != WindowMode.VipResult)
                CloseWindow();
        }


        private void ShowPendingResult()
        {
            if (IsWindowOpen || _wave.State == WaveState.WavePaused)
                return;

            // Read both results after RequestArrivalsBehaviour has reported this frame's wave progress.
            if (_wave.State == WaveState.WaveComplete && !_wave.IsSequenceComplete)
            {
                if (Results.Result is WaveResult waveResult && waveResult.WaveNumber == _wave.CurrentWaveNumber)
                    ShowWaveResult(waveResult);

                return;
            }

            if (VipComplete != null && Waves.Vip is { RewardClaimed: false, Result: VipResult vipResult })
                ShowVipResult(Waves.Vip, vipResult);
        }


        private void ShowWaveResult(WaveResult result)
        {
            string rating = result.Rating == WaveRating.Perfect ? "Perfect Stay" : $"{(int)result.Rating + 1}/5 hviezdičiek";
            double percent = result.Rating == WaveRating.Perfect ? 100d : System.Math.Min(99.9d, result.Satisfaction);
            ShowWindow("Výsledok vlny", $"Vlna: {result.WaveNumber}\nVybavené: {result.CompletedRequests}/{result.PlannedRequests}\n"
                + $"Spokojnosť: {percent.ToString("F1", CultureInfo.InvariantCulture)} %\nHodnotenie: {rating}\n\n"
                + $"Odmeny\nCoins: +{result.CoinsReward}\nEnergy: +{result.EnergyReward}\nResort Value: +{result.ResortValueReward}", WindowMode.WaveResult);
        }


        private void ShowVipResult(VipVisit visit, VipResult result, bool failed = false)
        {
            string rating = result.IsPerfectStay ? "Perfect Stay" : $"{result.Stars}/5 hviezdičiek";
            string review = result.Review switch
            {
                VipReview.Good => "Dobrá recenzia (+20 %)",
                VipReview.Neutral => "Neutrálna recenzia",
                _ => "Zlá recenzia (−20 %)"
            };
            decimal percent = decimal.Floor(result.Satisfaction * 10m) / 10m;
            StringBuilder details = new();
            details.AppendLine(visit.GuestName);
            details.AppendLine($"Spokojnosť: {percent.ToString("0.#", CultureInfo.InvariantCulture)} %");
            details.AppendLine($"Hodnotenie: {rating}");
            details.AppendLine(review);
            details.AppendLine().AppendLine("Požiadavky");
            foreach (VipRequest request in visit.Requests)
            {
                string status = request.State == VipRequestState.Completed ? $"{request.CompletedQuality} %" : "Nevybavené";
                string label = request.IsBonus ? $"Bonus · {request.Name}" : request.Name;
                details.AppendLine($"{label}: {status}");
            }

            details.AppendLine().AppendLine("Odmeny");
            VipAdditionalRewards extra = result.AdditionalRewards;
            if (extra.ReputationGain > 0)
                details.AppendLine($"Reputation: +{extra.ReputationGain}");
            details.AppendLine($"Coins za návštevu: +{result.Coins:N0}");
            if (result.BonusCoins > 0)
                details.AppendLine($"Bonusová požiadavka: +{result.BonusCoins:N0} Coins");
            if (result.PerfectStayBonusCoins > 0)
                details.AppendLine($"Perfect Stay: +{result.PerfectStayBonusCoins:N0} Coins");
            details.AppendLine($"Spolu: +{result.TotalCoins:N0} Coins");
            if (extra.EnergyGain > 0)
                details.AppendLine($"Energy: +{extra.EnergyGain}");
            if (extra.MaterialsGain > 0)
                details.AppendLine($"Materials: +{extra.MaterialsGain}");
            if (extra.ResortValueGain > 0)
                details.AppendLine($"Resort Value: +{extra.ResortValueGain}");
            if (failed)
                details.Append("\n\nOdmenu sa nepodarilo prevziať. Skúste znova.");

            _mode = WindowMode.VipResult;
            VipComplete.SetContent("Výsledok VIP návštevy", details.ToString());
            OpenModal(VipComplete.gameObject, VipComplete.Scroll);
        }


        private void OnSequenceCompleted()
        {
            if (IsWindowOpen && _mode != WindowMode.VipResult)
                CloseWindow();
        }


        private void ShowResultPreview()
        {
            if (CanOpenPreviews)
                ShowWindow("Ukážka výsledku", "Ukážkové údaje\n\nVlna: 1\nPožadované: 10\nVybavené: 8\nSpokojnosť: —\n\nTento náhľad nemení aktuálnu vlnu.", WindowMode.Info);
        }


        private void ShowNewArea()
        {
            if (CanOpenPreviews)
                ShowWindow("Nová oblasť", "Bazén sa otvorí po 3. vlne.\n\nBungalovy sa otvoria po 6. vlne.\n\nS každou novou budovou pribudne jeden pracovník.", WindowMode.Info);
        }


        private void ShowWindow(string title, string text, WindowMode mode)
        {
            _mode = mode;
            WindowTitle.text = title;
            WindowText.text = text;
            RefreshButtons();
            OpenModal(ModalOverlay, WindowScroll);
        }


        private void OpenModal(GameObject overlay, UnityEngine.UI.ScrollRect scroll)
        {
            _hud?.CloseBuilding();
            Waves.Vip?.SetPaused(true);
            overlay.SetActive(true);
            Waves.SetVipResultOpen(_mode == WindowMode.VipResult);
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
            UpdateWorkerInput();
        }


        private void RefreshButtons()
        {
            bool upgrade = _mode == WindowMode.Upgrade && !_upgradeTarget.IsMaxLevel;
            WindowButtonText.text = _mode switch
            {
                WindowMode.WaveResult => "Pokračovať",
                WindowMode.Upgrade when upgrade => "Vylepšiť",
                _ => "Zavrieť"
            };
            WindowButton.interactable = !upgrade || _upgradeTarget.CanAffordUpgrade(Economy.Wallet);
            SecondaryButtonText.text = "Zrušiť";
            SecondaryButton.gameObject.SetActive(upgrade);
        }


        private string GetUpgradeText()
        {
            ServiceBuilding building = _upgradeTarget;
            if (building.IsMaxLevel)
                return $"{_upgradeName}\n\nÚroveň: {building.CurrentLevel} (najvyššia)\nMiesta: {building.TotalSeats}\n\nBudova je naplno vylepšená.";

            int cost = building.NextUpgradeCost;
            long missing = cost - Economy.Wallet.Balance;
            string price = missing > 0
                ? $"Cena: {FormatCoins(cost)}\nChýba: {FormatCoins(missing)}"
                : $"Cena: {FormatCoins(cost)}";

            return $"{_upgradeName}\n\nÚroveň: {building.CurrentLevel} → {building.CurrentLevel + 1}\n"
                + $"Miesta: {building.TotalSeats} → {building.NextLevelSeats}\n\n{price}";
        }


        private static string FormatCoins(long coins)
        {
            return $"{coins.ToString("N0", CultureInfo.InvariantCulture)} mincí";
        }


        private void OnWindowButtonClicked()
        {
            switch (_mode)
            {
                case WindowMode.WaveResult:
                    if (Results.TryConfirmResult())
                        CloseWindow();
                    else if (Results.Result.HasValue)
                    {
                        ShowWaveResult(Results.Result.Value);
                        WindowText.text += "\n\nOdmeny sa nepodarilo prevziať. Skúste znova.";
                    }

                    break;

                case WindowMode.Upgrade when !_upgradeTarget.IsMaxLevel:
                    // Upgrades happen only between waves
                    if (_wave.State == WaveState.AwaitingWave && _upgradeTarget.TryUpgrade(Economy.Wallet))
                    {
                        CloseWindow();

                        return;
                    }

                    WindowText.text = GetUpgradeText();
                    RefreshButtons();

                    break;

                default:
                    CloseWindow();

                    break;
            }
        }


        private void OnVipClaimClicked()
        {
            if (_mode != WindowMode.VipResult || !VipComplete.gameObject.activeSelf)
                return;

            VipVisit visit = Waves.Vip;
            if (visit.RewardClaimed || Economy.TryClaimVipReward(visit))
                CloseWindow();
            else if (visit.Result is VipResult result)
                ShowVipResult(visit, result, failed: true);
        }


        private void CloseWindow()
        {
            _mode = WindowMode.Info;
            _upgradeTarget = null;
            ModalOverlay.SetActive(false);
            if (VipComplete != null)
                VipComplete.gameObject.SetActive(false);

            Waves.Vip?.SetPaused(false);
            Waves.SetVipResultOpen(false);
            UpdateWorkerInput();
        }


        private void UpdateWorkerInput()
        {
            if (CanMoveWorkers)
            {
                RestoreWorkerInput();

                return;
            }

            if (!_workerInputBlocked)
            {
                _restoreWorkerInput = Workers.enabled;
                Workers.enabled = false;
                _workerInputBlocked = true;
            }

            if (Workers.chosenWorker != null)
                Workers.CancelWorkerAssignment();
        }


        private void RestoreWorkerInput()
        {
            if (!_workerInputBlocked || Workers == null)
                return;

            Workers.enabled = _restoreWorkerInput;
            _workerInputBlocked = false;
        }


        private enum WindowMode
        {
            Info,
            WaveResult,
            VipResult,
            Upgrade
        }
    }
}
