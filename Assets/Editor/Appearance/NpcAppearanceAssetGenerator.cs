using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ResortEmpire.Appearance;
using UnityEditor;
using UnityEngine;

namespace ResortEmpire.EditorTools
{
    /// <summary>
    /// Builds the NPC appearance assets from the human model "Idle (3).fbx":
    /// low-poly hair meshes in head-bone space (+ prefabs), guest body mesh variants with separate
    /// shirt / trousers sub-meshes, and (only if missing) the trait pools and profiles.
    /// Intentionally no menu item: run <see cref="GenerateAll"/> from code (e.g. Unity MCP) so a
    /// stray click cannot overwrite hand-edited pools. Meshes and prefabs are rebuilt in place (GUIDs kept);
    /// pools/profiles are created only when they do not exist yet.
    /// </summary>
    public static class NpcAppearanceAssetGenerator
    {
        public const string ModelPath = "Assets/3dModels/Humans/Idle (3).fbx";
        public const string ReferencePrefabPath = "Assets/Prefabs/Staff/Customer.prefab";
        public const string MeshFolder = "Assets/3dModels/Humans/Appearance";
        public const string HairPrefabFolder = "Assets/Prefabs/Appearance/Hair";
        public const string DataFolder = "Assets/Data/Appearance";
        public const string HeadBoneName = "spine.006";

        // Texture.png is a 4x4 palette. Cell (0,0) (bottom-left) is the white -> light grey gradient:
        // tinted parts are mapped there so the tint colour shows unchanged.
        private const float Cell = 0.25f;

        // Body mesh classification (model space: Z up, face towards -Y), measured on the Body mesh.
        private const float ShoeTop = 0.12f;      // dark triangles below this are shoes
        private const float BeltBottom = 0.885f;  // dark triangles above this are the belt
        private const float KneeCut = 0.42f;      // shorts: trousers below this become bare legs
        private const float SleeveCut = 0.49f;    // T-shirt: shirt beyond the elbow loop becomes bare forearm
        private static readonly Vector2 PlainShirtUv = new(0.5f * Cell, 0.8f * Cell);

        public static void GenerateAll()
        {
            EnsureFolder(MeshFolder);
            EnsureFolder(HairPrefabFolder);
            EnsureFolder(DataFolder);

            var model = LoadModel();
            Dictionary<string, GameObject> hair = GenerateHair(model);
            Dictionary<string, Mesh> bodies = GenerateGuestBodies(model);
            CreateConfigIfMissing(hair, bodies);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        // ------------------------------------------------------------------ model

        private sealed class ModelData
        {
            public Mesh Body;
            public Mesh Head;
            public Mesh Hair;
            public Material Material;
            public int HeadBoneIndex;
        }

        private static ModelData LoadModel()
        {
            var data = new ModelData();
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
            {
                if (asset is Mesh mesh)
                {
                    if (mesh.name == "Body") data.Body = mesh;
                    else if (mesh.name == "Head") data.Head = mesh;
                    else if (mesh.name == "Hiar") data.Hair = mesh;
                }
                else if (asset is Material material && data.Material == null)
                {
                    data.Material = material;
                }
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ReferencePrefabPath);
            data.HeadBoneIndex = -1;
            foreach (SkinnedMeshRenderer skinned in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skinned.sharedMesh != data.Head)
                    continue;

                for (int i = 0; i < skinned.bones.Length; i++)
                {
                    if (skinned.bones[i] != null && skinned.bones[i].name == HeadBoneName)
                        data.HeadBoneIndex = i;
                }
            }

            if (data.Body == null || data.Head == null || data.Hair == null || data.Material == null || data.HeadBoneIndex < 0)
                throw new InvalidOperationException($"Cannot read Body/Head/Hiar meshes, material or bone '{HeadBoneName}' from {ModelPath}.");

            return data;
        }

        // ------------------------------------------------------------------ hair

        private sealed class HeadShape
        {
            public Vector3[] Vertices;
            public int[] Triangles;
            public Vector3 Center;
            public float MinY;
            public float MaxY;
            public float Radius;

            /// <summary>Distance from the centre to the outermost head surface along a direction.</summary>
            public float Distance(Vector3 direction)
            {
                float best = -1f;
                for (int i = 0; i < Triangles.Length; i += 3)
                {
                    if (RayTriangle(Center, direction, Vertices[Triangles[i]], Vertices[Triangles[i + 1]], Vertices[Triangles[i + 2]], out float t) && t > best)
                        best = t;
                }

                return best > 0f ? best : Radius;
            }

            /// <summary>Ear vertices (they stick out sideways); fitted caps skip them unless they cover the ears.</summary>
            public bool[] IsEar;
            public int[] TrianglesWithoutEars;

            /// <summary>Like <see cref="Distance"/>, optionally ignoring the ears; -1 when nothing is hit.</summary>
            public float SurfaceDistance(Vector3 direction, bool includeEars)
            {
                int[] triangles = includeEars ? Triangles : TrianglesWithoutEars;
                float best = -1f;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    if (RayTriangle(Center, direction, Vertices[triangles[i]], Vertices[triangles[i + 1]], Vertices[triangles[i + 2]], out float t) && t > best)
                        best = t;
                }

                return best;
            }

            /// <summary>
            /// How far the head reaches along a direction within a cone of <paramref name="coneDeg"/>:
            /// max of dot(vertex - centre, direction). Sampling the cap only along single rays lets the
            /// boxy head corners between two samples poke through the flat hair faces; this does not.
            /// </summary>
            public float Support(Vector3 direction, float coneDeg, bool includeEars)
            {
                float minCos = Mathf.Cos(coneDeg * Mathf.Deg2Rad);
                float best = -1f;
                for (int i = 0; i < Vertices.Length; i++)
                {
                    if (!includeEars && IsEar[i])
                        continue;

                    Vector3 offset = Vertices[i] - Center;
                    float along = Vector3.Dot(offset, direction);
                    if (along > best && along >= offset.magnitude * minCos)
                        best = along;
                }

                return best;
            }
        }

