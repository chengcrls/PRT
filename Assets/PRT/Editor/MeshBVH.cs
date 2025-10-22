using System;
using UnityEngine;

namespace PRT.Editor
{
    // Simple BVH for mesh triangles in world space. Built once per mesh and reused for many ray queries.
    internal sealed class MeshBVH
    {
        private struct AABB
        {
            public Vector3 min;
            public Vector3 max;

            public static AABB FromTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                AABB box;
                box.min = Vector3.Min(a, Vector3.Min(b, c));
                box.max = Vector3.Max(a, Vector3.Max(b, c));
                return box;
            }

            public void Encapsulate(in AABB other)
            {
                min = Vector3.Min(min, other.min);
                max = Vector3.Max(max, other.max);
            }
        }

        private struct Node
        {
            public AABB bounds;
            public int left;   // index of left child, -1 if leaf
            public int right;  // index of right child, -1 if leaf
            public int start;  // start index into triIndices for leaf
            public int count;  // number of triangles for leaf
            public bool leaf;
        }

        private readonly Vector3[] _vWS;         // world-space vertices
        private readonly int[] _tris;            // mesh triangles (indices into _vWS)
        private readonly int[] _triIndices;      // re-ordered triangle indices (tri id = base of 3 indices in _tris)
        private readonly Vector3[] _centroids;   // triangle centroids (world)
        private readonly AABB[] _triBounds;      // triangle AABBs
        private Node[] _nodes;                   // BVH nodes
        private int _nodeCount;

        private MeshBVH(Mesh mesh, Matrix4x4 localToWorld)
        {
            // Bake world-space vertices once
            var v = mesh.vertices;
            _vWS = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
                _vWS[i] = localToWorld.MultiplyPoint3x4(v[i]);

            _tris = mesh.triangles;
            int triCount = _tris.Length / 3;
            _triIndices = new int[triCount];
            _centroids = new Vector3[triCount];
            _triBounds = new AABB[triCount];
            for (int t = 0; t < triCount; t++)
            {
                int i0 = _tris[t * 3 + 0];
                int i1 = _tris[t * 3 + 1];
                int i2 = _tris[t * 3 + 2];
                Vector3 a = _vWS[i0];
                Vector3 b = _vWS[i1];
                Vector3 c = _vWS[i2];
                _triBounds[t] = AABB.FromTriangle(a, b, c);
                _centroids[t] = (a + b + c) / 3f;
                _triIndices[t] = t;
            }

            // Allocate a conservative number of nodes (2n is safe for binary BVH)
            _nodes = new Node[Mathf.Max(1, triCount * 2)];
            _nodeCount = 0;

            // Build recursively
            BuildNode(0, triCount, out _);
        }

        public static MeshBVH Build(Mesh mesh, Matrix4x4 localToWorld)
        {
            return new MeshBVH(mesh, localToWorld);
        }

        // Returns true if any triangle is hit by the ray (originWS + t * dirWS), with self-bias and optional ignore of a vertex's adjacent tris
        public bool RayAnyHit(Vector3 originWS, Vector3 dirWS, int ignoreVertex = -1, float bias = 1e-4f, float maxDistance = Mathf.Infinity)
        {
            if (dirWS.sqrMagnitude < 1e-20f) return false;
            Vector3 d = dirWS.normalized;
            Vector3 o = originWS + d * Mathf.Max(0f, bias);

            // Precompute invDir; handle zero by using large value
            Vector3 invDir = new Vector3(
                d.x != 0f ? 1f / d.x : 1e32f,
                d.y != 0f ? 1f / d.y : 1e32f,
                d.z != 0f ? 1f / d.z : 1e32f);

            // Iterative traversal with small stack
            int[] stack = new int[_nodeCount];
            int sp = 0;
            if (_nodeCount == 0) return false;
            stack[sp++] = 0; // root

            while (sp > 0)
            {
                int ni = stack[--sp];
                ref Node node = ref _nodes[ni];
                if (!RayIntersectsAABB(o, invDir, ref node.bounds, maxDistance))
                    continue;

                if (node.leaf)
                {
                    int end = node.start + node.count;
                    for (int i = node.start; i < end; i++)
                    {
                        int triId = _triIndices[i];
                        int i0 = _tris[triId * 3 + 0];
                        int i1 = _tris[triId * 3 + 1];
                        int i2 = _tris[triId * 3 + 2];

                        // if (ignoreVertex >= 0 && (i0 == ignoreVertex || i1 == ignoreVertex || i2 == ignoreVertex))
                        //     continue;

                        if (RayTriangle(o, d, _vWS[i0], _vWS[i1], _vWS[i2], out float t) && t <= maxDistance)
                            return true;
                    }
                }
                else
                {
                    // Push children (order doesn't matter for any-hit)
                    if (node.left >= 0) stack[sp++] = node.left;
                    if (node.right >= 0) stack[sp++] = node.right;
                }
            }

            return false;
        }

