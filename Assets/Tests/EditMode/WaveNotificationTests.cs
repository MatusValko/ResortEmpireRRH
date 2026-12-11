using System;
using System.Collections;
using System.Linq;
using System.Reflection;

using NUnit.Framework;
using ResortEmpire.Buildings;
using ResortEmpire.Economy;
using ResortEmpire.Requests;
using ResortEmpire.UI;
using ResortEmpire.Waves;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ResortEmpire.Tests
{
    public sealed class WaveNotificationTests
    {
        private enum Response { Move, Boost, Ignore, IgnoreWithExistingQueue }


        [UnityTest]
        public IEnumerator ExpiringSuddenRushRestoresTheQueueAlert() => RunNotificationScenario(Response.IgnoreWithExistingQueue);


        [UnityTest]
        public IEnumerator TappingAStaffedBuildingClosesSuddenRushWithZeroEnergy() => RunNotificationScenario(Response.Move);


        [UnityTest]
        public IEnumerator RightPanelBoostClosesSuddenRushAfterEnergyIsSpent() => RunNotificationScenario(Response.Boost);


        [UnityTest]
        public IEnumerator IgnoringSuddenRushStillCompletesAndRewardsTheWave() => RunNotificationScenario(Response.Ignore);


        private static IEnumerator RunNotificationScenario(Response response)
        {
            yield return new EnterPlayMode();

            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            var startField = typeof(WaveCatalog).GetField("SuddenRushStartSeconds", privateInstance);
            WaveCatalog catalog = null;
            EconomyCatalog alertCatalog = null;
            void StartAtSecondWave(Scene scene, LoadSceneMode mode)
            {
                var waves = Object.FindFirstObjectByType<WaveControllerBehaviour>();
                var catalogField = typeof(WaveControllerBehaviour).GetField("Catalog", privateInstance);
                catalog = Object.Instantiate((WaveCatalog)catalogField.GetValue(waves));
                if (response is Response.IgnoreWithExistingQueue or Response.Boost)
                {
                    startField.SetValue(catalog, float.MaxValue);
                    var boosts = Object.FindFirstObjectByType<EnergyBoostsBehaviour>();
                    var boostCatalogField = typeof(EnergyBoostsBehaviour).GetField("Catalog", privateInstance);
                    alertCatalog = Object.Instantiate((EconomyCatalog)boostCatalogField.GetValue(boosts));
                    typeof(EconomyCatalog).GetField("BoostQueueThreshold", privateInstance).SetValue(alertCatalog, 0);
                    boostCatalogField.SetValue(boosts, alertCatalog);
                }
                catalogField.SetValue(waves, catalog);
                typeof(WaveControllerBehaviour).GetProperty(nameof(WaveControllerBehaviour.Controller))
                    .SetValue(waves, new WaveController(catalog, 2));
            }

            float previousCaptureDelta = Time.captureDeltaTime;
            try
            {
                SceneManager.sceneLoaded += StartAtSecondWave;
                yield return SceneManager.LoadSceneAsync("Game");
                SceneManager.sceneLoaded -= StartAtSecondWave;
                yield return null;

                Time.captureDeltaTime = 0.02f;
                var wave = Object.FindFirstObjectByType<WaveControllerBehaviour>().Controller;
                var requests = Object.FindFirstObjectByType<RequestArrivalsBehaviour>();
                double rushEndsAt = 0d;
                requests.SuddenRushStarted += (_, _, duration) => rushEndsAt = wave.ElapsedSeconds + duration;
                var workers = Object.FindFirstObjectByType<WorkersManagers>();
                var target = workers.GetAvailableBuilding();
                Assert.That(target, Is.Not.Null);

                var economy = Object.FindFirstObjectByType<EconomyBehaviour>();
                var energy = economy.Energy;
                if (energy.Balance > 0) Assert.That(energy.TrySpend(energy.Balance), Is.True);
                var area = Object.FindFirstObjectByType<LandscapeLayout>().HudArea;
                var card = (RectTransform)area.Find("Wave Notification");
                var title = card.Find("Title").GetComponent<TMP_Text>();
                var pause = area.Find("Active Wave HUD/Pause").GetComponent<Button>();
                var (buildingName, buildingLocation) = target.Destination.Service switch
                {
                    Services.ServiceType.Rooms => ("Recepcia", "na recepcii"),
                    Services.ServiceType.Food => ("Reštaurácia", "v reštaurácii"),
                    _ => ("Beach Bar", "v bare Beach Bar")
                };
                var boost = area.Find($"Active Wave HUD/Building Cards/{buildingName} Card/Energy").GetComponent<Button>();
                var legacy = area.Find("OverloadAlert").GetComponent<OverloadAlertView>();
                Assert.That(legacy.isActiveAndEnabled, Is.False);
                Assert.That(card.GetComponentsInChildren<Button>(true), Is.Empty);
                Assert.That(card.GetComponentsInChildren<Graphic>(true).All(graphic => !graphic.raycastTarget), Is.True);

                Assert.That(wave.TryStartWave(), Is.True);
                Assert.That(wave.TrySetSpeed(5), Is.True);
                if (response is Response.IgnoreWithExistingQueue or Response.Boost)
                {
                    for (int frame = 0; frame < 3600 && !(card.gameObject.activeSelf && boost.gameObject.activeInHierarchy); frame++)
                        yield return null;

                    Assert.That(card.gameObject.activeSelf, Is.True);
                    Assert.That(title.text, Does.StartWith("Rad "));
                    startField.SetValue(catalog, (float)wave.ElapsedSeconds);
                }
                else
                {
                    for (int frame = 0; frame < 600 && wave.ElapsedSeconds < 44d; frame++)
                        yield return null;

                    Assert.That(wave.ElapsedSeconds, Is.InRange(44d, 45d));
                    yield return CheckPause(pause, wave, requests, card);
                    Assert.That(requests.Arrivals.TotalPlanned, Is.EqualTo(38));
                }

                for (int frame = 0; frame < 60 && !title.text.StartsWith("Náhly nával", StringComparison.Ordinal); frame++)
                    yield return null;

                Assert.That(title.text, Is.EqualTo($"Náhly nával {buildingLocation}!"));
                double noticeShownAt = Time.realtimeSinceStartupAsDouble;
                Assert.That(wave.State, Is.EqualTo(WaveState.WaveActive));
                Assert.That(requests.Arrivals.TotalPlanned, Is.EqualTo(44));
                yield return CheckPause(pause, wave, requests, card);
                Assert.That(card.gameObject.activeSelf, Is.True);
                Assert.That(title.text, Does.StartWith("Náhly nával"));

                Vector2 originalSize = area.sizeDelta;
                foreach (float width in new[] { 1280f, 640f })
                {
                    area.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Assert.That(card.rect.width, Is.GreaterThan(0));
                    Assert.That(card.anchoredPosition.x + card.rect.width, Is.LessThan(area.rect.width));
                    foreach (TMP_Text label in card.GetComponentsInChildren<TMP_Text>())
                    {
                        label.ForceMeshUpdate();
                        Assert.That(label.isTextOverflowing, Is.False, $"'{label.text}' overflows at width {width}.");
                    }
                }
                area.sizeDelta = originalSize;

                switch (response)
                {
                    case Response.Move:
                        var donor = Object.FindObjectsByType<ServiceBuildingBehaviour>(FindObjectsSortMode.None)
                            .First(building => building.assignedWorker != null);
                        typeof(WorkersManagers).GetMethod("TapBuilding", privateInstance).Invoke(workers, new object[] { donor });

                        Assert.That(card.gameObject.activeSelf, Is.False);
                        for (int frame = 0; frame < 600 && target.assignedWorker == null; frame++)
                            yield return null;

                        Assert.That(target.assignedWorker, Is.Not.Null);
                        Assert.That(energy.Balance, Is.Zero);
                        break;

                    case Response.Boost:
                        for (int frame = 0; frame < 120 && !(boost.gameObject.activeInHierarchy && boost.interactable); frame++)
                            yield return null;

                        Assert.That(title.text, Does.StartWith("Náhly nával"));
                        Assert.That(boost.interactable, Is.True);
                        Assert.That(boost.GetComponentInChildren<TMP_Text>().text, Does.StartWith("Reklama +"));
                        boost.onClick.Invoke();
                        yield return null;
                        Assert.That(energy.Balance, Is.GreaterThan(0));
                        Assert.That(card.gameObject.activeSelf, Is.True);
                        Assert.That(title.text, Does.StartWith("Náhly nával"));
                        Assert.That(boost.GetComponentInChildren<TMP_Text>().text, Does.StartWith("Zrýchliť"));
                        boost.onClick.Invoke();
                        Assert.That(energy.Balance, Is.Zero);
                        Assert.That(card.gameObject.activeSelf, Is.False);
                        var boosts = Object.FindFirstObjectByType<EnergyBoostsBehaviour>();
                        Assert.That(boosts.GetRemainingSeconds(target), Is.GreaterThan(0));
                        break;

                    default:
                        Assert.That(requests.Arrivals.TotalGenerated, Is.LessThan(44));
                        for (int frame = 0; frame < 600 && wave.ElapsedSeconds < rushEndsAt; frame++)
                            yield return null;

                        Assert.That(wave.ElapsedSeconds, Is.GreaterThanOrEqualTo(rushEndsAt));
                        // Keep the accelerated test wave active while the real-time display minimum elapses.
                        Time.captureDeltaTime = 0.0001f;
                        double deadline = noticeShownAt + 12d;
                        while (Time.realtimeSinceStartupAsDouble < deadline && card.gameObject.activeSelf
                            && title.text.StartsWith("Náhly nával", StringComparison.Ordinal))
                            yield return null;

                        Time.captureDeltaTime = 0.02f;
                        Assert.That(card.gameObject.activeSelf && title.text.StartsWith("Náhly nával", StringComparison.Ordinal), Is.False);
                        Assert.That(Time.realtimeSinceStartupAsDouble - noticeShownAt, Is.GreaterThanOrEqualTo(4.9d));
                        if (response == Response.IgnoreWithExistingQueue)
                        {
                            Assert.That(card.gameObject.activeSelf, Is.True);
                            Assert.That(title.text, Does.StartWith("Rad "));
                        }

                        Assert.That(requests.Arrivals.TotalPlanned, Is.EqualTo(44));
                        break;
                }

                for (int frame = 0; frame < 9000 && wave.State != WaveState.WaveComplete; frame++)
                    yield return null;

                Assert.That(wave.State, Is.EqualTo(WaveState.WaveComplete));
                Assert.That(legacy.isActiveAndEnabled, Is.False);
                CheckResultAndClaimReward(response, economy, requests, wave);
            }
            finally
            {
                SceneManager.sceneLoaded -= StartAtSecondWave;
                Time.captureDeltaTime = previousCaptureDelta;
                if (catalog != null) Object.Destroy(catalog);
                if (alertCatalog != null) Object.Destroy(alertCatalog);
            }

            yield return new ExitPlayMode();
        }


        private static IEnumerator CheckPause(Button pause, WaveController wave, RequestArrivalsBehaviour requests, RectTransform card)
        {
            double elapsed = wave.ElapsedSeconds;
            long generated = requests.Arrivals.TotalGenerated;
            pause.onClick.Invoke();
            Assert.That(wave.State, Is.EqualTo(WaveState.WavePaused));
            for (int frame = 0; frame < 8; frame++)
                yield return null;

            Assert.That(wave.ElapsedSeconds, Is.EqualTo(elapsed));
            Assert.That(requests.Arrivals.TotalGenerated, Is.EqualTo(generated));
            Assert.That(card.gameObject.activeSelf, Is.False);
            pause.onClick.Invoke();
            Assert.That(wave.State, Is.EqualTo(WaveState.WaveActive));
            yield return null;
        }


        private static void CheckResultAndClaimReward(Response response, EconomyBehaviour economy,
            RequestArrivalsBehaviour requests, WaveController wave)
        {
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            var results = Object.FindFirstObjectByType<WaveResultsBehaviour>();
            Assert.That(results.Result.HasValue, Is.True);
            WaveResult result = results.Result.Value;
            Assert.That(result.WaveNumber, Is.EqualTo(2));
            Assert.That(result.PlannedRequests, Is.EqualTo(44));
            Assert.That(result.CompletedRequests, Is.EqualTo(44));

            var ratingCatalog = (WaveRatingCatalog)typeof(WaveResultsBehaviour).GetField("Catalog", privateInstance).GetValue(results);
            var rewardCatalog = (EconomyCatalog)typeof(EconomyBehaviour).GetField("Catalog", privateInstance).GetValue(economy);
            WaveSatisfaction replay = new(ratingCatalog);
            long baseCoins = 0;
            foreach (RequestServiceRecord record in requests.Queues.GetCompletedRecords())
            {
                replay.AddCompletedRequest(record);
                baseCoins += rewardCatalog.GetReward(record.Queued.Request.Service);
            }

            Assert.That(result.Satisfaction, Is.EqualTo(replay.Satisfaction).Within(0.0001));
            Assert.That(result.Rating, Is.EqualTo(replay.Rating));
            Assert.That(result.CoinsReward, Is.EqualTo(rewardCatalog.ApplyRating(baseCoins, result.Rating)));
            Assert.That(result.EnergyReward, Is.EqualTo(rewardCatalog.GetEnergyReward(result.Rating)));
            Assert.That(result.ResortValueReward, Is.EqualTo(rewardCatalog.GetResortValueReward(result.Rating)));

            long coins = economy.Wallet.Balance;
            long energy = economy.Energy.Balance;
            long resortValue = economy.ResortValue;
            var windows = Object.FindFirstObjectByType<ResortWindows>();
            var confirm = (Button)typeof(ResortWindows).GetField("WindowButton", privateInstance).GetValue(windows);
            Assert.That(confirm.gameObject.activeInHierarchy && confirm.interactable, Is.True);
            confirm.onClick.Invoke();
            Assert.That(wave.CurrentWaveNumber, Is.EqualTo(3));
            Assert.That(results.TryConfirmResult(), Is.False);
            Assert.That(economy.Wallet.Balance, Is.EqualTo(coins + result.CoinsReward));
            Assert.That(economy.Energy.Balance, Is.EqualTo(energy + result.EnergyReward));
            Assert.That(economy.ResortValue, Is.EqualTo(resortValue + result.ResortValueReward));
            Debug.Log($"Sudden Rush check [{response}]: {result.Rating}, {result.Satisfaction:F1}% satisfaction, "
                + $"{result.CoinsReward} coins, {result.EnergyReward} Energy, {result.ResortValueReward} Resort Value.");
        }
    }
}