        private sealed class HairStyle
        {
            public string Id;
            public float Front = 50f, Side = 75f, Back = 100f;   // legacy cap hairline (degrees from the top)
            public float Thickness = 0.03f, TopExtra = 0.02f;
            public int Segments = 10, Rings = 4;
            public Action<MeshBuilder, HeadShape, HairStyle> Extras;

            // Fitted cap (covers temples, the area behind the ears and the nape like the model's own hair).
            // Hairline keys by azimuth (0 = face): Front, Temple (55), EarFront (72), Ear (92), Nape (104..180).
            public bool Fitted;
            public float Temple = 58f, EarFront = 62f, Ear = 64f, Nape = 125f;
            public bool CoverEars;
            /// <summary>Long hair: length of the curtain below the chin; it hangs from the cap edge behind CurtainFromAz.</summary>
            public float CurtainDrop;
            public float CurtainFromAz = 70f;
        }

        private static Dictionary<string, GameObject> GenerateHair(ModelData model)
        {
            Matrix4x4 bind = model.Head.bindposes[model.HeadBoneIndex];
            HeadShape head = BuildHeadShape(model.Head, bind);

            var styles = new List<HairStyle>
            {
                // "short" and "afro" keep the original (legacy) cap: the owner approved them as they are.
                new() { Id = "short" },
                new() { Id = "afro", Front = 46f, Side = 88f, Back = 104f, Thickness = 0.10f, TopExtra = 0.06f, Segments = 12, Rings = 5 },

                // Fitted caps: hairline like the model's own hair (temples, behind the ears, nape).
                new() { Id = "buzz", Fitted = true, Front = 54f, Thickness = 0.018f, TopExtra = 0.006f, Segments = 24, Rings = 9 },
                new()
                {
                    Id = "long", Fitted = true, Front = 48f, Temple = 58f, EarFront = 102f, Ear = 104f, Nape = 125f, CoverEars = true,
                    Thickness = 0.032f, TopExtra = 0.016f, Segments = 24, Rings = 9, CurtainDrop = 0.10f, CurtainFromAz = 75f
                },
                new() { Id = "bun", Fitted = true, Thickness = 0.024f, TopExtra = 0.01f, Segments = 24, Rings = 9, Extras = AddBun },
                new() { Id = "ponytail", Fitted = true, Thickness = 0.024f, TopExtra = 0.01f, Segments = 24, Rings = 9, Extras = AddPonytail },
                new() { Id = "spiky", Fitted = true, Front = 52f, Thickness = 0.026f, TopExtra = 0.01f, Segments = 24, Rings = 9, Extras = AddSpikes },
                new() { Id = "mohawk", Fitted = true, Front = 56f, Thickness = 0.018f, TopExtra = 0.004f, Segments = 24, Rings = 9, Extras = AddMohawk }
            };

            var prefabs = new Dictionary<string, GameObject>();
            foreach (HairStyle style in styles)
            {
                var builder = new MeshBuilder(head.MinY, head.MaxY + 0.15f);
                if (style.Fitted)
                    BuildFittedCap(builder, head, style);
                else
                    BuildCap(builder, head, style);
                style.Extras?.Invoke(builder, head, style);
                prefabs[style.Id] = SaveHair(style.Id, builder.ToMesh("Hair_" + style.Id), model.Material);
            }

            prefabs["classic"] = SaveHair("classic", BakeModelHair(model, bind, head), model.Material);
            return prefabs;
        }

        private static HeadShape BuildHeadShape(Mesh headMesh, Matrix4x4 bind)
        {
            Vector3[] source = headMesh.vertices;
            var vertices = new Vector3[source.Length];
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            for (int i = 0; i < source.Length; i++)
            {
                vertices[i] = bind.MultiplyPoint3x4(source[i]);
                min = Vector3.Min(min, vertices[i]);
                max = Vector3.Max(max, vertices[i]);
            }

            // Ears are the only parts within EarDepth of the widest point of the head.
            float earX = Mathf.Max(-min.x, max.x) - EarDepth;
            var isEar = new bool[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                isEar[i] = Mathf.Abs(vertices[i].x) > earX;

            int[] triangles = headMesh.triangles;
            var withoutEars = new List<int>(triangles.Length);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (isEar[triangles[i]] && isEar[triangles[i + 1]] && isEar[triangles[i + 2]])
                    continue;

                withoutEars.Add(triangles[i]);
                withoutEars.Add(triangles[i + 1]);
                withoutEars.Add(triangles[i + 2]);
            }

            return new HeadShape
            {
                Vertices = vertices,
                Triangles = triangles,
                Center = (min + max) * 0.5f,
                MinY = min.y,
                MaxY = max.y,
                Radius = (max - min).magnitude * 0.5f,
                IsEar = isEar,
                TrianglesWithoutEars = withoutEars.ToArray()
            };
        }

        private const float EarDepth = 0.03f;
        private const float FitConeDeg = 12f;
        // Back edge of the ear (azimuth from the face). Right behind it the hairline drops to the nape,
        // so the cap gets extra samples there (uniform segments alone leave a bare wedge behind the ear).
        private const float EarBackAz = 96f;

