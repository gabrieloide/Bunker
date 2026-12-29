using System.Collections.Generic;
using UnityEngine;

namespace Bunker.Simulation
{
    // Shape of the routes soldiers walk, shared by the route builder and the route overlay
    public static class RouteGeometry
    {
        // Soldiers never move diagonally: two points out of line need an "L" corner between them
        public static bool TryGetCorner(Vector3 from, Vector3 to, bool verticalFirst, out Vector3 corner)
        {
            corner = verticalFirst ? new Vector3(from.x, to.y, from.z) : new Vector3(to.x, from.y, from.z);
            return Mathf.Abs(from.x - to.x) > 0.001f && Mathf.Abs(from.y - to.y) > 0.001f;
        }

        // Appends a flat strip along the polyline. uv.x is the distance walked and uv.y the distance from the centre line, both in world units
        public static void AppendStrip(IReadOnlyList<Vector3> polyline, float halfWidth, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
        {
            AppendStrip(polyline, halfWidth, 0f, vertices, uvs, triangles);
        }

        // Appends a flat strip shifted laterally by `lateralOffset` along the segment left normal,
        // with clean miter joins at 90-degree corners and zero heap allocations.
        public static void AppendStrip(IReadOnlyList<Vector3> polyline, float halfWidth, float lateralOffset, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
        {
            if (polyline == null || polyline.Count < 2)
                return;

            float walked = 0f;
            float leftOffset = lateralOffset + halfWidth;
            float rightOffset = lateralOffset - halfWidth;

            bool hasPrev = false;
            Vector2 prevDir = Vector2.zero;
            Vector2 prevPerp = Vector2.zero;

            for (int i = 1; i < polyline.Count; i++)
            {
                Vector2 a = polyline[i - 1], b = polyline[i];
                float length = Vector2.Distance(a, b);
                if (length < 0.001f) continue;

                Vector2 dir = (b - a) / length;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float maxInward = length * 0.49f;

                float startLeftAlong = 0f;
                float startRightAlong = 0f;
                if (hasPrev && Mathf.Abs(Vector2.Dot(prevDir, dir)) < 0.01f)
                {
                    float turn = Vector2.Dot(prevPerp, dir);
                    startLeftAlong = Mathf.Min(leftOffset * turn, maxInward);
                    startRightAlong = Mathf.Min(rightOffset * turn, maxInward);
                }

                float endLeftAlong = 0f;
                float endRightAlong = 0f;
                if (TryFindNextSegment(polyline, i + 1, out Vector2 nextDir, out Vector2 nextPerp)
                    && Mathf.Abs(Vector2.Dot(dir, nextDir)) < 0.01f)
                {
                    float turn = Vector2.Dot(nextPerp, dir);
                    endLeftAlong = Mathf.Max(leftOffset * turn, -maxInward);
                    endRightAlong = Mathf.Max(rightOffset * turn, -maxInward);
                }

                int first = vertices.Count;
                vertices.Add(a + perp * leftOffset + dir * startLeftAlong);
                vertices.Add(a + perp * rightOffset + dir * startRightAlong);
                vertices.Add(b + perp * leftOffset + dir * endLeftAlong);
                vertices.Add(b + perp * rightOffset + dir * endRightAlong);
                uvs.Add(new Vector2(walked + startLeftAlong, halfWidth));
                uvs.Add(new Vector2(walked + startRightAlong, -halfWidth));
                uvs.Add(new Vector2(walked + length + endLeftAlong, halfWidth));
                uvs.Add(new Vector2(walked + length + endRightAlong, -halfWidth));
                triangles.Add(first);
                triangles.Add(first + 1);
                triangles.Add(first + 2);
                triangles.Add(first + 2);
                triangles.Add(first + 1);
                triangles.Add(first + 3);

                walked += length;
                prevDir = dir;
                prevPerp = perp;
                hasPrev = true;
            }
        }

        static bool TryFindNextSegment(IReadOnlyList<Vector3> polyline, int startIndex, out Vector2 dir, out Vector2 perp)
        {
            for (int j = startIndex; j < polyline.Count; j++)
            {
                Vector2 a = polyline[j - 1], b = polyline[j];
                float length = Vector2.Distance(a, b);
                if (length < 0.001f) continue;

                dir = (b - a) / length;
                perp = new Vector2(-dir.y, dir.x);
                return true;
            }
            dir = Vector2.zero;
            perp = Vector2.zero;
            return false;
        }
    }
}
