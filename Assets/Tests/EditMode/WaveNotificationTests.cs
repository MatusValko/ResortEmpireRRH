using System;
using System.Collections;
using System.Linq;
using System.Reflection;

using NUnit.Framework;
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
        [UnityTest]
        public IEnumerator IgnoreRestoresTheQueueAlertAndItsEnergyActions() => RunNotificationScenario(moveWorker: false);


        [UnityTest]
        public IEnumerator SuddenRushCanMoveAChosenWorkerWithZeroEnergy() => RunNotificationScenario(moveWorker: true);


        private static IEnumerator RunNotificationScenario(bool moveWorker)
        {
            yield return new EnterPlayMode();

            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            var startField = typeof(WaveCatalog).GetField("SuddenRushStartSeconds", privateInstance);
            WaveCatalog catalog = null;
            void StartAtSecondWave(Scene scene, LoadSceneMode mode)
            {
                var waves = Object.FindFirstObjectByType<WaveControllerBehaviour>();
                var catalogField = typeof(WaveControllerBehaviour).GetField("Catalog", privateInstance);
                catalog = Object.Instantiate((WaveCatalog)catalogField.GetValue(waves));
                startField.SetValue(catalog, float.MaxValue);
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
                var workers = Object.FindFirstObjectByType<WorkersManagers>();
                var target = workers.GetAvailableBuilding();
                Assert.That(target, Is.Not.Null);

                var energy = Object.FindFirstObjectByType<EconomyBehaviour>().Energy;
                if (energy.Balance > 0) Assert.That(energy.TrySpend(energy.Balance), Is.True);
                var area = Object.FindFirstObjectByType<LandscapeLayout>().HudArea;
                var card = (RectTransform)area.Find("Wave Notification");
                var title = card.Find("Title").GetComponent<TMP_Text>();
                var move = card.Find("Move Worker").GetComponent<Button>();
                var boost = card.Find("Boost").GetComponent<Button>();
                var ignore = card.Find("Ignore").GetComponent<Button>();

                Assert.That(wave.TryStartWave(), Is.True);
                Assert.That(wave.TrySetSpeed(5), Is.True);
                for (int frame = 0; frame < 3600 && !card.gameObject.activeSelf; frame++)
                    yield return null;

                Assert.That(card.gameObject.activeSelf, Is.True);
                Assert.That(title.text, Does.StartWith("Rad "));
                startField.SetValue(catalog, (float)wave.ElapsedSeconds);
                for (int frame = 0; frame < 60 && !title.text.StartsWith("Náhly nával", StringComparison.Ordinal); frame++)
                    yield return null;

                string buildingLocation = target.Destination.Service switch
                {
                    Services.ServiceType.Rooms => "na recepcii",
                    Services.ServiceType.Food => "v reštaurácii",
                    _ => "v bare Beach Bar"
                };
                Assert.That(title.text, Is.EqualTo($"Náhly nával {buildingLocation}!"));
                Assert.That(wave.State, Is.EqualTo(WaveState.WaveActive));
                Assert.That(move.interactable, Is.True);
                Assert.That(ignore.interactable, Is.True);
                Assert.That(requests.Arrivals.TotalPlanned, Is.EqualTo(44));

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

                if (moveWorker)
                {
                    move.onClick.Invoke();
                    yield return null;
                    var donor = area.Find("Active Wave HUD/Building Cards").GetComponentsInChildren<Button>()
                        .First(button => button.name == "Worker" && button.interactable);
                    Assert.That(donor.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("Presunúť"));
                    donor.onClick.Invoke();
                    for (int frame = 0; frame < 600 && target.assignedWorker == null; frame++)
                        yield return null;

                    Assert.That(target.assignedWorker, Is.Not.Null);
                    Assert.That(energy.Balance, Is.Zero);
                }
                else
                {
                    ignore.onClick.Invoke();
                    yield return null;
                    Assert.That(card.gameObject.activeSelf, Is.True);
                    Assert.That(title.text, Does.StartWith("Rad "));
                    Assert.That(requests.Arrivals.TotalPlanned, Is.EqualTo(44));

                    Assert.That(boost.interactable, Is.True);
                    Assert.That(boost.GetComponentInChildren<TMP_Text>().text, Does.StartWith("Reklama +"));
                    boost.onClick.Invoke();
                    yield return null;
                    Assert.That(energy.Balance, Is.GreaterThan(0));
                    Assert.That(boost.GetComponentInChildren<TMP_Text>().text, Does.StartWith("Zrýchliť"));
                    boost.onClick.Invoke();
                    Assert.That(energy.Balance, Is.Zero);
                }
            }
            finally
            {
                SceneManager.sceneLoaded -= StartAtSecondWave;
                Time.captureDeltaTime = previousCaptureDelta;
                if (catalog != null) Object.Destroy(catalog);
            }

            yield return new ExitPlayMode();
        }
    }
}
