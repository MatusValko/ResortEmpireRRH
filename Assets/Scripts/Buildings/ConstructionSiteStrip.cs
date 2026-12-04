using System.Collections.Generic;
using UnityEngine;

namespace ResortEmpire.Buildings
{
    /// <summary>
    /// A line of equal boxes between two points of a construction site: the red-white barrier tape
    /// (<see cref="GapLength"/> = 0, materials alternate) or the dashed outline on the sand (<see cref="GapLength"/> &gt; 0).
    /// Segment and gap lengths are fixed in metres, so a longer line gets more segments instead of longer ones;
    /// what does not fit is split evenly between both ends (shorter end segments for the tape, longer end gaps for dashes).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ConstructionSiteStrip : MonoBehaviour
    {
        // Pieces shorter than this at the tape ends are left out (they hide behind the barrier posts).
        private const float MinPiece = 0.04f;

        [SerializeField] private Vector3 From;
        [SerializeField] private Vector3 To;
        [SerializeField, Min(0.05f)] private float SegmentLength = 0.5f;
        [SerializeField, Min(0f)] private float GapLength;
        [Tooltip("Height (Y) and thickness of one segment, in metres.")]
        [SerializeField] private Vector2 CrossSection = new(0.1f, 0.05f);
        [SerializeField] private Mesh SegmentMesh;
        [SerializeField] private Material[] Materials = System.Array.Empty<Material>();
        [SerializeField] private string SegmentName = "Segment";


        public float Segment => SegmentLength;

        public float Gap => GapLength;

        public float Length => Vector3.Distance(From, To);


        public void Configure(Vector3 from, Vector3 to, float segmentLength, float gapLength, Vector2 crossSection,
            Mesh mesh, Material[] materials, string segmentName)
        {
            From = from;
            To = to;
            SegmentLength = Mathf.Max(0.05f, segmentLength);
            GapLength = Mathf.Max(0f, gapLength);
            CrossSection = crossSection;
            SegmentMesh = mesh;
            Materials = materials ?? System.Array.Empty<Material>();
            SegmentName = segmentName;
            Rebuild();
        }


        /// <summary>Follows a plot that became <paramref name="kx"/> times wider and <paramref name="kz"/> times deeper.</summary>
        public void Relayout(float kx, float kz)
        {
            From = new Vector3(From.x * kx, From.y, From.z * kz);
            To = new Vector3(To.x * kx, To.y, To.z * kz);
            Rebuild();
        }


        /// <summary>Start and length of every segment along the line, in metres from <c>From</c>.</summary>
        public static List<(float start, float length)> Layout(float length, float segment, float gap)
        {
            var pieces = new List<(float, float)>();
            if (length <= 0f || segment <= 0f)
                return pieces;

            if (gap > 0f)
            {
                int count = Mathf.Max(1, Mathf.FloorToInt((length + gap) / (segment + gap) + 1e-4f));
                float used = count * segment + (count - 1) * gap;
                float start = Mathf.Max(0f, (length - used) * 0.5f);
                for (int i = 0; i < count; i++)
                    pieces.Add((start + i * (segment + gap), Mathf.Min(segment, length)));

                return pieces;
            }

            int full = Mathf.FloorToInt(length / segment + 1e-4f);
            float end = (length - full * segment) * 0.5f;
            float position = 0f;
            if (end >= MinPiece)
                pieces.Add((0f, end));

            position = end;
            for (int i = 0; i < full; i++)
            {
                pieces.Add((position, segment));
                position += segment;
            }

            if (end >= MinPiece)
                pieces.Add((position, end));

            return pieces;
        }


        public void Rebuild()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
                DestroyImmediate(transform.GetChild(i).gameObject);

            Vector3 line = To - From;
            float length = line.magnitude;
            if (length < 1e-4f || SegmentMesh == null)
                return;

            Vector3 direction = line / length;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.right, new Vector3(direction.x, 0f, direction.z).normalized);
            List<(float start, float length)> pieces = Layout(length, SegmentLength, GapLength);
            for (int i = 0; i < pieces.Count; i++)
            {
                (float start, float pieceLength) = pieces[i];
                var segment = new GameObject(SegmentName);
                segment.transform.SetParent(transform, false);
                segment.transform.localPosition = From + direction * (start + pieceLength * 0.5f);
                segment.transform.localRotation = rotation;
                segment.transform.localScale = new Vector3(pieceLength, CrossSection.x, CrossSection.y);
                segment.AddComponent<MeshFilter>().sharedMesh = SegmentMesh;
                if (Materials.Length > 0)
                    segment.AddComponent<MeshRenderer>().sharedMaterial = Materials[i % Materials.Length];
                else
                    segment.AddComponent<MeshRenderer>();
            }
        }
    }
}