        private static List<float> CapAzimuths(int segments)
        {
            var azimuths = new List<float>();
            for (int s = 0; s < segments; s++)
                azimuths.Add(360f * s / segments);

            foreach (float extra in new[] { EarBackAz - 5f, EarBackAz, 360f - EarBackAz, 360f - EarBackAz + 5f })
            {
                if (!azimuths.Exists(a => Mathf.Abs(a - extra) < 1f))
                    azimuths.Add(extra);
            }

            azimuths.Sort();
            return azimuths;
        }

        private static float FittedHairline(HairStyle style, float azimuthDeg)
        {
            float a = Mathf.Repeat(azimuthDeg, 360f);
            if (a > 180f)
                a = 360f - a;

            var keys = new[] { (0f, style.Front), (55f, style.Temple), (72f, style.EarFront), (EarBackAz - 5f, style.Ear), (EarBackAz, style.Nape), (180f, style.Nape) };
            for (int i = 1; i < keys.Length; i++)
            {
                if (a <= keys[i].Item1)
                    return Mathf.Lerp(keys[i - 1].Item2, keys[i].Item2, Mathf.InverseLerp(keys[i - 1].Item1, keys[i].Item1, a));
            }

            return style.Nape;
        }

        private static float FoldAzimuth(float azimuthDeg)
        {
            float a = Mathf.Repeat(azimuthDeg, 360f);
            return a > 180f ? 360f - a : a;
        }

        /// <summary>Point of the hair shell: outside every head vertex within the fit cone, plus the offset.</summary>
        private static Vector3 FittedPoint(HeadShape head, HairStyle style, float polarDeg, float azimuthDeg, float offset)
        {
            Vector3 direction = Direction(polarDeg, azimuthDeg);
            float reach = Mathf.Max(head.SurfaceDistance(direction, style.CoverEars), head.Support(direction, FitConeDeg, style.CoverEars));
            if (reach <= 0f)
                reach = head.Radius;

            return head.Center + direction * (reach + offset);
        }

        private static Vector3 SkinPoint(HeadShape head, float polarDeg, float azimuthDeg, float offset)
        {
            Vector3 direction = Direction(polarDeg, azimuthDeg);
            float distance = head.SurfaceDistance(direction, false);
            return head.Center + direction * ((distance > 0f ? distance : head.Distance(direction)) + offset);
        }

        private static void BuildFittedCap(MeshBuilder builder, HeadShape head, HairStyle style)
        {
            List<float> azimuths = CapAzimuths(style.Segments);
            int segments = azimuths.Count, rings = style.Rings;
            Vector3 top = FittedPoint(head, style, 0f, 0f, style.Thickness + style.TopExtra);
            var outer = new Vector3[segments, rings + 1];
            var inner = new Vector3[segments];
            var curtain = new bool[segments];
            float lowest = 0f;
            foreach (float azimuth in azimuths)
                lowest = Mathf.Max(lowest, FittedHairline(style, azimuth));

            for (int s = 0; s < segments; s++)
            {
                float azimuth = azimuths[s];
                float hairline = FittedHairline(style, azimuth);
                for (int r = 1; r <= rings; r++)
                {
                    // Shared ring heights clipped by the hairline: neighbours sit at similar heights, so no long
                    // slanted faces cut under the skull where the hairline drops steeply behind the ear.
                    float polar = Mathf.Min(lowest * r / rings, hairline);
                    float offset = style.Thickness + style.TopExtra * Mathf.Max(0f, Mathf.Cos(polar * Mathf.Deg2Rad));
                    outer[s, r] = FittedPoint(head, style, polar, azimuth, offset);
                }

                inner[s] = SkinPoint(head, hairline, azimuth, -0.012f);
                curtain[s] = style.CurtainDrop > 0f && FoldAzimuth(azimuth) >= style.CurtainFromAz - 0.01f;
            }

            for (int s = 0; s < segments; s++)
            {
                int n = (s + 1) % segments;
                builder.AddOriented(top, outer[s, 1], outer[n, 1], head.Center);
                for (int r = 1; r < rings; r++)
                    builder.AddQuadOriented(outer[s, r], outer[n, r], outer[n, r + 1], outer[s, r + 1], head.Center);

                // Close the edge of the shell against the skin so it has visible thickness (not under the curtain).
                if (!(curtain[s] && curtain[n]))
                    builder.AddQuadOriented(outer[s, rings], outer[n, rings], inner[n], inner[s], head.Center + Vector3.up * 0.05f);
            }

            if (style.CurtainDrop > 0f)
                BuildCurtain(builder, head, style, outer, curtain, segments, rings);
        }

