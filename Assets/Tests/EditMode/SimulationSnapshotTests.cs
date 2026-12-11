using NUnit.Framework;
using ResortEmpire.Requests;
using ResortEmpire.Services;
using ResortEmpire.Waves;
using UnityEditor;
using UnityEngine;

namespace ResortEmpire.Tests
{
    public sealed class SimulationSnapshotTests
    {
        [Test]
        public void RestoredArrivalsContinueWithoutRepeatingRequests()
        {
            WaveCatalog catalog = ScriptableObject.CreateInstance<WaveCatalog>();
            try
            {
                SerializedObject serialized = new(catalog);
                SerializedProperty waves = serialized.FindProperty("Waves");
                waves.arraySize = WaveCatalog.RequiredWaveCount;
                for (int i = 0; i < waves.arraySize; i++)
                {
                    SerializedProperty wave = waves.GetArrayElementAtIndex(i);
                    wave.FindPropertyRelative("ArrivalDuration").floatValue = 90f;
                    wave.FindPropertyRelative("Rooms").intValue = 4;
                    wave.FindPropertyRelative("Food").intValue = 0;
                    wave.FindPropertyRelative("Drinks").intValue = 0;
                    wave.FindPropertyRelative("Relax").intValue = 0;
                    wave.FindPropertyRelative("OceanView").intValue = 0;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();

                WaveController waveController = new(catalog);
                RequestArrivals arrivals = new(waveController, service => service == ServiceType.Rooms, _ => 0);
                Assert.That(waveController.TryStartWave(), Is.True);
                Assert.That(arrivals.TryBeginWave(), Is.True);
                waveController.AdvanceTime(45f);
                arrivals.Tick();
                Assert.That(arrivals.TotalGenerated, Is.EqualTo(2));

                WaveController.Snapshot waveSnapshot = JsonUtility.FromJson<WaveController.Snapshot>(JsonUtility.ToJson(waveController.Capture()));
                RequestArrivals.Snapshot arrivalsSnapshot = JsonUtility.FromJson<RequestArrivals.Snapshot>(JsonUtility.ToJson(arrivals.Capture()));
                WaveController restoredWave = new(catalog);
                RequestArrivals restoredArrivals = new(restoredWave, service => service == ServiceType.Rooms, _ => 0);
                int restoredEvents = 0;
                long lastId = 0;
                restoredArrivals.RequestCreated += request => { restoredEvents++; lastId = request.Id; };
                restoredWave.Restore(waveSnapshot);
                restoredArrivals.Restore(arrivalsSnapshot);
                Assert.That(restoredEvents, Is.Zero);
                restoredWave.AdvanceTime(45f);
                restoredArrivals.Tick();

                Assert.That(restoredArrivals.TotalGenerated, Is.EqualTo(4));
                Assert.That(restoredArrivals.ArrivalsComplete, Is.True);
                Assert.That(restoredEvents, Is.EqualTo(2));
                Assert.That(lastId, Is.EqualTo(4));
            }
            finally
            {
                Object.DestroyImmediate(catalog);
            }
        }
    }
}
