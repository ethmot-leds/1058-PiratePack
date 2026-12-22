using UnityEngine;

namespace PiratePack.Rebuilt.Undertow
{
    // One damped height per crossing of the diamond mesh from UndertowNetSetup.
    // All cord ends at a crossing share its displacement, including the seams.
    internal sealed class UndertowNet
    {
        private const int Columns = 24, Rows = 20, Stride = Columns + 1;
        private const int Count = Stride * (Rows + 1);
        private const float Width = 0.708f, Crown = 0.074f;
        private readonly float[] height = new float[Count];
        private readonly float[] speed = new float[Count];
        private readonly float[] contact = new float[Count];
        private readonly float[] profile = new float[Count];
        private readonly int[] node;
        private readonly Vector3[] vertices;
        private readonly float[] offsets;
        private readonly Transform net;
        private readonly Mesh mesh;
        private float span, sag;
        private bool dirty = true;

        public UndertowNet(Transform net)
        {
            this.net = net;
            mesh = net.GetComponent<MeshFilter>().mesh;
            mesh.MarkDynamic();
            vertices = mesh.vertices;
            node = new int[vertices.Length];
            offsets = new float[vertices.Length];
            for (int z = 0; z <= Rows; z++)
            for (int x = 0; x <= Columns; x++)
            {
                float u = 2f * x / Columns - 1f, v = 2f * z / Rows - 1f;
                profile[z * Stride + x] = (1f - u * u) * (1f - v * v);
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                int x = Mathf.Clamp(Mathf.RoundToInt((vertices[i].x / Width + 0.5f) * Columns), 0, Columns);
                int z = Mathf.Clamp(Mathf.RoundToInt(vertices[i].z * Rows), 0, Rows);
                node[i] = z * Stride + x;
                offsets[i] = vertices[i].y - Crown * profile[node[i]];
            }
            mesh.bounds = new Bounds(new Vector3(0f, 0.04f, 0.5f), new Vector3(0.74f, 0.24f, 1.04f));
        }

        public void BeginStep(float front)
        {
            span = front - net.localPosition.z;
            net.localScale = new Vector3(1f, 1f, span);
            sag = Mathf.Lerp(0.033f, 0.013f, Mathf.InverseLerp(0.325f, 0.59f, span));
            System.Array.Fill(contact, -0.05f);
        }

        public void Press(Vector3 center, float radius)
        {
            center -= net.localPosition;
            if (center.y + radius < -sag || center.z < -radius || center.z > span + radius) return;
            // The cords wrap over the sphere and pull nearby crossings up with them.
            float dx = Width / Columns, dz = span / Rows;
            float reach = radius * 2.2f;
            float cx = center.x + Width * 0.5f;
            int left = Mathf.Max(1, Mathf.CeilToInt((cx - reach) / dx));
            int right = Mathf.Min(Columns - 1, Mathf.FloorToInt((cx + reach) / dx));
            int back = Mathf.Max(1, Mathf.CeilToInt((center.z - reach) / dz));
            int front = Mathf.Min(Rows - 1, Mathf.FloorToInt((center.z + reach) / dz));
            for (int z = back; z <= front; z++)
            for (int x = left; x <= right; x++)
            {
                float a = x * dx - cx, b = z * dz - center.z;
                float d2 = a * a + b * b;
                if (d2 >= reach * reach) continue;
                int i = z * Stride + x;
                float rest = -sag * profile[i];
                float falloff = 1f - d2 / (reach * reach);
                float y = rest + (center.y + radius - rest) * falloff * falloff;
                if (d2 < radius * radius)
                    y = Mathf.Max(y, center.y + Mathf.Sqrt(radius * radius - d2));
                contact[i] = Mathf.Max(contact[i], Mathf.Min(y, 0.115f));
            }
        }

        public void Settle()
        {
            // Fixed perimeter. Neighbor tension spreads a localized deflection.
            float dt = Mathf.Min(Time.fixedDeltaTime, 0.025f);
            for (int z = 1; z < Rows; z++)
            for (int x = 1; x < Columns; x++)
            {
                int i = z * Stride + x;
                float average = (height[i-1] + height[i+1] + height[i-Stride] + height[i+Stride]) * 0.25f;
                float target = Mathf.Max(contact[i], -sag * profile[i]);
                speed[i] += dt * (310f * (target - height[i]) + 420f * (average - height[i]) - 21f * speed[i]);
            }
            for (int i = 0; i < Count; i++)
            {
                float next = height[i] + dt * speed[i];
                if (next < contact[i]) { next = contact[i]; speed[i] = 0f; }
                if (Mathf.Abs(next - height[i]) > 0.000001f) dirty = true;
                height[i] = next;
            }
            if (!dirty) return;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i].y = offsets[i] + height[node[i]];
            mesh.SetVertices(vertices);
            mesh.RecalculateNormals();
            dirty = false;
        }

        public void Dispose() => Object.Destroy(mesh);
    }
}