        /// <summary>
        /// Long hair: a closed slab (outer wall, inner wall, hem, end faces) hanging from the cap edge at the
        /// sides and back. Every face is explicit, so nothing disappears through back-face culling.
        /// </summary>
        private static void BuildCurtain(MeshBuilder builder, HeadShape head, HairStyle style, Vector3[,] outer, bool[] curtain, int segments, int rings)
        {
            const float slab = 0.03f, flare = 1.06f;
            float hemY = head.MinY - style.CurtainDrop;
            var topOut = new Vector3[segments];
            var hemOut = new Vector3[segments];
            var topIn = new Vector3[segments];
            var hemIn = new Vector3[segments];
            for (int s = 0; s < segments; s++)
            {
                if (!curtain[s])
                    continue;

                topOut[s] = outer[s, rings];
                Vector3 flat = topOut[s] - head.Center;
                flat.y = 0f;
                hemOut[s] = new Vector3(head.Center.x + flat.x * flare, hemY, head.Center.z + flat.z * flare);
                topIn[s] = InwardXZ(topOut[s], head.Center, slab);
                hemIn[s] = InwardXZ(hemOut[s], head.Center, slab);
            }

            for (int s = 0; s < segments; s++)
            {
                int n = (s + 1) % segments;
                int p = (s + segments - 1) % segments;
                if (!curtain[s])
                    continue;

                if (curtain[n])
                {
                    Vector3 axis = new(head.Center.x, (topOut[s].y + hemOut[s].y) * 0.5f, head.Center.z);
                    builder.AddQuadOriented(topOut[s], topOut[n], hemOut[n], hemOut[s], axis);
                    Vector3 outward = ((topIn[s] + topIn[n] + hemIn[s] + hemIn[n]) * 0.25f) - axis;
                    outward.y = 0f;
                    Vector3 innerCentre = (topIn[s] + topIn[n] + hemIn[s] + hemIn[n]) * 0.25f;
                    builder.AddQuadOriented(topIn[s], topIn[n], hemIn[n], hemIn[s], innerCentre + outward.normalized);
                    Vector3 hemCentre = (hemOut[s] + hemOut[n] + hemIn[s] + hemIn[n]) * 0.25f;
                    builder.AddQuadOriented(hemOut[s], hemOut[n], hemIn[n], hemIn[s], hemCentre + Vector3.up);
                }

                // End faces where the curtain starts next to the face.
                int open = !curtain[n] ? n : !curtain[p] ? p : -1;
                if (open >= 0)
                {
                    Vector3 toward = outer[open, rings] - topOut[s];
                    toward.y = 0f;
                    Vector3 centre = (topOut[s] + hemOut[s] + hemIn[s] + topIn[s]) * 0.25f;
                    builder.AddQuadOriented(topOut[s], hemOut[s], hemIn[s], topIn[s], centre - toward.normalized);
                }
            }
        }

