using System.Linq;
using NUnit.Framework;
using ResortEmpire.Appearance;
using UnityEditor;
using UnityEngine;

namespace ResortEmpire.Tests
{
    /// <summary>
    /// Checks the real appearance config in Assets/Data/Appearance against the owner's rules.
    /// Depends on the assets on purpose (like ServiceDestinationBindingsTests).
    /// </summary>
    public sealed class NpcAppearanceConfigTests
    {
        private const string Folder = "Assets/Data/Appearance/";
        private const double Epsilon = 1e-9;

        private static T Load<T>(string name) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(Folder + name + ".asset");
            Assert.IsNotNull(asset, name);
            return asset;
        }

        private static double Probability(TraitPoolBase pool, string itemId)
        {
            int index = pool.IndexOf(itemId);
            Assert.GreaterOrEqual(index, 0, $"{pool.name} has no '{itemId}'");
            return pool.GetProbabilities()[index];
        }

        /// <summary>Total probability of a group of items, e.g. black + dark_brown + brown.</summary>
        private static double Total(TraitPoolBase pool, params string[] ids) => ids.Sum(id => Probability(pool, id));

        /// <summary>The owner's tables: each group of items together gets exactly this share, split evenly.</summary>
        [TestCase("HairColors", 0.80, "black,dark_brown,brown")]
        [TestCase("HairColors", 0.18, "blonde,ginger")]
        [TestCase("HairColors", 0.02, "grey,platinum,blue,pink,green,purple")]
        [TestCase("ShirtColors", 0.60, "white,black")]
        [TestCase("ShirtColors", 0.30, "sky,red,yellow,green,orange")]
        [TestCase("ShirtColors", 0.10, "purple,pink,teal,gold,neon_lime,neon_pink")]
        [TestCase("PantsColors", 0.80, "navy,khaki,black,grey,brown,light_blue")]
        [TestCase("PantsColors", 0.18, "white,olive,forest")]
        [TestCase("PantsColors", 0.02, "burgundy,purple,neon_pink,red")]
        [TestCase("GuestLegwear", 1.00, "shorts,trousers")]
        public void GroupsGetTheOwnersShares(string poolName, double share, string idList)
        {
            var pool = Load<TraitPoolBase>(poolName);
            string[] ids = idList.Split(',');
            Assert.AreEqual(share, Total(pool, ids), 1e-6, poolName);
            foreach (string id in ids)
                Assert.AreEqual(share / ids.Length, Probability(pool, id), 1e-6, $"{poolName}/{id}");

            Assert.IsEmpty(pool.Validate(), poolName);
        }

        [Test]
        public void HairWhiteIsVeryRareAndBlackIsCommon()
        {
            var pool = Load<ColorTraitPool>("HairColors");
            double black = Probability(pool, "black");
            Assert.Less(Probability(pool, "platinum"), black);
            Assert.Less(Probability(pool, "grey"), black);
            Assert.AreEqual("Exotic", pool.GetCategoryName(pool.IndexOf("platinum")));
            Assert.AreEqual("Common", pool.GetCategoryName(pool.IndexOf("black")));

            foreach (string profileName in new[] { "GuestAppearance", "WorkerAppearance" })
                Assert.AreSame(pool, Load<AppearanceProfile>(profileName).FindSlot("hair_color").Pool, profileName);
        }

        [Test]
        public void ClothesBlackAndWhiteShirtsAreEquallyLikely()
        {
            var shirts = Load<ColorTraitPool>("ShirtColors");
            Assert.AreEqual(Probability(shirts, "white"), Probability(shirts, "black"), Epsilon);

            var legwear = Load<MeshTraitPool>("GuestLegwear");
            Assert.AreEqual(Probability(legwear, "shorts"), Probability(legwear, "trousers"), Epsilon);
        }

        [TestCase("PantsColors", "navy", "light_blue")]
        [TestCase("PantsColors", "khaki", "brown")]
        [TestCase("PantsColors", "olive", "forest")]
        [TestCase("PantsColors", "red", "burgundy")]
        [TestCase("PantsColors", "grey", "black")]
        public void LightAndDarkShadesShareACategory(string poolName, string light, string dark)
        {
            var pool = Load<ColorTraitPool>(poolName);
            Assert.AreEqual(pool.GetCategoryId(pool.IndexOf(light)), pool.GetCategoryId(pool.IndexOf(dark)));
        }

        [Test]
        public void RarerCategoryNeverGivesAnItemAHigherChance()
        {
            foreach (string profileName in new[] { "GuestAppearance", "WorkerAppearance" })
            {
                var profile = Load<AppearanceProfile>(profileName);
                foreach (AppearanceSlot slot in profile.TraitSlots)
                {
                    TraitPoolBase pool = slot.Pool;
                    double[] p = pool.GetProbabilities();
                    int[] categories = pool.GetItemCategoryIndices();
                    Assert.AreEqual(1d, p.Sum(), 1e-9, slot.Id);

                    // Categories are listed from most to least common: their per-item chance must not grow.
                    double previous = double.MaxValue;
                    for (int c = 0; c < pool.CategoryList.Count; c++)
                    {
                        double perItem = Enumerable.Range(0, p.Length).Where(i => categories[i] == c).Select(i => p[i]).DefaultIfEmpty(-1d).Max();
                        if (perItem < 0d)
                            continue;

                        Assert.LessOrEqual(perItem, previous + 1e-12, $"{profileName}/{slot.Id} {pool.CategoryList[c].Name}");
                        previous = perItem;
                    }
                }
            }
        }