        private int BuildNode(int start, int count, out AABB outBounds)
        {
            int nodeIndex = _nodeCount++;
            if (nodeIndex >= _nodes.Length)
                Array.Resize(ref _nodes, _nodes.Length * 2);

            // Compute bounds of this set
            AABB bounds = _triBounds[_triIndices[start]];
            AABB centroidBounds;
            centroidBounds.min = centroidBounds.max = _centroids[_triIndices[start]];
            for (int i = 1; i < count; i++)
            {
                int triId = _triIndices[start + i];
                bounds.Encapsulate(_triBounds[triId]);
                Vector3 c = _centroids[triId];
                centroidBounds.min = Vector3.Min(centroidBounds.min, c);
                centroidBounds.max = Vector3.Max(centroidBounds.max, c);
            }

            // Leaf condition
            const int MaxLeafSize = 8;
            if (count <= MaxLeafSize ||
                (centroidBounds.max.x - centroidBounds.min.x < 1e-6f &&
                 centroidBounds.max.y - centroidBounds.min.y < 1e-6f &&
                 centroidBounds.max.z - centroidBounds.min.z < 1e-6f))
            {
                _nodes[nodeIndex] = new Node
                {
                    bounds = bounds,
                    left = -1,
                    right = -1,
                    start = start,
                    count = count,
                    leaf = true
                };
                outBounds = bounds;
                return nodeIndex;
            }

            // Choose split axis by largest extent of centroid bounds
            Vector3 ext = centroidBounds.max - centroidBounds.min;
            int axis = 0;
            if (ext.y > ext.x && ext.y >= ext.z) axis = 1;
            else if (ext.z > ext.x && ext.z >= ext.y) axis = 2;

            float mid = 0.5f * (GetAxis(centroidBounds.min, axis) + GetAxis(centroidBounds.max, axis));

            // Partition triIndices in [start, start+count) by centroid axis < mid
            int iStart = start;
            int iEnd = start + count - 1;
            int leftCount = 0;
            while (iStart <= iEnd)
            {
                int idStart = _triIndices[iStart];
                float cStart = GetAxis(_centroids[idStart], axis);
                if (cStart < mid)
                {
                    iStart++;
                    leftCount++;
                }
                else
                {
                    // swap to the end
                    int tmp = _triIndices[iStart];
                    _triIndices[iStart] = _triIndices[iEnd];
                    _triIndices[iEnd] = tmp;
                    iEnd--;
                }
            }

            // Fallback if split failed (all on one side)
            if (leftCount == 0 || leftCount == count)
                leftCount = count / 2;

            int leftIndex = BuildNode(start, leftCount, out AABB leftBounds);
            int rightIndex = BuildNode(start + leftCount, count - leftCount, out AABB rightBounds);

            // Create interior node
            AABB nodeBounds = leftBounds;
            nodeBounds.Encapsulate(rightBounds);
            _nodes[nodeIndex] = new Node
            {
                bounds = nodeBounds,
                left = leftIndex,
                right = rightIndex,
                start = -1,
                count = 0,
                leaf = false
            };
            outBounds = nodeBounds;
            return nodeIndex;
        }

        private static float GetAxis(in Vector3 v, int axis)
        {
            return axis == 0 ? v.x : (axis == 1 ? v.y : v.z);
        }

        private static bool RayIntersectsAABB(in Vector3 o, in Vector3 invDir, ref AABB aabb, float maxDist)
        {
            float tmin = ((aabb.min.x - o.x) * invDir.x);
            float tmax = ((aabb.max.x - o.x) * invDir.x);
            if (tmin > tmax) { float tmp = tmin; tmin = tmax; tmax = tmp; }

            float tymin = ((aabb.min.y - o.y) * invDir.y);
            float tymax = ((aabb.max.y - o.y) * invDir.y);
            if (tymin > tymax) { float tmp = tymin; tymin = tymax; tymax = tmp; }

            if ((tmin > tymax) || (tymin > tmax)) return false;
            if (tymin > tmin) tmin = tymin;
            if (tymax < tmax) tmax = tymax;

            float tzmin = ((aabb.min.z - o.z) * invDir.z);
            float tzmax = ((aabb.max.z - o.z) * invDir.z);
            if (tzmin > tzmax) { float tmp = tzmin; tzmin = tzmax; tzmax = tmp; }

            if ((tmin > tzmax) || (tzmin > tmax)) return false;
            if (tzmin > tmin) tmin = tzmin;
            if (tzmax < tmax) tmax = tzmax;

            // Valid hit window intersects [0, maxDist)
            return tmax >= 0f && tmin < maxDist;
        }

        // Möller–Trumbore ray-triangle intersection (double-sided). Returns true if hit with distance t>0.
        private static bool RayTriangle(in Vector3 orig, in Vector3 dir, in Vector3 v0, in Vector3 v1, in Vector3 v2, out float t)
        {
            t = 0f;
            const float EPS = 1e-7f;

            Vector3 e1 = v1 - v0;
            Vector3 e2 = v2 - v0;
            Vector3 p = Vector3.Cross(dir, e2);
            float det = Vector3.Dot(e1, p);

            // If det is near zero, ray parallel to triangle plane
            if (det > -EPS && det < EPS)
                return false;

            float invDet = 1.0f / det;
            Vector3 tvec = orig - v0;
            float u = invDet * Vector3.Dot(tvec, p);
            if (u < 0f || u > 1f) return false;

            Vector3 q = Vector3.Cross(tvec, e1);
            float v = invDet * Vector3.Dot(dir, q);
            if (v < 0f || u + v > 1f) return false;

            t = invDet * Vector3.Dot(e2, q);
            return t > EPS;
        }
    }
}

