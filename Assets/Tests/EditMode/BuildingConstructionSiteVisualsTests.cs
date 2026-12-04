using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ResortEmpire.Buildings;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ResortEmpire.Tests
{
    public sealed class BuildingConstructionSiteVisualsTests
    {
        private const string SitePrefabPath = "Assets/Prefabs/Buildings/ConstructionSite.prefab";
        private const string GameScenePath = "Assets/Scenes/Game.unity";

        [Test]
        public void ConstructionSitePrefabIsAValidLowPolyModelWithMarkerAnchor()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SitePrefabPath);

            Assert.That(BuildingConstructionSiteVisuals.IsUsablePrefab(prefab), Is.True);
            Assert.That(prefab.transform.Find(BuildingConstructionSiteVisuals.MarkerAnchorName), Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<Renderer>(true), Is.Not.Empty);
            Assert.That(prefab.GetComponentsInChildren<Collider>(true), Is.Empty,
                "Site decoration must not block guests, workers or ground raycasts.");
        }

        [Test]
        public void GameSceneReferencesTheConstructionSitePrefabAsGameObject()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SitePrefabPath);
            Scene scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Additive);
            try
            {
                BuildingUnlocksBehaviour unlocks = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    unlocks = root.GetComponentInChildren<BuildingUnlocksBehaviour>(true);
                    if (unlocks != null)
                        break;
                }

                Assert.That(unlocks, Is.Not.Null);
                SerializedProperty property = new SerializedObject(unlocks).FindProperty("ConstructionSitePrefab");
                Assert.That(property.objectReferenceValue, Is.SameAs(prefab));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [TestCase("Assets/Prefabs/Buildings/ConstructionSite_Pool.prefab")]
        [TestCase("Assets/Prefabs/Buildings/ConstructionSite_Bungalow.prefab")]
        public void BuildingVariantsAreValidSitesTurnedWithTheirModels(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

            Assert.That(BuildingConstructionSiteVisuals.IsUsablePrefab(prefab), Is.True, path);
            Assert.That(prefab.transform.Find(BuildingConstructionSiteVisuals.MarkerAnchorName), Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(ConstructionSiteLayout.Resolve(prefab).AlignToModelYaw, Is.True);
            foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                Assert.That(filter.sharedMesh, Is.Not.Null, $"{path}: {filter.name} lost its mesh");
        }

        [Test]
        public void GameSceneAssignsVariantsToPoolAndBungalows()
        {
            Scene scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Additive);
            try
            {
                BuildingUnlocksBehaviour unlocks = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    unlocks = root.GetComponentInChildren<BuildingUnlocksBehaviour>(true);
                    if (unlocks != null)
                        break;
                }

                Assert.That(unlocks, Is.Not.Null);
                SerializedProperty entries = new SerializedObject(unlocks).FindProperty("Entries");
                var variants = new System.Collections.Generic.Dictionary<string, Object>();
                for (int i = 0; i < entries.arraySize; i++)
                {
                    SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                    variants[entry.FindPropertyRelative("Building").objectReferenceValue.name] =
                        entry.FindPropertyRelative("ConstructionSiteVariant").objectReferenceValue;
                }

                Assert.That(AssetDatabase.GetAssetPath(variants["Pool"]), Is.EqualTo("Assets/Prefabs/Buildings/ConstructionSite_Pool.prefab"));
                Assert.That(AssetDatabase.GetAssetPath(variants["Bungalows"]), Is.EqualTo("Assets/Prefabs/Buildings/ConstructionSite_Bungalow.prefab"));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void PoolFurnitureIsHiddenByTheSiteAndRestoredOnUnlock()
        {
            Scene scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Additive);
            try
            {
                var pool = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<ServiceBuildingBehaviour>(true))
                    .Single(building => building.name == "Pool");
                Transform furniture = pool.GetComponent<BuildingGuestSeats>().Furniture;
                Assert.That(furniture, Is.SameAs(pool.transform.Find("PoolSlots")));
                Renderer[] renderers = furniture.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers, Is.Not.Empty);
                bool[] enabledBeforeLock = renderers.Select(renderer => renderer.enabled).ToArray();
                var poolSite = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/ConstructionSite_Pool.prefab");
                using var visuals = new BuildingConstructionSiteVisuals(poolSite);

                Transform model = pool.FindModel();
                visuals.SetLocked(model, pool.transform, true, furniture: furniture);
                Assert.That(visuals.GetSite(model), Is.Not.Null);
                Assert.That(renderers.Any(renderer => renderer.enabled), Is.False);

                visuals.SetLocked(model, pool.transform, false, furniture: furniture);
                Assert.That(renderers.Select(renderer => renderer.enabled), Is.EqualTo(enabledBeforeLock));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void SelectPrefabPrefersTheBuildingVariantAndFallsBackToTheSharedSite()
        {
            var shared = new GameObject("Shared");
            var variant = new GameObject("Variant");
            var destroyed = new GameObject("Destroyed");
            Object.DestroyImmediate(destroyed);
            try
            {
                Assert.That(BuildingConstructionSiteVisuals.SelectPrefab(variant, shared), Is.SameAs(variant));
                Assert.That(BuildingConstructionSiteVisuals.SelectPrefab(null, shared), Is.SameAs(shared));
                Assert.That(BuildingConstructionSiteVisuals.SelectPrefab(destroyed, shared), Is.SameAs(shared));
                Assert.That(BuildingConstructionSiteVisuals.SelectPrefab(null, null), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(shared);
                Object.DestroyImmediate(variant);
            }
        }

        [Test]
        public void LockingUsesTheVariantOfEachBuildingOrTheSharedSite()
        {
            GameObject shared = CreateSitePrefab("Shared mark");
            GameObject variant = CreateSitePrefab("Variant mark");
            (GameObject withVariant, Transform modelA) = CreateBuilding();
            (GameObject withoutVariant, Transform modelB) = CreateBuilding();
            var visuals = new BuildingConstructionSiteVisuals(shared);
            try
            {
                visuals.SetLocked(modelA, withVariant.transform, true, variant);
                visuals.SetLocked(modelB, withoutVariant.transform, true);

                Assert.That(visuals.GetSite(modelA).transform.Find("Variant mark"), Is.Not.Null);
                Assert.That(visuals.GetSite(modelB).transform.Find("Shared mark"), Is.Not.Null);

                visuals.SetLocked(modelA, withVariant.transform, false, variant);
                Assert.That(visuals.GetSite(modelA), Is.Null);
                Assert.That(modelA.GetComponentInChildren<Renderer>().enabled, Is.True);
            }
            finally
            {
                visuals.Dispose();
                Object.DestroyImmediate(withVariant);
                Object.DestroyImmediate(withoutVariant);
                Object.DestroyImmediate(shared);
                Object.DestroyImmediate(variant);
            }
        }

        [Test]
        public void VariantLayoutTurnsThePlotWithTheModel()
        {
            GameObject variant = CreateSitePrefab("Variant mark");
            var serialized = new SerializedObject(variant.AddComponent<ConstructionSiteLayout>());
            serialized.FindProperty("AlignToModelYaw").boolValue = true;
            serialized.FindProperty("YawOffset").floatValue = 180f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            (GameObject building, Transform model) = CreateBuilding();
            model.localRotation = Quaternion.Euler(0f, 106f, 0f);
            var visuals = new BuildingConstructionSiteVisuals(null);
            try
            {
                visuals.SetLocked(model, building.transform, true, variant);

                Assert.That(Mathf.DeltaAngle(visuals.GetSite(model).transform.eulerAngles.y, 286f), Is.EqualTo(0f).Within(0.1f));
            }
            finally
            {
                visuals.Dispose();
                Object.DestroyImmediate(building);
                Object.DestroyImmediate(variant);
            }
        }

        [Test]
        public void FitOnLandMovesThePlotOffTheWater()
        {
            GameObject island = GameObject.CreatePrimitive(PrimitiveType.Cube);
            island.name = "Island";
            island.transform.position = new Vector3(0f, -0.5f, 0f);
            island.transform.localScale = new Vector3(10f, 1f, 10f);
            var position = new Vector3(4.2f, 0f, 0f); // the 4 x 2.6 m plot sticks 1.2 m over the edge
            var plot = new Vector2(4f, 2.6f);
            Physics.SyncTransforms();
            try
            {
                Assert.That(ConstructionSitePlacement.FitOnLand(ref position, Quaternion.identity, ref plot, null), Is.True);
                foreach (Vector3 sample in ConstructionSitePlacement.GetOutlineSamples(plot))
                    Assert.That(ConstructionSitePlacement.IsLand(position + sample, 0f, null), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(island);
            }
        }

        [Test]
        public void PropsKeepTheirWorldSizeOnSmallAndLargeSites()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SitePrefabPath);
            (GameObject small, Transform smallModel) = CreateBuilding();
            (GameObject large, Transform largeModel) = CreateBuilding();
            largeModel.GetChild(0).localScale = new Vector3(14f, 5f, 10f);
            large.transform.position = new Vector3(40f, 0f, 0f);
            var visuals = new BuildingConstructionSiteVisuals(prefab);
            try
            {
                visuals.SetLocked(smallModel, small.transform, true);
                visuals.SetLocked(largeModel, large.transform, true);
                Transform a = visuals.GetSite(smallModel).transform;
                Transform b = visuals.GetSite(largeModel).transform;

                Vector3 plotA = PartSize(a, "Plot");
                Vector3 plotB = PartSize(b, "Plot");
                Assert.That(plotB.x, Is.GreaterThan(plotA.x * 2f), "The plot must follow the building footprint.");
                Assert.That(plotB.z, Is.GreaterThan(plotA.z * 2f));
                Assert.That(plotB.y, Is.EqualTo(plotA.y).Within(1e-4f), "Sand thickness");

                foreach (string rigid in new[] { "Cone front left", "Cone back right", "Cone front left base", "Sign post",
                             "Plank", "Back barrier post", "Left barrier post" })
                    AssertSameSize(PartSize(a, rigid), PartSize(b, rigid), rigid);

                // Barrier tape and outline dashes: a longer side gets more segments of the same size.
                foreach (string line in new[] { "Back barrier tape", "Left barrier tape", "Outline front", "Outline left" })
                {
                    SegmentStats onSmall = Segments(a, line), big = Segments(b, line);
                    Assert.That(big.Count, Is.GreaterThan(onSmall.Count), $"{line}: more segments on the larger plot");
                    Assert.That(big.Full, Is.EqualTo(onSmall.Full).Within(1e-4f), $"{line}: segment length");
                    Assert.That(big.Gap, Is.EqualTo(onSmall.Gap).Within(1e-4f), $"{line}: gap length");
                    Assert.That(big.Height, Is.EqualTo(onSmall.Height).Within(1e-4f), $"{line}: height");
                    Assert.That(big.Thickness, Is.EqualTo(onSmall.Thickness).Within(1e-4f), $"{line}: thickness");
                }

                Assert.That(Segments(a, "Back barrier tape").Full, Is.EqualTo(TapeSegment).Within(1e-4f));
                Assert.That(Segments(b, "Outline front").Full, Is.EqualTo(DashLength).Within(1e-4f));
                Assert.That(Segments(b, "Outline front").Gap, Is.EqualTo(DashGap).Within(1e-4f));
            }
            finally
            {
                visuals.Dispose();
                Object.DestroyImmediate(small);
                Object.DestroyImmediate(large);
            }
        }

        [Test]
        public void SharedPropsHaveTheSameSizeInEverySitePrefab()
        {
            string[] paths =
            {
                SitePrefabPath, "Assets/Prefabs/Buildings/ConstructionSite_Pool.prefab", "Assets/Prefabs/Buildings/ConstructionSite_Bungalow.prefab"
            };
            var sites = new GameObject[paths.Length];
            try
            {
                for (int i = 0; i < paths.Length; i++)
                    sites[i] = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]));

                foreach (string part in new[] { "Cone front left", "Cone back right", "Sign post", "Plank", "Back barrier post" })
                {
                    Vector3 reference = PartSize(sites[0].transform, part);
                    for (int i = 1; i < sites.Length; i++)
                        AssertSameSize(reference, PartSize(sites[i].transform, part), $"{part} in {paths[i]}");
                }

                // Tape stripes and outline dashes/gaps are the same length on every site, only their number differs.
                for (int i = 0; i < sites.Length; i++)
                {
                    foreach (string line in new[] { "Back barrier tape", "Outline front", "Outline back", "Outline left", "Outline right" })
                    {
                        SegmentStats stats = Segments(sites[i].transform, line);
                        bool tape = line.Contains("tape");
                        Assert.That(stats.Full, Is.EqualTo(tape ? TapeSegment : DashLength).Within(1e-3f), $"{line} in {paths[i]}");
                        Assert.That(stats.Gap, Is.EqualTo(tape ? 0f : DashGap).Within(1e-3f), $"{line} gap in {paths[i]}");
                        Assert.That(stats.Longest, Is.LessThanOrEqualTo(stats.Full + 1e-3f), $"{line}: no stretched segment in {paths[i]}");
                    }

                    SegmentStats sideTape = Segments(sites[i].transform, i == 1 ? "Right barrier tape" : "Left barrier tape");
                    Assert.That(sideTape.Full, Is.EqualTo(TapeSegment).Within(1e-3f), $"side tape in {paths[i]}");
                }
            }
            finally
            {
                foreach (GameObject site in sites)
                    Object.DestroyImmediate(site);
            }
        }

        [TestCase(3f, 1f, 0f, 3, 1f)]
        [TestCase(6f, 1f, 0f, 6, 1f)]
        [TestCase(3.4f, 1f, 0f, 5, 1f)]    // 3 full segments + two 0.2 m end pieces
        [TestCase(3.02f, 1f, 0f, 3, 1f)]   // ends shorter than 4 cm are left out
        [TestCase(2f, 0.28f, 0.15f, 5, 0.28f)]
        public void StripLayoutKeepsSegmentLengthAndAddsSegments(float length, float segment, float gap, int count, float longest)
        {
            var pieces = ConstructionSiteStrip.Layout(length, segment, gap);

            Assert.That(pieces.Count, Is.EqualTo(count));
            Assert.That(pieces.Max(p => p.length), Is.EqualTo(longest).Within(1e-4f));
            Assert.That(pieces.First().start, Is.GreaterThanOrEqualTo(-1e-4f));
            Assert.That(pieces.Last().start + pieces.Last().length, Is.LessThanOrEqualTo(length + 1e-4f));
            for (int i = 1; i < pieces.Count; i++)
                Assert.That(pieces[i].start - pieces[i - 1].start - pieces[i - 1].length, Is.EqualTo(gap).Within(1e-4f));
        }

        // Fixed lengths of ConstructionSitePrefabGenerator (TapeSegment, DashLength, DashGap), in metres.
        private const float TapeSegment = 0.5f;
        private const float DashLength = 0.28f;
        private const float DashGap = 0.15f;

        private struct SegmentStats
        {
            public int Count;
            public float Full, Longest, Gap, Height, Thickness;
        }

        /// <summary>World lengths of the segments of one strip: the most common length (full segment) and the gaps.</summary>
        private static SegmentStats Segments(Transform site, string strip)
        {
            Transform line = site.GetComponentsInChildren<ConstructionSiteStrip>(true).FirstOrDefault(s => s.name == strip)?.transform;
            Assert.That(line, Is.Not.Null, $"{strip} not found in {site.name}");
            var segments = line.Cast<Transform>().ToList();
            Assert.That(segments.Count, Is.GreaterThan(0), strip);
            float[] lengths = segments.Select(s => s.lossyScale.x).ToArray();
            float full = lengths.Max();
            var gaps = new List<float>();
            for (int i = 1; i < segments.Count; i++)
            {
                float distance = Vector3.Distance(segments[i].position, segments[i - 1].position);
                gaps.Add(distance - (lengths[i] + lengths[i - 1]) * 0.5f);
            }

            return new SegmentStats
            {
                Count = segments.Count,
                Full = lengths.Count(l => Mathf.Abs(l - full) < 1e-3f) >= 1 ? full : 0f,
                Longest = full,
                Gap = gaps.Count > 0 ? gaps.Average() : 0f,
                Height = segments[0].lossyScale.y,
                Thickness = segments[0].lossyScale.z
            };
        }

        private static Vector3 PartSize(Transform site, string name)
        {
            foreach (Renderer renderer in site.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.name == name)
                    return renderer.bounds.size;
            }

            Assert.Fail($"{name} not found in {site.name}");
            return default;
        }

        private static void AssertSameSize(Vector3 expected, Vector3 actual, string part)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(1e-3f), $"{part}: {expected} vs {actual}");
        }

        private static GameObject CreateSitePrefab(string markName)
        {
            var site = new GameObject("Site prefab");
            GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mark.name = markName;
            Object.DestroyImmediate(mark.GetComponent<Collider>());
            mark.transform.SetParent(site.transform, false);
            return site;
        }

        private static (GameObject building, Transform model) CreateBuilding()
        {
            var building = new GameObject("Building");
            var model = new GameObject("Model");
            model.transform.SetParent(building.transform, false);
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(model.transform, false);
            body.transform.localScale = new Vector3(4f, 2f, 3f);
            return (building, model.transform);
        }

        [Test]
        public void MissingPrefabKeepsBuildingVisibleWithoutThrowing()
        {
            var buildingRoot = new GameObject("Building");
            var model = new GameObject("Model");
            model.transform.SetParent(buildingRoot.transform, false);
            GameObject realBuilding = GameObject.CreatePrimitive(PrimitiveType.Cube);
            realBuilding.transform.SetParent(model.transform, false);
            Renderer buildingRenderer = realBuilding.GetComponent<Renderer>();
            var visuals = new BuildingConstructionSiteVisuals(null);

            try
            {
                Assert.That(BuildingConstructionSiteVisuals.IsUsablePrefab(null), Is.False);
                Assert.DoesNotThrow(() => visuals.SetLocked(model.transform, buildingRoot.transform, true));
                Assert.That(buildingRenderer.enabled, Is.True);
                Assert.That(buildingRoot.transform.Find(BuildingConstructionSiteVisuals.SiteObjectName), Is.Null);
                Assert.That(visuals.TryGetMarkerAnchor(model.transform, out _), Is.False);
            }
            finally
            {
                visuals.Dispose();
                Object.DestroyImmediate(buildingRoot);
            }
        }

        [Test]
        public void LockMarkerAnchorFollowsTheSitesSignPost()
        {
            var buildingRoot = new GameObject("Building");
            var model = new GameObject("Model");
            model.transform.SetParent(buildingRoot.transform, false);
            GameObject realBuilding = GameObject.CreatePrimitive(PrimitiveType.Cube);
            realBuilding.transform.SetParent(model.transform, false);
            realBuilding.transform.localScale = new Vector3(8f, 3f, 6f);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SitePrefabPath);
            var visuals = new BuildingConstructionSiteVisuals(prefab);

            try
            {
                visuals.SetLocked(model.transform, buildingRoot.transform, true);

                Transform site = buildingRoot.transform.Find(BuildingConstructionSiteVisuals.SiteObjectName);
                Assert.That(site, Is.Not.Null);
                Assert.That(site.localScale.x, Is.EqualTo(site.localScale.z).Within(1e-4f), "Site must scale uniformly.");
                Assert.That(visuals.TryGetMarkerAnchor(model.transform, out Vector3 anchor), Is.True);
                Assert.That(anchor, Is.EqualTo(site.Find(BuildingConstructionSiteVisuals.MarkerAnchorName).position));
                Assert.That(anchor.y, Is.GreaterThan(site.position.y));
            }
            finally
            {
                visuals.Dispose();
                Object.DestroyImmediate(buildingRoot);
            }
        }

        [Test]
        public void LockingShowsConstructionSiteAndUnlockingRestoresBuildingRenderers()
        {
            var buildingRoot = new GameObject("Building");
            var model = new GameObject("Model");
            model.transform.SetParent(buildingRoot.transform, false);
            GameObject realBuilding = GameObject.CreatePrimitive(PrimitiveType.Cube);
            realBuilding.transform.SetParent(model.transform, false);
            realBuilding.transform.localPosition = Vector3.up * 0.5f;
            Object.DestroyImmediate(realBuilding.GetComponent<Collider>());

            Renderer buildingRenderer = realBuilding.GetComponent<Renderer>();

            GameObject sitePrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sitePrefab.name = "ConstructionSite";
            Object.DestroyImmediate(sitePrefab.GetComponent<Collider>());
            var visuals = new BuildingConstructionSiteVisuals(sitePrefab);

            try
            {
                visuals.SetLocked(model.transform, buildingRoot.transform, true);

                Assert.That(buildingRenderer.enabled, Is.False);
                Transform site = buildingRoot.transform.Find("ConstructionSite");
                Assert.That(site, Is.Not.Null);
                Assert.That(site.gameObject.activeInHierarchy, Is.True);
                Assert.That(site.lossyScale, Is.EqualTo(Vector3.one), "The site is never scaled; only its plot is re-laid.");

                visuals.SetLocked(model.transform, buildingRoot.transform, false);

                Assert.That(buildingRenderer.enabled, Is.True);
                Assert.That(buildingRoot.transform.Find("ConstructionSite"), Is.Null);
            }
            finally
            {
                visuals.Dispose();
                Object.DestroyImmediate(sitePrefab);
                Object.DestroyImmediate(buildingRoot);
            }
        }

        [Test]
        public void UnlockingPreservesRenderersThatWereAlreadyDisabled()
        {
            var buildingRoot = new GameObject("Building");
            var model = new GameObject("Model");
            model.transform.SetParent(buildingRoot.transform, false);
            GameObject realBuilding = GameObject.CreatePrimitive(PrimitiveType.Cube);
            realBuilding.transform.SetParent(model.transform, false);
            Object.DestroyImmediate(realBuilding.GetComponent<Collider>());
            Renderer buildingRenderer = realBuilding.GetComponent<Renderer>();
            buildingRenderer.enabled = false;

            GameObject boundsMarker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            boundsMarker.transform.SetParent(model.transform, false);
            boundsMarker.transform.localPosition = Vector3.up * 0.5f;
            Object.DestroyImmediate(boundsMarker.GetComponent<Collider>());
            Renderer originallyEnabledRenderer = boundsMarker.GetComponent<Renderer>();

            GameObject sitePrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(sitePrefab.GetComponent<Collider>());
            var visuals = new BuildingConstructionSiteVisuals(sitePrefab);

            try
            {
                visuals.SetLocked(model.transform, buildingRoot.transform, true);
                visuals.SetLocked(model.transform, buildingRoot.transform, false);

                Assert.That(buildingRenderer.enabled, Is.False);
                Assert.That(originallyEnabledRenderer.enabled, Is.True);
            }
            finally
            {
                visuals.Dispose();
                Object.DestroyImmediate(sitePrefab);
                Object.DestroyImmediate(buildingRoot);
            }
        }
    }
}