        // ---------------------------------------------------------------- hair coverage

        // "short" and "afro" keep their approved original shape (open nape by design), so they are not listed.
        private static readonly string[] CoveringStyles = { "buzz", "long", "bun", "ponytail", "spiky", "mohawk" };

        /// <summary>
        /// Every hair shape covers (from outside) at least 97% of the skull area the model's own hair covers:
        /// temples, behind the ears, nape. Long hair also covers the ears.
        /// </summary>
        [Test]
        public void HairShapesCoverTheSkullLikeTheModelsOwnHair()
        {
            HeadData head = HeadData.Load();
            bool[] reference = head.CoveredBy(HairMesh("classic"));
            int referenceCount = reference.Count(c => c);
            Assert.Greater(referenceCount, 300);

            var failures = new System.Collections.Generic.List<string>();
            foreach (string style in CoveringStyles)
            {
                bool[] covered = head.CoveredBy(HairMesh(style));
                int both = Enumerable.Range(0, covered.Length).Count(i => reference[i] && covered[i]);
                double share = both / (double)referenceCount;
                TestContext.WriteLine($"{style}: {share:P1} of the classic hair area, ears {head.Count(covered, head.IsEar)}/{head.IsEar.Count(e => e)}");
                if (share < 0.97d)
                    failures.Add($"{style} {share:P1}");
            }

            bool[] longHair = head.CoveredBy(HairMesh("long"));
            if (head.Count(longHair, head.IsEar) < head.IsEar.Count(e => e))
                failures.Add($"long ears {head.Count(longHair, head.IsEar)}/{head.IsEar.Count(e => e)}");

            Assert.IsEmpty(failures, string.Join(", ", failures));
        }

        private static Mesh HairMesh(string id)
        {
            var pool = Load<PrefabTraitPool>("HairShapes");
            GameObject prefab = pool.GetValue(pool.IndexOf(id));
            Assert.IsNotNull(prefab, id);
            Assert.AreEqual(Vector3.zero, prefab.transform.localPosition, id);
            return prefab.GetComponent<MeshFilter>().sharedMesh;
        }

        private sealed class HeadData
        {
            public Vector3[] Vertices;
            public Vector3 Center;
            public bool[] IsEar;

            public static HeadData Load()
            {
                Mesh head = AssetDatabase.LoadAllAssetsAtPath("Assets/3dModels/Humans/Idle (3).fbx")
                    .OfType<Mesh>().Single(m => m.name == "Head");
                const int headBone = 6; // spine.006
                Matrix4x4 bind = head.bindposes[headBone];
                Vector3[] vertices = head.vertices.Select(v => bind.MultiplyPoint3x4(v)).ToArray();
                Vector3 min = vertices.Aggregate(Vector3.Min), max = vertices.Aggregate(Vector3.Max);
                float earX = Mathf.Max(-min.x, max.x) - 0.03f;
                return new HeadData
                {
                    Vertices = vertices,
                    Center = (min + max) * 0.5f,
                    IsEar = vertices.Select(v => Mathf.Abs(v.x) > earX).ToArray()
                };
            }

            public int Count(bool[] covered, bool[] mask) => Enumerable.Range(0, covered.Length).Count(i => covered[i] && mask[i]);

            /// <summary>A head vertex is covered when the ray from the head centre through it meets hair at or outside the skin.</summary>
            public bool[] CoveredBy(Mesh hair)
            {
                Vector3[] v = hair.vertices;
                int[] t = hair.triangles;
                var result = new bool[Vertices.Length];
                for (int i = 0; i < Vertices.Length; i++)
                {
                    Vector3 direction = Vertices[i] - Center;
                    float distance = direction.magnitude;
                    direction /= distance;
                    for (int k = 0; k < t.Length && !result[i]; k += 3)
                    {
                        if (Ray(Center, direction, v[t[k]], v[t[k + 1]], v[t[k + 2]], out float hit) && hit >= distance - 0.004f)
                            result[i] = true;
                    }
                }

                return result;
            }

            private static bool Ray(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c, out float t)
            {
                t = 0f;
                Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(direction, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) return false;
                float inv = 1f / det;
                Vector3 s = origin - a;
                float u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f) return false;
                Vector3 q = Vector3.Cross(s, e1);
                float w = Vector3.Dot(direction, q) * inv;
                if (w < 0f || u + w > 1f) return false;
                t = Vector3.Dot(e2, q) * inv;
                return t > 0f;
            }
        }
    }
}