        /// <summary>Unit direction in head-bone space: polar angle from +Y (up), azimuth 0 = face (+Z).</summary>
        private static Vector3 Direction(float polarDeg, float azimuthDeg)
        {
            float p = polarDeg * Mathf.Deg2Rad, a = azimuthDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(p) * Mathf.Sin(a), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Cos(a));
        }

        private static float Hairline(HairStyle style, float azimuthDeg)
        {
            float c = Mathf.Cos(azimuthDeg * Mathf.Deg2Rad);
            return c >= 0f ? Mathf.Lerp(style.Side, style.Front, c) : Mathf.Lerp(style.Side, style.Back, -c);
        }

        private static Vector3 OnSurface(HeadShape head, float polarDeg, float azimuthDeg, float offset)
        {
            Vector3 direction = Direction(polarDeg, azimuthDeg);
            return head.Center + direction * (head.Distance(direction) + offset);
        }

        private static void BuildCap(MeshBuilder builder, HeadShape head, HairStyle style)
        {
            int segments = style.Segments, rings = style.Rings;
            Vector3 top = OnSurface(head, 0f, 0f, style.Thickness + style.TopExtra);
            var outer = new Vector3[segments, rings + 1];
            var inner = new Vector3[segments];
            for (int s = 0; s < segments; s++)
            {
                float azimuth = 360f * s / segments;
                float hairline = Hairline(style, azimuth);
                for (int r = 1; r <= rings; r++)
                {
                    float polar = hairline * r / rings;
                    float offset = style.Thickness + style.TopExtra * Mathf.Cos(polar * Mathf.Deg2Rad);
                    outer[s, r] = OnSurface(head, polar, azimuth, offset);
                }

                inner[s] = OnSurface(head, hairline, azimuth, -0.012f);
            }

            for (int s = 0; s < segments; s++)
            {
                int n = (s + 1) % segments;
                builder.AddOriented(top, outer[s, 1], outer[n, 1], head.Center);
                for (int r = 1; r < rings; r++)
                    builder.AddQuadOriented(outer[s, r], outer[n, r], outer[n, r + 1], outer[s, r + 1], head.Center);

                // Close the edge of the shell against the skin so it has visible thickness.
                builder.AddQuadOriented(outer[s, rings], outer[n, rings], inner[n], inner[s], head.Center + Vector3.up * 0.05f);
            }
        }

        private static Vector3 InwardXZ(Vector3 point, Vector3 center, float amount)
        {
            Vector3 flat = point - center;
            flat.y = 0f;
            return point - flat.normalized * amount;
        }

        private static void AddBun(MeshBuilder builder, HeadShape head, HairStyle style)
        {
            Vector3 direction = Direction(42f, 180f);
            Vector3 center = head.Center + direction * (head.Distance(direction) + 0.06f);
            builder.AddSphere(center, new Vector3(0.085f, 0.075f, 0.085f), 6, 4);
        }

        private static void AddPonytail(MeshBuilder builder, HeadShape head, HairStyle style)
        {
            Vector3 direction = Direction(80f, 180f);
            Vector3 root = head.Center + direction * (head.Distance(direction) + 0.03f);
            builder.AddSphere(root, Vector3.one * 0.045f, 6, 3);
            var path = new[]
            {
                root + new Vector3(0f, 0.01f, -0.03f),
                root + new Vector3(0f, -0.08f, -0.07f),
                root + new Vector3(0f, -0.19f, -0.08f),
                root + new Vector3(0f, -0.28f, -0.06f)
            };
            builder.AddTube(path, new[] { 0.055f, 0.065f, 0.05f, 0.02f }, 6);
        }

        private static void AddSpikes(MeshBuilder builder, HeadShape head, HairStyle style)
        {
            var spikes = new (float Polar, float Azimuth, float Length)[]
            {
                (0f, 0f, 0.11f), (28f, 0f, 0.10f), (30f, 72f, 0.10f), (30f, 144f, 0.09f), (30f, 216f, 0.09f),
                (30f, 288f, 0.10f), (58f, 36f, 0.07f), (58f, 108f, 0.08f), (58f, 180f, 0.08f), (58f, 252f, 0.08f), (58f, 324f, 0.07f)
            };
            foreach (var spike in spikes)
            {
                Vector3 direction = Direction(spike.Polar, spike.Azimuth);
                Vector3 baseCenter = head.Center + direction * (head.Distance(direction) + style.Thickness * 0.6f);
                Vector3 tipDirection = (direction + Vector3.up * 0.6f).normalized;
                builder.AddCone(baseCenter, tipDirection, 0.045f, spike.Length, 4, spike.Azimuth);
            }
        }

        private static void AddMohawk(MeshBuilder builder, HeadShape head, HairStyle style)
        {
            float[] polars = { 50f, 25f, 0f, 25f, 50f, 75f };
            float[] azimuths = { 0f, 0f, 0f, 180f, 180f, 180f };
            float[] heights = { 0.07f, 0.11f, 0.13f, 0.12f, 0.10f, 0.07f };
            for (int i = 0; i < polars.Length; i++)
            {
                Vector3 direction = Direction(polars[i], azimuths[i]);
                Vector3 baseCenter = head.Center + direction * (head.Distance(direction) + style.Thickness);
                Vector3 tip = baseCenter + direction * heights[i];
                Vector3 along = Vector3.Cross(Vector3.right, direction).normalized * 0.055f;
                Vector3 side = Vector3.right * 0.022f;
                builder.AddPyramid(tip, new[] { baseCenter + along + side, baseCenter + along - side, baseCenter - along - side, baseCenter - along + side }, baseCenter);
            }
        }

        private static Mesh BakeModelHair(ModelData model, Matrix4x4 headBind, HeadShape head)
        {
            Matrix4x4 bind = model.Hair.bindposes[model.HeadBoneIndex];
            Vector3[] vertices = model.Hair.vertices;
            Vector3[] normals = model.Hair.normals;
            Vector2[] uvs = model.Hair.uv;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = bind.MultiplyPoint3x4(vertices[i]);
                normals[i] = bind.MultiplyVector(normals[i]).normalized;
                uvs[i] = ToWhiteCell(uvs[i]);
            }

            var mesh = new Mesh { name = "Hair_classic" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = model.Hair.triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static GameObject SaveHair(string id, Mesh mesh, Material material)
        {
            Mesh asset = SaveMesh(mesh, $"{MeshFolder}/Hair_{id}.asset");
            var root = new GameObject("Hair_" + id);
            try
            {
                root.AddComponent<MeshFilter>().sharedMesh = asset;
                var renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                return PrefabUtility.SaveAsPrefabAsset(root, $"{HairPrefabFolder}/Hair_{id}.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ body

        private static Dictionary<string, Mesh> GenerateGuestBodies(ModelData model)
        {
            return new Dictionary<string, Mesh>
            {
                ["trousers"] = SaveMesh(BuildGuestBody(model.Body, false), $"{MeshFolder}/GuestBody_Trousers.asset"),
                ["shorts"] = SaveMesh(BuildGuestBody(model.Body, true), $"{MeshFolder}/GuestBody_Shorts.asset")
            };
        }

        /// <summary>
        /// Copy of the body mesh with 3 sub-meshes: 0 = untouched (skin, shoes, belt), 1 = T-shirt,
        /// 2 = trousers. Tinted parts get UVs in the white palette cell. Vertices are unwelded per
        /// triangle so changed UVs never leak into neighbouring triangles. Bones/bind poses are kept.
        /// </summary>
        public static Mesh BuildGuestBody(Mesh source, bool shorts)
        {
            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Vector2[] uvs = source.uv;
            BoneWeight[] weights = source.boneWeights;
            int[] triangles = source.triangles;
            Vector2 skin = AverageSkinUv(source);

            var outVertices = new List<Vector3>();
            var outNormals = new List<Vector3>();
            var outTangents = new List<Vector4>();
            var outUvs = new List<Vector2>();
            var outWeights = new List<BoneWeight>();
            var subMeshes = new[] { new List<int>(), new List<int>(), new List<int>() };

            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                Vector2 uvCenter = (uvs[a] + uvs[b] + uvs[c]) / 3f;
                Vector3 center = (vertices[a] + vertices[b] + vertices[c]) / 3f;
                int cellX = Mathf.FloorToInt(uvCenter.x * 4f), cellY = Mathf.FloorToInt(uvCenter.y * 4f);

                int subMesh = 0;
                bool toSkin = false, toWhite = false, toPlain = false;
                if (cellX == 0 && cellY == 0)
                {
                    // White shirt; beyond the elbow it becomes a bare forearm (T-shirt sleeves).
                    if (Mathf.Abs(center.x) > SleeveCut) toSkin = true;
                    else subMesh = 1;
                }
                else if (cellX == 1 && cellY == 3)
                {
                    // Blue tie: becomes part of the T-shirt, in one flat shirt tone.
                    subMesh = 1;
                    toPlain = true;
                }
                else if (cellX == 3 && cellY == 0 && center.z >= ShoeTop && center.z < BeltBottom)
                {
                    if (shorts && center.z < KneeCut) toSkin = true;
                    else
                    {
                        subMesh = 2;
                        toWhite = true;
                    }
                }

                foreach (int index in new[] { a, b, c })
                {
                    subMeshes[subMesh].Add(outVertices.Count);
                    outVertices.Add(vertices[index]);
                    outNormals.Add(normals[index]);
                    if (tangents.Length == vertices.Length)
                        outTangents.Add(tangents[index]);
                    outWeights.Add(weights[index]);
                    outUvs.Add(toSkin ? skin : toPlain ? PlainShirtUv : toWhite ? ToWhiteCell(uvs[index]) : uvs[index]);
                }
            }

            var mesh = new Mesh
            {
                name = shorts ? "GuestBody_Shorts" : "GuestBody_Trousers",
                indexFormat = outVertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.SetVertices(outVertices);
            mesh.SetNormals(outNormals);
            if (outTangents.Count == outVertices.Count)
                mesh.SetTangents(outTangents);
            mesh.SetUVs(0, outUvs);
            mesh.boneWeights = outWeights.ToArray();
            mesh.bindposes = source.bindposes;
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++)
                mesh.SetTriangles(subMeshes[i], i);

            mesh.bounds = source.bounds;
            return mesh;
        }

        private static Vector2 AverageSkinUv(Mesh body)
        {
            Vector3[] vertices = body.vertices;
            Vector2[] uvs = body.uv;
            int[] triangles = body.triangles;
            Vector2 sum = Vector2.zero;
            int count = 0;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                Vector2 uv = (uvs[triangles[t]] + uvs[triangles[t + 1]] + uvs[triangles[t + 2]]) / 3f;
                Vector3 p = (vertices[triangles[t]] + vertices[triangles[t + 1]] + vertices[triangles[t + 2]]) / 3f;
                if (Mathf.FloorToInt(uv.x * 4f) == 3 && Mathf.FloorToInt(uv.y * 4f) == 2 && Mathf.Abs(p.x) > 0.8f)
                {
                    sum += uv;
                    count++;
                }
            }

            return count > 0 ? sum / count : new Vector2(0.875f, 0.69f);
        }

        /// <summary>Same position inside its palette cell, moved to the white cell (0,0).</summary>
        private static Vector2 ToWhiteCell(Vector2 uv)
        {
            float fx = uv.x * 4f - Mathf.Floor(uv.x * 4f);
            float fy = uv.y * 4f - Mathf.Floor(uv.y * 4f);
            return new Vector2(Mathf.Clamp(fx, 0.05f, 0.95f) * Cell, Mathf.Clamp(fy, 0.05f, 0.95f) * Cell);
        }

        // ------------------------------------------------------------------ config

        private static void CreateConfigIfMissing(Dictionary<string, GameObject> hair, Dictionary<string, Mesh> bodies)
        {
            var hairShapes = CreateIfMissing<PrefabTraitPool>("HairShapes", pool =>
            {
                pool.SetCategories(HairShapeSpec.CreateCategories());
                pool.SetEntries(HairShapeSpec.Items.Select(item =>
                    new TraitEntry<GameObject>(item.Id, item.Category, item.Id == "bald" ? null : hair[item.Id])));
            });

            var hairColors = CreateIfMissing<ColorTraitPool>("HairColors", pool => FillColors(pool, HairColorSpec));
            var shirtColors = CreateIfMissing<ColorTraitPool>("ShirtColors", pool => FillColors(pool, ShirtColorSpec));
            var pantsColors = CreateIfMissing<ColorTraitPool>("PantsColors", pool => FillColors(pool, PantsColorSpec));

            var legwear = CreateIfMissing<MeshTraitPool>("GuestLegwear", pool =>
            {
                pool.SetCategories(LegwearSpec.CreateCategories());
                pool.SetEntries(LegwearSpec.Items.Select(item => new TraitEntry<Mesh>(item.Id, item.Category, bodies[item.Id])));
            });

            CreateIfMissing<AppearanceProfile>("GuestAppearance", profile => profile.Configure("Guest",
                AppearanceSeedMode.RandomEachRun, 12345, new[]
                {
                    new AppearanceSlot("hair_shape", AppearanceSlotTarget.Hair, hairShapes),
                    new AppearanceSlot("hair_color", AppearanceSlotTarget.HairColor, hairColors),
                    new AppearanceSlot("legwear", AppearanceSlotTarget.BodyMesh, legwear),
                    new AppearanceSlot("shirt_color", AppearanceSlotTarget.ShirtColor, shirtColors),
                    new AppearanceSlot("pants_color", AppearanceSlotTarget.PantsColor, pantsColors)
                }));

            CreateIfMissing<AppearanceProfile>("WorkerAppearance", profile => profile.Configure("Worker",
                AppearanceSeedMode.RandomEachRun, 54321, new[]
                {
                    new AppearanceSlot("hair_shape", AppearanceSlotTarget.Hair, hairShapes),
                    new AppearanceSlot("hair_color", AppearanceSlotTarget.HairColor, hairColors)
                }));
        }

        // ------------------------------------------------------------------ pool specs (owner's tables)

        /// <summary>Categories (id, name, weight) and the category of every item (+ colour for new colour items).</summary>
        private sealed class PoolSpec
        {
            public string Name;
            public (string Id, string Name, float Weight)[] Categories;
            public (string Id, string Category, string Hex)[] Items;

            public TraitCategory[] CreateCategories() => Categories.Select(c => new TraitCategory(c.Id, c.Name, c.Weight)).ToArray();
        }

        private static readonly (string, string, float)[] SplitPercent80 = { ("common", "Common", 80f), ("rare", "Rare", 18f), ("exotic", "Exotic", 2f) };
        private static readonly (string, string, float)[] SplitPercent60 = { ("common", "Common", 60f), ("rare", "Rare", 30f), ("exotic", "Exotic", 10f) };

        private static readonly PoolSpec HairShapeSpec = new()
        {
            Name = "HairShapes",
            Categories = SplitPercent60,
            Items = new[]
            {
                ("classic", "common", ""), ("short", "common", ""), ("buzz", "common", ""),
                ("long", "rare", ""), ("bun", "rare", ""), ("ponytail", "rare", ""), ("bald", "rare", ""),
                ("spiky", "exotic", ""), ("mohawk", "exotic", ""), ("afro", "exotic", "")
            }
        };

        private static readonly PoolSpec HairColorSpec = new()
        {
            Name = "HairColors",
            Categories = SplitPercent80,
            Items = new[]
            {
                ("black", "common", "2A2522"), ("dark_brown", "common", "4A2F1C"), ("brown", "common", "7A4E2A"),
                ("blonde", "rare", "E0BC62"), ("ginger", "rare", "C0582C"),
                ("grey", "exotic", "A9A9A9"), ("platinum", "exotic", "EFE6C8"), ("blue", "exotic", "2F7FD8"),
                ("pink", "exotic", "E85A9E"), ("green", "exotic", "3FAE5A"), ("purple", "exotic", "7D4CC2")
            }
        };

        private static readonly PoolSpec ShirtColorSpec = new()
        {
            Name = "ShirtColors",
            Categories = SplitPercent60,
            Items = new[]
            {
                ("white", "common", "F2F2F2"), ("black", "common", "2A2A2E"),
                ("sky", "rare", "4FA3E0"), ("red", "rare", "D9443C"), ("yellow", "rare", "F2C43D"),
                ("green", "rare", "4DB36B"), ("orange", "rare", "F07F2E"),
                ("purple", "exotic", "8A5BC9"), ("pink", "exotic", "EE7FB0"), ("teal", "exotic", "2AA39A"),
                ("gold", "exotic", "C9A227"), ("neon_lime", "exotic", "B6F23A"), ("neon_pink", "exotic", "FF3FA4")
            }
        };

        // light_blue was not in the owner's list; it stays with its darker pair navy in the 80% group.
        private static readonly PoolSpec PantsColorSpec = new()
        {
            Name = "PantsColors",
            Categories = SplitPercent80,
            Items = new[]
            {
                ("navy", "common", "2C3E66"), ("khaki", "common", "B89F74"), ("black", "common", "2B2B2B"),
                ("grey", "common", "7A7F87"), ("brown", "common", "6E4B2E"), ("light_blue", "common", "79B8E8"),
                ("white", "rare", "E6E3DA"), ("olive", "rare", "5E6B35"), ("forest", "rare", "2F4F38"),
                ("burgundy", "exotic", "6E2233"), ("purple", "exotic", "6B4FA8"), ("neon_pink", "exotic", "FF4FA8"), ("red", "exotic", "B33A3A")
            }
        };

        private static readonly PoolSpec LegwearSpec = new()
        {
            Name = "GuestLegwear",
            Categories = new[] { ("common", "Common", 100f) },
            Items = new[] { ("shorts", "common", ""), ("trousers", "common", "") }
        };

        private static void FillColors(ColorTraitPool pool, PoolSpec spec)
        {
            pool.SetCategories(spec.CreateCategories());
            pool.SetEntries(spec.Items.Select(item => new TraitEntry<Color>(item.Id, item.Category, ParseColor(item.Hex))));
        }

        private static Color ParseColor(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            return color;
        }

        /// <summary>
        /// Puts the existing pools on the owner's category tables: replaces each pool's categories, assigns
        /// every listed id to its category, appends listed colour ids that are missing. Existing values
        /// (colours, prefabs, meshes) are kept. Explicit call only (no menu item).
        /// </summary>
        public static string ApplyCategoryConfig()
        {
            var report = new System.Text.StringBuilder();
            report.AppendLine(Apply<GameObject>(HairShapeSpec, null));
            report.AppendLine(Apply(HairColorSpec, ParseColor));
            report.AppendLine(Apply(ShirtColorSpec, ParseColor));
            report.AppendLine(Apply(PantsColorSpec, ParseColor));
            report.AppendLine(Apply<Mesh>(LegwearSpec, null));
            AssetDatabase.SaveAssets();
            return report.ToString();
        }

        private static string Apply<T>(PoolSpec spec, Func<string, T> createValue)
        {
            var pool = AssetDatabase.LoadAssetAtPath<TraitPool<T>>($"{DataFolder}/{spec.Name}.asset");
            if (pool == null)
                return spec.Name + ": missing";

            var entries = pool.Entries.Select(e => new TraitEntry<T>(e.Id, e.Category, e.Value)).ToList();
            var notes = new List<string>();
            foreach (var item in spec.Items)
            {
                TraitEntry<T> existing = entries.Find(e => e.Id == item.Id);
                if (existing != null)
                    existing.Category = item.Category;
                else if (createValue != null)
                {
                    entries.Add(new TraitEntry<T>(item.Id, item.Category, createValue(item.Hex)));
                    notes.Add("+" + item.Id);
                }
            }

            foreach (TraitEntry<T> entry in entries)
            {
                if (spec.Items.All(item => item.Id != entry.Id))
                    notes.Add($"'{entry.Id}' not in the table, kept in '{entry.Category}'");
            }

            pool.SetCategories(spec.CreateCategories());
            pool.SetEntries(entries);
            EditorUtility.SetDirty(pool);
            return $"{spec.Name}: {string.Join(" / ", spec.Categories.Select(c => $"{c.Name} {c.Weight}"))} {string.Join(", ", notes)}";
        }

        private static T CreateIfMissing<T>(string name, Action<T> configure) where T : ScriptableObject
        {
            string path = $"{DataFolder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
                return existing;

            var asset = ScriptableObject.CreateInstance<T>();
            configure(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            // Keep the asset (and its GUID) and replace its data explicitly
            // (EditorUtility.CopySerialized does not copy mesh vertex data reliably).
            existing.Clear();
            existing.indexFormat = mesh.indexFormat;
            existing.SetVertices(mesh.vertices);
            existing.SetNormals(mesh.normals);
            if (mesh.tangents.Length == mesh.vertexCount)
                existing.SetTangents(mesh.tangents);
            existing.SetUVs(0, mesh.uv);
            if (mesh.boneWeights.Length == mesh.vertexCount)
                existing.boneWeights = mesh.boneWeights;
            existing.bindposes = mesh.bindposes;
            existing.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++)
                existing.SetTriangles(mesh.GetTriangles(i), i);

            existing.bounds = mesh.bounds;
            existing.name = Path.GetFileNameWithoutExtension(path);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static bool RayTriangle(Vector3 origin, Vector3 direction, Vector3 v0, Vector3 v1, Vector3 v2, out float t)
        {
            t = 0f;
            Vector3 e1 = v1 - v0, e2 = v2 - v0;
            Vector3 p = Vector3.Cross(direction, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-8f)
                return false;

            float inv = 1f / det;
            Vector3 s = origin - v0;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f)
                return false;

            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(direction, q) * inv;
            if (v < 0f || u + v > 1f)
                return false;

            t = Vector3.Dot(e2, q) * inv;
            return t > 0f;
        }

        // ------------------------------------------------------------------ mesh builder

        /// <summary>Flat-shaded triangle soup (low-poly look) with UVs in the white palette cell.</summary>
        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _vertices = new();
            private readonly List<Vector3> _normals = new();
            private readonly List<Vector2> _uvs = new();
            private readonly float _minY;
            private readonly float _maxY;

            public MeshBuilder(float minY, float maxY)
            {
                _minY = minY;
                _maxY = maxY;
            }

            /// <summary>Adds a triangle facing away from <paramref name="inside"/>.</summary>
            public void AddOriented(Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-12f)
                    return;

                Vector3 centroid = (a + b + c) / 3f;
                if (Vector3.Dot(normal, centroid - inside) < 0f)
                {
                    (b, c) = (c, b);
                    normal = -normal;
                }

                normal.Normalize();
                foreach (Vector3 p in new[] { a, b, c })
                {
                    _vertices.Add(p);
                    _normals.Add(normal);
                    float shade = Mathf.InverseLerp(_minY, _maxY, centroid.y);
                    _uvs.Add(new Vector2(0.5f * Cell, Mathf.Lerp(0.12f, 0.92f, shade) * Cell));
                }
            }

            public void AddQuadOriented(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside)
            {
                AddOriented(a, b, c, inside);
                AddOriented(a, c, d, inside);
            }

            public void AddSphere(Vector3 center, Vector3 radius, int segments, int rings)
            {
                for (int r = 0; r < rings; r++)
                {
                    float p0 = 180f * r / rings, p1 = 180f * (r + 1) / rings;
                    for (int s = 0; s < segments; s++)
                    {
                        float a0 = 360f * s / segments, a1 = 360f * (s + 1) / segments;
                        Vector3 v00 = center + Vector3.Scale(Direction(p0, a0), radius);
                        Vector3 v01 = center + Vector3.Scale(Direction(p0, a1), radius);
                        Vector3 v10 = center + Vector3.Scale(Direction(p1, a0), radius);
                        Vector3 v11 = center + Vector3.Scale(Direction(p1, a1), radius);
                        if (r > 0) AddOriented(v00, v01, v11, center);
                        if (r < rings - 1) AddOriented(v00, v11, v10, center);
                    }
                }
            }

            public void AddCone(Vector3 baseCenter, Vector3 axis, float radius, float length, int sides, float twistDeg)
            {
                Vector3 tip = baseCenter + axis * length;
                Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
                Vector3 v = Vector3.Cross(axis, u);
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = (twistDeg + 360f * i / sides) * Mathf.Deg2Rad;
                    ring[i] = baseCenter + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius;
                }

                Vector3 inside = baseCenter + axis * (length * 0.25f);
                for (int i = 0; i < sides; i++)
                    AddOriented(ring[i], ring[(i + 1) % sides], tip, inside);
            }

            public void AddPyramid(Vector3 tip, Vector3[] basePoints, Vector3 baseCenter)
            {
                Vector3 inside = Vector3.Lerp(baseCenter, tip, 0.25f);
                for (int i = 0; i < basePoints.Length; i++)
                    AddOriented(basePoints[i], basePoints[(i + 1) % basePoints.Length], tip, inside);
            }

            public void AddTube(Vector3[] path, float[] radii, int sides)
            {
                var rings = new Vector3[path.Length][];
                for (int i = 0; i < path.Length; i++)
                {
                    Vector3 forward = (i < path.Length - 1 ? path[i + 1] - path[i] : path[i] - path[i - 1]).normalized;
                    Vector3 u = Vector3.Cross(forward, Vector3.right).normalized;
                    Vector3 v = Vector3.Cross(forward, u);
                    rings[i] = new Vector3[sides];
                    for (int s = 0; s < sides; s++)
                    {
                        float angle = 360f * s / sides * Mathf.Deg2Rad;
                        rings[i][s] = path[i] + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radii[i];
                    }
                }

                for (int i = 0; i < path.Length - 1; i++)
                {
                    Vector3 inside = (path[i] + path[i + 1]) * 0.5f;
                    for (int s = 0; s < sides; s++)
                    {
                        int n = (s + 1) % sides;
                        AddQuadOriented(rings[i][s], rings[i][n], rings[i + 1][n], rings[i + 1][s], inside);
                    }
                }

                Vector3 end = path[^1];
                Vector3 endInside = end - (path[^1] - path[^2]).normalized * 0.01f;
                for (int s = 0; s < sides; s++)
                    AddOriented(rings[^1][s], rings[^1][(s + 1) % sides], end + (path[^1] - path[^2]).normalized * 0.02f, endInside);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                var indices = new int[_vertices.Count];
                for (int i = 0; i < indices.Length; i++)
                    indices[i] = i;

                mesh.SetTriangles(indices, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            }
        }
    }
}
