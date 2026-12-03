using System.Linq;

using NUnit.Framework;
using ResortEmpire.Buildings;
using ResortEmpire.Services;
using ResortEmpire.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ResortEmpire.Tests
{
    [Category("RequestBindings")]
    public sealed class ServiceDestinationBindingsTests
    {
        [Test]
        public void GameBuildingsShareTheSceneWaveSource()
        {
            Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Game.unity");
            try
            {
                GameObject[] roots = scene.GetRootGameObjects();
                WaveControllerBehaviour[] waveSources = roots
                    .SelectMany(root => root.GetComponentsInChildren<WaveControllerBehaviour>(true)).ToArray();
                Assert.That(waveSources, Has.Length.EqualTo(1));

                ServiceBuildingBehaviour[] buildings = roots
                    .SelectMany(root => root.GetComponentsInChildren<ServiceBuildingBehaviour>(true)).ToArray();
                Assert.That(buildings.Select(building => building.GetComponent<ServiceDestination>().Service),
                    Is.EquivalentTo(System.Enum.GetValues(typeof(ServiceType))));

                foreach (ServiceBuildingBehaviour building in buildings)
                {
                    SerializedProperty waveSource = new SerializedObject(building).FindProperty("WaveSource");
                    Assert.That(waveSource.objectReferenceValue, Is.EqualTo(waveSources[0]), building.name);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }


        [TestCase("Hotel", ServiceType.Rooms)]
        [TestCase("Caffe", ServiceType.Food)]
        [TestCase("Bar", ServiceType.Drinks)]
        public void BuildingPrefabProvidesItsRequiredService(string prefabName, ServiceType expectedService)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Buildings/{prefabName}.prefab");
            Assert.That(prefab, Is.Not.Null);

            ServiceDestination destination = prefab.GetComponent<ServiceDestination>();
            Assert.That(destination, Is.Not.Null, "The service belongs on the building prefab root.");
            Assert.That(destination.Service, Is.EqualTo(expectedService));
            Assert.That(prefab.GetComponentsInChildren<ServiceDestination>(true), Has.Length.EqualTo(1), "A building must have one unambiguous destination.");
        }
    }
}
