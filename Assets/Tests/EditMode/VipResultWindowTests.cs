using System;
using System.Collections;
using System.Reflection;

using NUnit.Framework;
using ResortEmpire.Buildings;
using ResortEmpire.Economy;
using ResortEmpire.Requests;
using ResortEmpire.Services;
using ResortEmpire.UI;
using ResortEmpire.Vip;
using ResortEmpire.Waves;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ResortEmpire.Tests
{
    [Category("VipIntegration")]
    public sealed class VipResultWindowTests
    {
        private enum ResultOrder { VipFirst, WaveFirst, SameFrame }


        [UnityTest]
        public IEnumerator VipFirstPausesTheWaveAndResumesAtTheSameSpeed() => CheckOrder(ResultOrder.VipFirst);


        [UnityTest]
        public IEnumerator WaveFirstPausesTheVipUntilS4IsClosed() => CheckOrder(ResultOrder.WaveFirst);


        [UnityTest]
        public IEnumerator SameFrameShowsS4ThenS8AndClaimsEachRewardOnce() => CheckOrder(ResultOrder.SameFrame);


        [UnityTest]
        public IEnumerator StartingWaveDefersTheOpenVipOfferUntilBetweenWaves()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Game");
            yield return null;

            var waves = Object.FindFirstObjectByType<WaveControllerBehaviour>();
            var windows = Object.FindFirstObjectByType<ResortWindows>();
            var hud = WindowField<VipHudView>(windows, "VipHud");
            Button access = hud.transform.Find("VIP Access").GetComponent<Button>();
            GameObject offer = hud.transform.Find("VIP Visit Card").gameObject;
            Button start = GameObject.Find("StartWaveButton").GetComponent<Button>();
            for (int i = 0; i < 3; i++)
                waves.Vip.RecordSuccessfulWave();

            yield return null;
            Assert.That(access.gameObject.activeInHierarchy, Is.True);
            access.onClick.Invoke();
            Assert.That(offer.activeInHierarchy, Is.True);
            Assert.That(start.isActiveAndEnabled && start.interactable, Is.True);
            start.onClick.Invoke();

            Assert.That(waves.Controller.State, Is.EqualTo(WaveState.WaveActive));
            Assert.That(waves.Vip.State, Is.EqualTo(VipVisitState.Deferred));
            Assert.That(access.gameObject.activeInHierarchy || offer.activeInHierarchy, Is.False);
            yield return null;
            Assert.That(access.gameObject.activeInHierarchy || offer.activeInHierarchy, Is.False);

            CompleteWaveWithOnePaidRequest(waves.Controller);
            yield return null;
            Assert.That(access.gameObject.activeInHierarchy, Is.False);
            WindowField<Button>(windows, "WindowButton").onClick.Invoke();
            yield return null;
            Assert.That(waves.Controller.State, Is.EqualTo(WaveState.AwaitingWave));
            Assert.That(waves.Vip.State, Is.EqualTo(VipVisitState.Deferred));
            Assert.That(access.gameObject.activeInHierarchy, Is.True);
            Assert.That(offer.activeInHierarchy, Is.False);
            access.onClick.Invoke();
            Assert.That(offer.activeInHierarchy, Is.True);
        }


        [UnityTest]
        public IEnumerator SecondVisitAppearsInTheSameHudAndPaysItsOwnReward()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Game");
            yield return null;

            var waves = Object.FindFirstObjectByType<WaveControllerBehaviour>();
            var windows = Object.FindFirstObjectByType<ResortWindows>();
            var economy = Object.FindFirstObjectByType<EconomyBehaviour>();
            var visit = waves.Vip;
            VipResultView complete = WindowField<VipResultView>(windows, "VipComplete");
            TMP_Text title = WindowField<TMP_Text>(complete, "Title");
            Button confirm = complete.Claim;
            GameObject overlay = complete.gameObject;
            long initialCoins = economy.Wallet.Balance;
            long totalRewards = 0;
            Assert.That(waves.VipServices, Is.Not.Null);
            Assert.That(waves.VipServices.IsRegistered(ServiceType.Relax), Is.False);
            VipHudView hud = WindowField<VipHudView>(windows, "VipHud");
            Transform access = hud.transform.Find("VIP Access");
            Transform offer = hud.transform.Find("VIP Visit Card");
            Transform board = hud.transform.Find("VIP Request Board");
            Assert.That(access.gameObject.activeSelf || offer.gameObject.activeSelf || board.gameObject.activeSelf
                || complete.gameObject.activeSelf, Is.False);

            for (int visitNumber = 0; visitNumber < 2; visitNumber++)
            {
                if (visitNumber == 1)
                {
                    // Stand in for a VIP-only facility while the ordinary pool is still unavailable.
                    VipFacility facility = new GameObject("Test VIP pool").AddComponent<VipFacility>();
                    var facilityData = new SerializedObject(facility);
                    facilityData.FindProperty("Service").intValue = (int)ServiceType.Relax;
                    facilityData.ApplyModifiedPropertiesWithoutUndo();
                    facility.SetUnlocked(true);
                    var registryData = new SerializedObject(waves.VipServices);
                    SerializedProperty facilities = registryData.FindProperty("Facilities");
                    facilities.arraySize = 1;
                    facilities.GetArrayElementAtIndex(0).objectReferenceValue = facility;
                    registryData.ApplyModifiedPropertiesWithoutUndo();
                }

                for (int i = 0; i < 3; i++)
                    visit.RecordSuccessfulWave();
                yield return null;

                Assert.That(access.gameObject.activeInHierarchy, Is.True);
                access.GetComponent<Button>().onClick.Invoke();
                Assert.That(offer.gameObject.activeInHierarchy, Is.True);
                offer.Find("Primary").GetComponent<Button>().onClick.Invoke();
                Assert.That(board.gameObject.activeInHierarchy, Is.True);
                Transform panel = board.Find("Panel");
                Assert.That(visit.Requests[0].State, Is.EqualTo(VipRequestState.Ready));
                Assert.That(visit.Materials, Is.EqualTo(1));
                Assert.That(visit.Requests[2].IsMissingBuilding, Is.EqualTo(visitNumber == 0));

                if (visitNumber == 1)
                {
                    panel.Find("Serve All").GetComponent<Button>().onClick.Invoke();
                    visit.AdvanceTime(16f);
                }

                Button finish = panel.Find("Finish").GetComponent<Button>();
                finish.onClick.Invoke();
                if (visitNumber == 0)
                    finish.onClick.Invoke();

                yield return null;
                AssertWindow(overlay, title, "Výsledok VIP návštevy", confirm);
                long reward = visit.Result.Value.TotalCoins;
                Assert.That(reward, Is.EqualTo(visitNumber == 0 ? 2000L : 3000L));
                ClaimTwice(confirm, economy.Wallet, reward);
                totalRewards += reward;
            }

            Assert.That(economy.Wallet.Balance, Is.EqualTo(initialCoins + totalRewards));
        }


        [UnityTearDown]
        public IEnumerator ExitGame()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();
        }


        private static IEnumerator CheckOrder(ResultOrder order)
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Game");
            yield return null;

            var waves = Object.FindFirstObjectByType<WaveControllerBehaviour>();
            var windows = Object.FindFirstObjectByType<ResortWindows>();
            var economy = Object.FindFirstObjectByType<EconomyBehaviour>();
            var results = Object.FindFirstObjectByType<WaveResultsBehaviour>();
            WaveController wave = waves.Controller;
            VipVisit visit = waves.Vip;
            TMP_Text title = WindowField<TMP_Text>(windows, "WindowTitle");
            Button confirm = WindowField<Button>(windows, "WindowButton");
            GameObject overlay = WindowField<GameObject>(windows, "ModalOverlay");
            VipResultView vipComplete = WindowField<VipResultView>(windows, "VipComplete");
            TMP_Text vipTitle = WindowField<TMP_Text>(vipComplete, "Title");
            long initialCoins = economy.Wallet.Balance;

            for (int i = 0; i < 3; i++)
                visit.RecordSuccessfulWave();
            Assert.That(visit.TryAccept(_ => true), Is.True);

            if (order == ResultOrder.WaveFirst)
            {
                WindowField<Button>(windows, "ResultPreviewButton").onClick.Invoke();
                Assert.That(overlay.activeSelf, Is.True);
                Assert.That(title.text, Is.EqualTo("Ukážka výsledku"));
                float previewTime = visit.RemainingSeconds;
                yield return null;
                Assert.That(visit.RemainingSeconds, Is.EqualTo(previewTime));
                confirm.onClick.Invoke();
                yield return null;
                Assert.That(visit.RemainingSeconds, Is.LessThan(previewTime));
            }

            Assert.That(wave.TryStartWave(), Is.True);
            Assert.That(wave.TrySetSpeed(5), Is.True);
            if (order != ResultOrder.WaveFirst)
                Assert.That(visit.TryFinish(), Is.True);

            if (order == ResultOrder.VipFirst)
            {
                yield return null;
                AssertWindow(vipComplete.gameObject, vipTitle, "Výsledok VIP návštevy", vipComplete.Claim);
                Assert.That(wave.State, Is.EqualTo(WaveState.WavePaused));
                double pausedAt = wave.ElapsedSeconds;
                yield return null;
                Assert.That(wave.ElapsedSeconds, Is.EqualTo(pausedAt));
                ClaimTwice(vipComplete.Claim, economy.Wallet, visit.Result.Value.TotalCoins);
                Assert.That(visit.RewardClaimed, Is.True);
                Assert.That(wave.State, Is.EqualTo(WaveState.WaveActive));
                Assert.That(wave.SpeedMultiplier, Is.EqualTo(5));
            }

            CompleteWaveWithOnePaidRequest(wave);
            Assert.That(results.Result.HasValue, Is.True);
            long waveCoins = results.Result.Value.CoinsReward;
            Assert.That(waveCoins, Is.Positive);
            yield return null;
            AssertWindow(overlay, title, "Výsledok vlny", confirm);
            if (order == ResultOrder.WaveFirst)
            {
                float s4Time = visit.RemainingSeconds;
                yield return null;
                Assert.That(visit.State, Is.EqualTo(VipVisitState.Active));
                Assert.That(visit.RemainingSeconds, Is.EqualTo(s4Time));
            }

            ClaimTwice(confirm, economy.Wallet, waveCoins);
            Assert.That(wave.State, Is.EqualTo(WaveState.AwaitingWave));
            if (order != ResultOrder.VipFirst)
            {
                Assert.That(visit.RewardClaimed, Is.False);
                if (order == ResultOrder.WaveFirst)
                    Assert.That(visit.TryFinish(), Is.True);

                yield return null;
                AssertWindow(vipComplete.gameObject, vipTitle, "Výsledok VIP návštevy", vipComplete.Claim);
                ClaimTwice(vipComplete.Claim, economy.Wallet, visit.Result.Value.TotalCoins);
            }

            Assert.That(visit.RewardClaimed, Is.True);
            Assert.That(economy.Wallet.Balance, Is.EqualTo(initialCoins + waveCoins + visit.Result.Value.TotalCoins));
            Assert.That(overlay.activeSelf, Is.False);
            Assert.That(vipComplete.gameObject.activeSelf, Is.False);
        }


        private static void CompleteWaveWithOnePaidRequest(WaveController wave)
        {
            var requests = Object.FindFirstObjectByType<RequestArrivalsBehaviour>();
            var buildings = Object.FindObjectsByType<ServiceBuildingBehaviour>(FindObjectsSortMode.None);
            ServiceBuildingBehaviour staffed = Array.Find(buildings, building =>
                building.Destination != null && building.Destination.IsAvailable && building.Building.HasWorker);
            Assert.That(staffed, Is.Not.Null);
            var arrival = new RequestArrival(long.MaxValue, wave.CurrentWaveNumber, staffed.Destination.Service, wave.ElapsedSeconds);
            Assert.That(requests.Queues.TryEnqueue(arrival), Is.True);
            staffed.Building.AdvanceTime(300f);
            Assert.That(requests.Queues.TryGetServiceRecord(arrival.Id, out RequestServiceRecord record), Is.True);
            Assert.That(record.IsCompleted, Is.True);

            // End the test wave without waiting for its full arrival schedule and departure animation.
            Assert.That(wave.TryReportProgress(new WaveProgress(wave.CurrentWaveNumber, true, 0)), Is.True);
            if (wave.State != WaveState.WaveComplete)
                Assert.That(wave.TryReportDepartureComplete(wave.CurrentWaveNumber), Is.True);

            Assert.That(wave.State, Is.EqualTo(WaveState.WaveComplete));
        }


        private static void AssertWindow(GameObject overlay, TMP_Text title, string expected, Button confirm)
        {
            Assert.That(overlay.activeSelf, Is.True);
            Assert.That(title.text, Is.EqualTo(expected));
            Assert.That(confirm.isActiveAndEnabled && confirm.interactable, Is.True);
        }


        private static void ClaimTwice(Button confirm, CoinWallet wallet, long expectedCoins)
        {
            long balance = wallet.Balance;
            confirm.onClick.Invoke();
            Assert.That(wallet.Balance, Is.EqualTo(balance + expectedCoins));
            confirm.onClick.Invoke();
            Assert.That(wallet.Balance, Is.EqualTo(balance + expectedCoins));
        }


        private static T WindowField<T>(object view, string name)
        {
            return (T)view.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(view);
        }
    }
}
