using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ResortEmpire.Appearance;
using UnityEngine;
using UnityEngine.TestTools;

namespace ResortEmpire.Tests
{
    public sealed class NpcAppearanceTests
    {
        private const double Epsilon = 1e-9;
        private readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object item in _created)
            {
                if (item != null)
                    Object.DestroyImmediate(item);
            }

            _created.Clear();
            AppearanceSeeds.ResetAll();
        }

        // ---------------------------------------------------------------- probability maths

        private static readonly float[] Default = { 60f, 30f, 10f };

        [Test]
        public void CategoryWeightIsSplitEvenlyAmongItsItems()
        {
            var rarities = List(4, 2, 1);
            double[] p = RarityMath.ComputeItemProbabilities(rarities, Default);

            for (int i = 0; i < 4; i++) Assert.AreEqual(0.15, p[i], Epsilon, "Common 60% / 4 items");
            for (int i = 4; i < 6; i++) Assert.AreEqual(0.15, p[i], Epsilon, "Rare 30% / 2 items");
            Assert.AreEqual(0.10, p[6], Epsilon, "Exotic 10% / 1 item");
            Assert.AreEqual(1.0, p.Sum(), Epsilon);
        }

        [Test]
        public void DifferentItemCountsGiveDifferentItemShares()
        {
            double[] p = RarityMath.ComputeItemProbabilities(List(3, 4, 3), Default);

            Assert.AreEqual(0.20, p[0], Epsilon);
            Assert.AreEqual(0.075, p[3], Epsilon);
            Assert.AreEqual(0.10 / 3, p[9], Epsilon);
            Assert.AreEqual(1.0, p.Sum(), Epsilon);
        }

        [Test]
        public void EmptyCategoryWeightIsRedistributedProportionally()
        {
            // No Exotic items: 60 and 30 are normalised to 60/90 and 30/90.
            double[] p = RarityMath.ComputeItemProbabilities(List(2, 1, 0), Default);

            Assert.AreEqual(1.0 / 3, p[0], Epsilon);
            Assert.AreEqual(1.0 / 3, p[1], Epsilon);
            Assert.AreEqual(1.0 / 3, p[2], Epsilon);
            Assert.That(RarityMath.Validate(List(2, 1, 0), Default, Names), Has.Some.Contains("Exotic has no items"));
        }

        [Test]
        public void OnlyOneNonEmptyCategoryTakesEverything()
        {
            double[] p = RarityMath.ComputeItemProbabilities(List(0, 0, 2), Default);

            Assert.AreEqual(0.5, p[0], Epsilon);
            Assert.AreEqual(0.5, p[1], Epsilon);
        }

        [Test]
        public void WeightsAreNormalisedWhenTheyDoNotSumToHundred()
        {
            double[] scaled = RarityMath.ComputeItemProbabilities(List(4, 2, 1), new[] { 6f, 3f, 1f });
            double[] standard = RarityMath.ComputeItemProbabilities(List(4, 2, 1), Default);

            Assert.That(scaled, Is.EqualTo(standard).Within(Epsilon));
        }

        [Test]
        public void ZeroWeightsMakeEveryItemEquallyLikelyAndWarn()
        {
            var zero = new[] { 0f, 0f, 0f };
            double[] p = RarityMath.ComputeItemProbabilities(List(1, 3, 0), zero);

            Assert.That(p, Is.All.EqualTo(0.25).Within(Epsilon));
            Assert.That(RarityMath.Validate(List(1, 3, 0), zero, Names), Has.Some.Contains("equally likely"));
        }

        [Test]
        public void PickIndexFollowsCumulativeProbabilities()
        {
            var rarities = List(1, 1, 1); // 0.6, 0.3, 0.1

            Assert.AreEqual(0, RarityMath.PickIndex(rarities, Default, 0.0));
            Assert.AreEqual(0, RarityMath.PickIndex(rarities, Default, 0.599));
            Assert.AreEqual(1, RarityMath.PickIndex(rarities, Default, 0.6));
            Assert.AreEqual(2, RarityMath.PickIndex(rarities, Default, 0.95));
            Assert.AreEqual(2, RarityMath.PickIndex(rarities, Default, 0.9999999999));
            Assert.AreEqual(-1, RarityMath.PickIndex(new int[0], Default, 0.5));
        }

        [Test]
        public void AnyNumberOfCategoriesWithOwnWeights()
        {
            // 4 categories 50/30/15/5 with 2/3/1/5 items.
            var weights = new[] { 50f, 30f, 15f, 5f };
            int[] items = { 0, 0, 1, 1, 1, 2, 3, 3, 3, 3, 3 };
            double[] p = RarityMath.ComputeItemProbabilities(items, weights);

            Assert.AreEqual(0.25, p[0], Epsilon);
            Assert.AreEqual(0.10, p[2], Epsilon);
            Assert.AreEqual(0.15, p[5], Epsilon);
            Assert.AreEqual(0.01, p[6], Epsilon);
            Assert.AreEqual(1.0, p.Sum(), Epsilon);
        }

        [Test]
        public void OwnersSplit80_18_2IsComputedPerPool()
        {
            var pool = Track(ScriptableObject.CreateInstance<ColorTraitPool>());
            pool.SetCategories(new[] { new TraitCategory("a", "Common", 80f), new TraitCategory("b", "Rare", 18f), new TraitCategory("c", "Exotic", 2f) });
            pool.SetEntries(new[]
            {
                new TraitEntry<Color>("black", "a", Color.black), new TraitEntry<Color>("dark_brown", "a", Color.black),
                new TraitEntry<Color>("brown", "a", Color.black), new TraitEntry<Color>("blonde", "b", Color.yellow),
                new TraitEntry<Color>("ginger", "b", Color.red), new TraitEntry<Color>("grey", "c", Color.grey),
                new TraitEntry<Color>("platinum", "c", Color.white), new TraitEntry<Color>("blue", "c", Color.blue),
                new TraitEntry<Color>("pink", "c", Color.magenta), new TraitEntry<Color>("green", "c", Color.green),
                new TraitEntry<Color>("purple", "c", Color.magenta)
            });
            double[] p = pool.GetProbabilities();

            Assert.AreEqual(0.80 / 3, p[0], Epsilon);
            Assert.AreEqual(0.09, p[3], Epsilon);
            Assert.AreEqual(0.02 / 6, p[5], Epsilon);
            Assert.That(pool.GetCategoryShares(), Is.EqualTo(new[] { 0.80, 0.18, 0.02 }).Within(Epsilon));
            Assert.IsEmpty(pool.Validate());
        }

        [Test]
        public void RenamingACategoryKeepsItsItemsAndUnknownCategoryNeverAppears()
        {
            var pool = Track(ScriptableObject.CreateInstance<ColorTraitPool>());
            pool.SetEntries(new[]
            {
                new TraitEntry<Color>("a", "common", Color.black), new TraitEntry<Color>("b", "rare", Color.white),
                new TraitEntry<Color>("lost", "deleted_category", Color.red)
            });
            pool.CategoryList[0].Name = "Basic";

            Assert.AreEqual("Basic", pool.GetCategoryName(0));
            double[] p = pool.GetProbabilities();
            Assert.AreEqual(0d, p[2]);
            Assert.AreEqual(1d, p.Sum(), Epsilon);
            Assert.That(pool.Validate(), Has.Some.Contains("'lost' has no valid category"));
        }

        // ---------------------------------------------------------------- generator

        [Test]
        public void SameSeedGivesSameAppearance()
        {
            AppearanceProfile profile = CreateProfile(out _);

            for (int seed = -5; seed < 50; seed++)
                Assert.IsTrue(AppearanceGenerator.Generate(profile, seed).SameAppearance(AppearanceGenerator.Generate(profile, seed)));
        }

        [Test]
        public void DifferentSeedsGiveVariedAppearance()
        {
            AppearanceProfile profile = CreateProfile(out _);
            var hair = new HashSet<string>();
            var shirts = new HashSet<string>();
            for (int seed = 0; seed < 300; seed++)
            {
                AppearanceData data = AppearanceGenerator.Generate(profile, seed);
                hair.Add(data.Find("hair_shape").id);
                shirts.Add(data.Find("shirt_color").id);
            }

            Assert.AreEqual(4, hair.Count);
            Assert.AreEqual(4, shirts.Count);
        }

        [Test]
        public void AddingASlotDoesNotChangeExistingSlots()
        {
            AppearanceProfile profile = CreateProfile(out Pools pools);
            AppearanceData before = AppearanceGenerator.Generate(profile, 777);

            var slots = profile.TraitSlots.ToList();
            slots.Add(new AppearanceSlot("hat", AppearanceSlotTarget.Hair, pools.Hair));
            profile.Configure(profile.Kind, profile.Mode, profile.FixedMasterSeed, slots);
            AppearanceData after = AppearanceGenerator.Generate(profile, 777);

            foreach (AppearanceTraitRecord trait in before.traits)
                Assert.AreEqual(trait, after.Find(trait.slot));
        }

        [Test]
        public void DistributionOver100kDrawsMatchesConfiguredProbabilities()
        {
            AppearanceProfile profile = CreateProfile(out Pools pools);
            AppearanceSlot slot = profile.FindSlot("hair_color"); // 4 Common, 2 Rare, 1 Exotic
            double[] expected = pools.HairColors.GetProbabilities();
            var counts = new int[pools.HairColors.Count];
            const int draws = 100_000;
            for (int seed = 0; seed < draws; seed++)
                counts[AppearanceGenerator.Roll(profile, slot, seed)]++;

            for (int i = 0; i < counts.Length; i++)
                Assert.AreEqual(expected[i], counts[i] / (double)draws, 0.005, $"item {pools.HairColors.GetId(i)}");
        }

        [Test]
        public void FixedMasterSeedReproducesTheNpcSequence()
        {
            AppearanceProfile profile = CreateProfile(out _);
            profile.SetSeedMode(AppearanceSeedMode.FixedMasterSeed, 2024);

            int[] first = Enumerable.Range(0, 10).Select(_ => AppearanceSeeds.NextSeed(profile)).ToArray();
            AppearanceSeeds.ResetAll();
            int[] second = Enumerable.Range(0, 10).Select(_ => AppearanceSeeds.NextSeed(profile)).ToArray();

            Assert.That(second, Is.EqualTo(first));
            Assert.That(first.Distinct().Count(), Is.EqualTo(10));
        }

        [Test]
        public void DifferentKindsWithTheSameMasterSeedAreNotTwins()
        {
            AppearanceProfile guests = CreateProfile(out _);
            AppearanceProfile workers = CreateProfile(out _);
            guests.SetSeedMode(AppearanceSeedMode.FixedMasterSeed, 7);
            workers.Configure("Worker", AppearanceSeedMode.FixedMasterSeed, 7, workers.TraitSlots);

            Assert.AreNotEqual(AppearanceSeeds.NextSeed(guests), AppearanceSeeds.NextSeed(workers));
        }

        [Test]
        public void ExplicitRandomGivesReproducibleBatches()
        {
            AppearanceProfile profile = CreateProfile(out _);
            var a = new AppearanceRandom(99);
            var b = new AppearanceRandom(99);

            for (int i = 0; i < 20; i++)
                Assert.IsTrue(AppearanceGenerator.Generate(profile, ref a).SameAppearance(AppearanceGenerator.Generate(profile, ref b)));
        }

        // ---------------------------------------------------------------- saving

        [Test]
        public void JsonRoundTripRestoresTheSameAppearance()
        {
            AppearanceProfile profile = CreateProfile(out Pools pools);
            NpcAppearance original = CreateNpc(profile, out _, out _);
            original.Generate(4242);
            AppearanceData saved = original.Capture();

            string json = AppearanceSaveUtility.ToJson(original);
            StringAssert.Contains("\"id\":\"" + saved.Find("hair_shape").id + "\"", json);

            NpcAppearance loaded = CreateNpc(profile, out Transform head, out SkinnedMeshRenderer body);
            AppearanceSaveUtility.FromJson(loaded, json);

            Assert.IsTrue(loaded.Capture().SameAppearance(saved));
            Assert.AreEqual(4242, loaded.Seed);
            AssertVisuals(loaded, head, body, pools, saved);
        }

        [Test]
        public void SaveUsesIdsSoReorderingThePoolKeepsTheLook()
        {
            AppearanceProfile profile = CreateProfile(out Pools pools);
            AppearanceData saved = AppearanceGenerator.Generate(profile, 31337);

            pools.HairColors.SetEntries(pools.HairColors.Entries.Reverse().ToList());
            pools.Hair.SetEntries(pools.Hair.Entries.Reverse().ToList());
            var warnings = new List<string>();
            List<ResolvedTrait> resolved = AppearanceGenerator.Resolve(profile, AppearanceData.FromJson(saved.ToJson()), warnings);

            Assert.IsEmpty(warnings);
            Assert.IsTrue(AppearanceGenerator.ToData(profile, saved.seed, resolved).SameAppearance(saved));
        }

        [Test]
        public void MissingShapeIdIsReRolledDeterministicallyFromTheSeed()
        {
            AppearanceProfile profile = CreateProfile(out Pools pools);
            AppearanceData saved = AppearanceGenerator.Generate(profile, 5);
            saved.Find("hair_shape").id = "removed_style";

            var warnings = new List<string>();
            List<ResolvedTrait> first = AppearanceGenerator.Resolve(profile, saved, warnings);
            List<ResolvedTrait> second = AppearanceGenerator.Resolve(profile, saved, null);

            ResolvedTrait hair = first.Single(t => t.Slot.Id == "hair_shape");
            int expected = AppearanceGenerator.Roll(profile, profile.FindSlot("hair_shape"), 5);
            Assert.AreEqual(pools.Hair.GetId(expected), hair.Id);
            Assert.AreEqual(hair.Id, second.Single(t => t.Slot.Id == "hair_shape").Id);
            Assert.AreEqual(1, warnings.Count);
            StringAssert.Contains("removed_style", warnings[0]);
        }

        [Test]
        public void MissingColourIdFallsBackToTheSavedColour()
        {
            AppearanceProfile profile = CreateProfile(out Pools pools);
            AppearanceData saved = AppearanceGenerator.Generate(profile, 8);
            AppearanceTraitRecord shirt = saved.Find("shirt_color");
            shirt.id = "discontinued";
            shirt.color = new Color(0.1f, 0.2f, 0.3f, 1f);

            NpcAppearance npc = CreateNpc(profile, out _, out SkinnedMeshRenderer body);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("discontinued.*saved colour"));
            npc.Apply(AppearanceData.FromJson(saved.ToJson()));

            Assert.AreEqual(shirt, npc.Capture().Find("shirt_color"));
            AssertColor(shirt.color, GetTint(body, NpcAppearance.ShirtSubMesh));
        }

        [Test]
        public void SlotMissingFromAnOldSaveIsRolledFromTheSeed()
        {
            AppearanceProfile profile = CreateProfile(out _);
            AppearanceData saved = AppearanceGenerator.Generate(profile, 11);
            saved.traits.RemoveAll(t => t.slot == "pants_color");

            List<ResolvedTrait> resolved = AppearanceGenerator.Resolve(profile, saved, new List<string>());

            Assert.AreEqual(AppearanceGenerator.Generate(profile, 11).Find("pants_color").id,
                resolved.Single(t => t.Slot.Id == "pants_color").Id);
        }

        // ---------------------------------------------------------------- helpers

        private sealed class Pools
        {
            public PrefabTraitPool Hair;
            public ColorTraitPool HairColors;
            public ColorTraitPool Shirts;
            public ColorTraitPool Pants;
            public MeshTraitPool Bodies;
        }

        private static readonly string[] Names = { "Common", "Rare", "Exotic" };
        private static readonly string[] CategoryIds = { "common", "rare", "exotic" };

        /// <summary>Category index of every item: common items first, then rare, then exotic.</summary>
        private static int[] List(int common, int rare, int exotic)
        {
            return Enumerable.Repeat(0, common).Concat(Enumerable.Repeat(1, rare)).Concat(Enumerable.Repeat(2, exotic)).ToArray();
        }

        private AppearanceProfile CreateProfile(out Pools pools)
        {
            pools = new Pools
            {
                Hair = Track(ScriptableObject.CreateInstance<PrefabTraitPool>()),
                HairColors = Track(ScriptableObject.CreateInstance<ColorTraitPool>()),
                Shirts = Track(ScriptableObject.CreateInstance<ColorTraitPool>()),
                Pants = Track(ScriptableObject.CreateInstance<ColorTraitPool>()),
                Bodies = Track(ScriptableObject.CreateInstance<MeshTraitPool>())
            };

            pools.Hair.SetEntries(new[]
            {
                new TraitEntry<GameObject>("short", "common", CreateHairPrefab("Hair_short")),
                new TraitEntry<GameObject>("long", "common", CreateHairPrefab("Hair_long")),
                new TraitEntry<GameObject>("bald", "rare", null),
                new TraitEntry<GameObject>("spiky", "exotic", CreateHairPrefab("Hair_spiky"))
            });
            pools.HairColors.SetEntries(Colors("hc", 4, 2, 1));
            pools.Shirts.SetEntries(Colors("shirt", 2, 1, 1));
            pools.Pants.SetEntries(Colors("pants", 2, 2, 0));
            pools.Bodies.SetEntries(new[] { new TraitEntry<Mesh>("variant", "common", CreateBodyMesh()) });

            var profile = Track(ScriptableObject.CreateInstance<AppearanceProfile>());
            profile.Configure("Guest", AppearanceSeedMode.RandomEachRun, 1, new[]
            {
                new AppearanceSlot("hair_shape", AppearanceSlotTarget.Hair, pools.Hair),
                new AppearanceSlot("hair_color", AppearanceSlotTarget.HairColor, pools.HairColors),
                new AppearanceSlot("legwear", AppearanceSlotTarget.BodyMesh, pools.Bodies),
                new AppearanceSlot("shirt_color", AppearanceSlotTarget.ShirtColor, pools.Shirts),
                new AppearanceSlot("pants_color", AppearanceSlotTarget.PantsColor, pools.Pants)
            });
            Assert.IsEmpty(profile.Validate().Where(m => !m.Contains("has no items")));
            return profile;
        }

        private static IEnumerable<TraitEntry<Color>> Colors(string prefix, int common, int rare, int exotic)
        {
            int[] categories = List(common, rare, exotic);
            for (int i = 0; i < categories.Length; i++)
                yield return new TraitEntry<Color>($"{prefix}_{i}", CategoryIds[categories[i]], Color.HSVToRGB(i / 8f, 0.7f, 0.8f));
        }

        private GameObject CreateHairPrefab(string name)
        {
            var hair = Track(new GameObject(name));
            hair.AddComponent<MeshFilter>();
            hair.AddComponent<MeshRenderer>();
            return hair;
        }

        private Mesh CreateBodyMesh()
        {
            var mesh = Track(new Mesh { name = "TestBody" });
            mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right, Vector3.forward };
            mesh.subMeshCount = 3;
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            mesh.SetTriangles(new[] { 0, 2, 3 }, 1);
            mesh.SetTriangles(new[] { 0, 3, 1 }, 2);
            return mesh;
        }

        private NpcAppearance CreateNpc(AppearanceProfile profile, out Transform head, out SkinnedMeshRenderer body)
        {
            var root = Track(new GameObject("Npc"));
            head = new GameObject(profile.HeadBone).transform;
            head.SetParent(root.transform, false);
            var bodyObject = new GameObject(profile.BodyRenderer);
            bodyObject.transform.SetParent(root.transform, false);
            body = bodyObject.AddComponent<SkinnedMeshRenderer>();
            body.sharedMesh = Track(new Mesh { name = "Original" });
            var npc = root.AddComponent<NpcAppearance>();
            npc.SetProfile(profile);
            return npc;
        }

        private static void AssertVisuals(NpcAppearance npc, Transform head, SkinnedMeshRenderer body, Pools pools, AppearanceData data)
        {
            string hairId = data.Find("hair_shape").id;
            GameObject hairPrefab = pools.Hair.GetValue(pools.Hair.IndexOf(hairId));
            if (hairPrefab == null)
            {
                Assert.AreEqual(0, head.childCount);
            }
            else
            {
                Assert.AreEqual(1, head.childCount);
                Assert.AreEqual(hairPrefab.name, head.GetChild(0).name);
                AssertColor(data.Find("hair_color").color, GetTint(head.GetChild(0).GetComponent<Renderer>(), -1));
            }

            Assert.AreEqual("TestBody", body.sharedMesh.name);
            Assert.AreEqual(3, body.sharedMaterials.Length);
            AssertColor(data.Find("shirt_color").color, GetTint(body, NpcAppearance.ShirtSubMesh));
            AssertColor(data.Find("pants_color").color, GetTint(body, NpcAppearance.PantsSubMesh));
        }

        private static void AssertColor(Color expected, Color actual)
        {
            Assert.AreEqual(0f, ((Vector4)expected - (Vector4)actual).magnitude, 1e-3f, $"expected {expected}, got {actual}");
        }

        private static Color GetTint(Renderer renderer, int materialIndex)
        {
            var block = new MaterialPropertyBlock();
            if (materialIndex < 0)
                renderer.GetPropertyBlock(block);
            else
                renderer.GetPropertyBlock(block, materialIndex);

            return block.GetColor("_BaseColor");
        }

        private T Track<T>(T item) where T : Object
        {
            _created.Add(item);
            return item;
        }
    }
}
