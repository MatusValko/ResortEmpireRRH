using System;
using System.Collections;
using System.IO;
using System.Reflection;

using NUnit.Framework;
using ResortEmpire.Buildings;
using ResortEmpire.Economy;
using ResortEmpire.Requests;
using ResortEmpire.Waves;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ResortEmpire.Tests
{
    public sealed class ProgressSessionTests
    {
        [UnityTest]
        public IEnumerator PurchasesActiveWaveAndResultsSurviveSceneRestart()
        {
            yield return new EnterPlayMode();
            string directory = Path.Combine(Path.GetTempPath(), "ResortProgressSession-" + Guid.NewGuid().ToString("N"));
            float previousDelta = Time.captureDeltaTime;
            try
            {
                yield return SceneManager.LoadSceneAsync("Game");
                yield return null;

                WaveControllerBehaviour waves = ConnectProgress(directory);
                EconomyBehaviour economy = Object.FindAnyObjectByType<EconomyBehaviour>();
                ServiceBuildingBehaviour building = Array.Find(Object.FindObjectsByType<ServiceBuildingBehaviour>(),
                    item => item.Building.IsUnlocked && !item.Building.IsMaxLevel);
                Assert.That(building, Is.Not.Null);
                var service = building.Destination.Service;
                Assert.That(economy.Wallet.TryAdd(20000), Is.True);
                Assert.That(economy.TryUpgrade(building.Building), Is.True);
                long purchasedBalance = economy.Wallet.Balance;
                int purchasedLevel = building.Building.CurrentLevel;

                yield return SceneManager.LoadSceneAsync("Game");
                yield return null;
                waves = ConnectProgress(directory);
                economy = Object.FindAnyObjectByType<EconomyBehaviour>();
                building = Array.Find(Object.FindObjectsByType<ServiceBuildingBehaviour>(), item => item.Destination.Service == service);
                Assert.That(economy.Wallet.Balance, Is.EqualTo(purchasedBalance));
                Assert.That(building.Building.CurrentLevel, Is.EqualTo(purchasedLevel));

                WaveController wave = waves.Controller;
                RequestArrivalsBehaviour requests = Object.FindAnyObjectByType<RequestArrivalsBehaviour>();
                Time.captureDeltaTime = 0.02f;
                Assert.That(wave.TryStartWave(), Is.True);
                Assert.That(wave.TrySetSpeed(5), Is.True);
                for (int frame = 0; frame < 900 && wave.ElapsedSeconds < 35d; frame++)
                    yield return null;

                Assert.That(requests.Arrivals.TotalGenerated, Is.Positive);
                waves.SendMessage("OnApplicationPause", true);
                Assert.That(wave.State, Is.EqualTo(WaveState.WavePaused));
                double savedTime = wave.ElapsedSeconds;
                long generated = requests.Arrivals.TotalGenerated;
                long unfinished = requests.Queues.TotalUnfinished;
                long energy = economy.Energy.Balance;
                yield return null;

                yield return SceneManager.LoadSceneAsync("Game");
                yield return null;
                waves = ConnectProgress(directory);
                wave = waves.Controller;
                requests = Object.FindAnyObjectByType<RequestArrivalsBehaviour>();
                economy = Object.FindAnyObjectByType<EconomyBehaviour>();
                Assert.That(wave.State, Is.EqualTo(WaveState.WaveActive));
                Assert.That(wave.ElapsedSeconds, Is.EqualTo(savedTime));
                Assert.That(requests.Arrivals.TotalGenerated, Is.EqualTo(generated));
                Assert.That(requests.Queues.TotalUnfinished, Is.EqualTo(unfinished));
                Assert.That(economy.Energy.Balance, Is.EqualTo(energy));

                for (int frame = 0; frame < 6000 && wave.State != WaveState.WaveComplete; frame++)
                    yield return null;

                Assert.That(wave.State, Is.EqualTo(WaveState.WaveComplete));
                yield return null;
                yield return SceneManager.LoadSceneAsync("Game");
                yield return null;
                waves = ConnectProgress(directory);
                economy = Object.FindAnyObjectByType<EconomyBehaviour>();
                WaveResultsBehaviour result = Object.FindAnyObjectByType<WaveResultsBehaviour>();
                Assert.That(waves.Controller.State, Is.EqualTo(WaveState.WaveComplete));
                Assert.That(result.Result.HasValue, Is.True);
                long awardedBalance = economy.Wallet.Balance + result.Result.Value.CoinsReward;
                Assert.That(result.TryConfirmResult(), Is.True);
                Assert.That(economy.Wallet.Balance, Is.EqualTo(awardedBalance));

                yield return SceneManager.LoadSceneAsync("Game");
                yield return null;
                waves = ConnectProgress(directory);
                economy = Object.FindAnyObjectByType<EconomyBehaviour>();
                result = Object.FindAnyObjectByType<WaveResultsBehaviour>();
                Assert.That(waves.Controller.CurrentWaveNumber, Is.EqualTo(2));
                Assert.That(economy.Wallet.Balance, Is.EqualTo(awardedBalance));
                Assert.That(result.TryConfirmResult(), Is.False);
            }
            finally
            {
                Time.captureDeltaTime = previousDelta;
                var progress = Object.FindAnyObjectByType<ProgressSaveBehaviour>();
                if (progress != null)
                {
                    var waves = progress.GetComponent<WaveControllerBehaviour>();
                    ProgressField.SetValue(waves, null);
                    Object.Destroy(progress);
                }

                if (Directory.Exists(directory))
                    Directory.Delete(directory, recursive: true);
            }

            yield return new ExitPlayMode();
        }


        private static readonly FieldInfo ProgressField = typeof(WaveControllerBehaviour)
            .GetField("_progress", BindingFlags.Instance | BindingFlags.NonPublic);


        private static WaveControllerBehaviour ConnectProgress(string directory)
        {
            WaveControllerBehaviour waves = Object.FindAnyObjectByType<WaveControllerBehaviour>();
            ProgressSaveBehaviour progress = waves.gameObject.AddComponent<ProgressSaveBehaviour>();
            ProgressField.SetValue(waves, progress);
            progress.InitializeIfNeeded(directory);
            return waves;
        }
    }
}
