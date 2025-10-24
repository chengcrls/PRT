using UnityEngine;
using System;
using Unity.Mathematics;
using System.Text;

public class BVH
{
    public readonly NodeList allNodes;
    public readonly Triangle[] allTris;
    public readonly Point[] allPoints;
    public BuildStats stats;

    public Triangle[] GetTriangles() => allTris;
    public Point[] GetPoints() => allPoints;

    readonly BVHTriangle[] AllTriangles;

    public BVH(Vector3[] verts, int[] indices, Vector3[] normals, Vector2[]uvs)
    {
        // Start recording stats
        var sw = System.Diagnostics.Stopwatch.StartNew();
        stats = new();

        // Construct BVH
        allNodes = new();
        AllTriangles = new BVHTriangle[indices.Length / 3];
        BoundingBox bounds = new BoundingBox();
        
        allPoints = new Point[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            allPoints[i] = new Point(verts[i],normals[i], uvs[i]);
        }

        for (int i = 0; i < indices.Length; i += 3)
        {
            Vector3 a = verts[indices[i + 0]];
            Vector3 b = verts[indices[i + 1]];
            Vector3 c = verts[indices[i + 2]];
            Vector3 centre = (a + b + c) / 3;
            Vector3 max = math.max(math.max(a, b), c);
            Vector3 min = math.min(math.min(a, b), c);
            AllTriangles[i / 3] = new BVHTriangle(centre, min, max, i);
            bounds.GrowToInclude(min, max);
        }

        allNodes.Add(new Node(bounds));
        Split(0, verts, 0, AllTriangles.Length);

        allTris = new Triangle[AllTriangles.Length];
        for (int i = 0; i < AllTriangles.Length; i++)
        {
            BVHTriangle buildTri = AllTriangles[i];
            Vector3 a = verts[indices[buildTri.Index + 0]];
            Vector3 b = verts[indices[buildTri.Index + 1]];
            Vector3 c = verts[indices[buildTri.Index + 2]];
            Vector3 norm_a = normals[indices[buildTri.Index + 0]];
            Vector3 norm_b = normals[indices[buildTri.Index + 1]];
            Vector3 norm_c = normals[indices[buildTri.Index + 2]];
            Vector2 uv_a = uvs[indices[buildTri.Index + 0]];
            Vector2 uv_b = uvs[indices[buildTri.Index + 1]];
            Vector2 uv_c = uvs[indices[buildTri.Index + 2]];
            allTris[i] = new Triangle(a, b, c, norm_a, norm_b, norm_c, uv_a, uv_b, uv_c);
        }

        // Finish recording stats
        sw.Stop();
        stats.TimeMs = (int)sw.ElapsedMilliseconds;
    }

    void Split(int parentIndex, Vector3[] verts, int triGlobalStart, int triNum, int depth = 0)
    {
        const int MaxDepth = 32;
        Node parent = allNodes.Nodes[parentIndex];
        Vector3 size = parent.CalculateBoundsSize();
        float parentCost = NodeCost(size, triNum);

        (int splitAxis, float splitPos, float cost) = ChooseSplit(parent, triGlobalStart, triNum);

        if (cost < parentCost && depth < MaxDepth)
        {
            BoundingBox boundsLeft = new();
            BoundingBox boundsRight = new();
            int numOnLeft = 0;

            for (int i = triGlobalStart; i < triGlobalStart + triNum; i++)
            {
                BVHTriangle tri = AllTriangles[i];
                if (tri.Centre[splitAxis] < splitPos)
                {
                    boundsLeft.GrowToInclude(tri.Min, tri.Max);

                    BVHTriangle swap = AllTriangles[triGlobalStart + numOnLeft];
                    AllTriangles[triGlobalStart + numOnLeft] = tri;
                    AllTriangles[i] = swap;
                    numOnLeft++;
                }
                else
                {
                    boundsRight.GrowToInclude(tri.Min, tri.Max);
                }
            }

            int numOnRight = triNum - numOnLeft;
            int triStartLeft = triGlobalStart + 0;
            int triStartRight = triGlobalStart + numOnLeft;

            // Split parent into two children
            int childIndexLeft = allNodes.Add(new(boundsLeft, triStartLeft, 0));
            int childIndexRight = allNodes.Add(new(boundsRight, triStartRight, 0));

            // Update parent
            parent.StartIndex = childIndexLeft;
            allNodes.Nodes[parentIndex] = parent;
            stats.RecordNode(depth, false);

            // Recursively split children
            Split(childIndexLeft, verts, triGlobalStart, numOnLeft, depth + 1);
            Split(childIndexRight, verts, triGlobalStart + numOnLeft, numOnRight, depth + 1);
        }
        else
        {
            // Parent is actually leaf, assign all triangles to it
            parent.StartIndex = triGlobalStart;
            parent.TriangleCount = triNum;
            allNodes.Nodes[parentIndex] = parent;
            stats.RecordNode(depth, true, triNum);
        }
    }

    (int axis, float pos, float cost) ChooseSplit(Node node, int start, int count)
    {
        if (count <= 1) return (0, 0, float.PositiveInfinity);

        float bestSplitPos = 0;
        int bestSplitAxis = 0;
        const int numSplitTests = 5;

        float bestCost = float.MaxValue;

        // Estimate best split pos
        for (int axis = 0; axis < 3; axis++)
        {
            for (int i = 0; i < numSplitTests; i++)
            {
                float splitT = (i + 1) / (numSplitTests + 1f);
                float splitPos = Mathf.Lerp(node.BoundsMin[axis], node.BoundsMax[axis], splitT);
                float cost = EvaluateSplit(axis, splitPos, start, count);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestSplitPos = splitPos;
                    bestSplitAxis = axis;
                }
            }
        }

        return (bestSplitAxis, bestSplitPos, bestCost);
    }

    float EvaluateSplit(int splitAxis, float splitPos, int start, int count)
    {
        BoundingBox boundsLeft = new();
        BoundingBox boundsRight = new();
        int numOnLeft = 0;
        int numOnRight = 0;

        for (int i = start; i < start + count; i++)
        {
            BVHTriangle tri = AllTriangles[i];
            if (tri.Centre[splitAxis] < splitPos)
            {
                boundsLeft.GrowToInclude(tri.Min, tri.Max);
                numOnLeft++;
            }
            else
            {
                boundsRight.GrowToInclude(tri.Min, tri.Max);
                numOnRight++;
            }
        }

        float costA = NodeCost(boundsLeft.Size, numOnLeft);
        float costB = NodeCost(boundsRight.Size, numOnRight);
        return costA + costB;
    }

    static float NodeCost(Vector3 size, int numTriangles)
    {
        float halfArea = size.x * size.y + size.x * size.z + size.y * size.z;
        return halfArea * numTriangles;
    }

    public struct Node
    {
        public Vector3 BoundsMin;
        public Vector3 BoundsMax;
        // Index of first child (if triangle count is negative) otherwise index of first triangle
        public int StartIndex;
        public int TriangleCount;

        public Node(BoundingBox bounds) : this()
        {
            BoundsMin = bounds.Min;
            BoundsMax = bounds.Max;
            StartIndex = -1;
            TriangleCount = -1;
        }

        public Node(BoundingBox bounds, int startIndex, int triCount)
        {
            BoundsMin = bounds.Min;
            BoundsMax = bounds.Max;
            StartIndex = startIndex;
            TriangleCount = triCount;
        }

        public Vector3 CalculateBoundsSize() => BoundsMax - BoundsMin;
        public Vector3 CalculateBoundsCentre() => (BoundsMin + BoundsMax) / 2;
    }

    public struct BoundingBox
    {
        public Vector3 Min;
        public Vector3 Max;
        public Vector3 Centre => (Min + Max) / 2;
        public Vector3 Size => Max - Min;
        bool hasPoint;

        public void GrowToInclude(Vector3 min, Vector3 max)
        {
            if (hasPoint)
            {
                Min.x = min.x < Min.x ? min.x : Min.x;
                Min.y = min.y < Min.y ? min.y : Min.y;
                Min.z = min.z < Min.z ? min.z : Min.z;
                Max.x = max.x > Max.x ? max.x : Max.x;
                Max.y = max.y > Max.y ? max.y : Max.y;
                Max.z = max.z > Max.z ? max.z : Max.z;
            }
            else
            {
                hasPoint = true;
                Min = min;
                Max = max;
            }
        }
    }


    public readonly struct BVHTriangle
    {
        public readonly Vector3 Centre;
        public readonly Vector3 Min;
        public readonly Vector3 Max;
        public readonly int Index;

        public BVHTriangle(Vector3 centre, Vector3 min, Vector3 max, int index)
        {
            Centre = centre;
            Min = min;
            Max = max;
            Index = index;
        }
    }

    public Node[] GetNodes() => allNodes.Nodes.AsSpan(0, allNodes.NodeCount).ToArray();


    public class NodeList
    {
        public Node[] Nodes = new Node[256];
        int Index;

        public int Add(Node node)
        {
            if (Index >= Nodes.Length)
            {
                Array.Resize(ref Nodes, Nodes.Length * 2);
            }

            int nodeIndex = Index;
            Nodes[Index++] = node;
            return nodeIndex;
        }

        public int NodeCount => Index;

    }
    
    public readonly struct Triangle
    {
        public readonly Vector3 PosA;
        public readonly Vector3 PosB;
        public readonly Vector3 PosC;

        public readonly Vector3 NormalA;
        public readonly Vector3 NormalB;
        public readonly Vector3 NormalC;

        public readonly Vector2 UvA;
        public readonly Vector2 UvB;
        public readonly Vector2 UvC;

        public Triangle(
            Vector3 posA, Vector3 posB, Vector3 posC, 
            Vector3 normalA, Vector3 normalB, Vector3 normalC,
            Vector2 UvA,Vector2 UvB,Vector2 UvC)
        {
            this.PosA = posA;
            this.PosB = posB;
            this.PosC = posC;
            this.NormalA = normalA;
            this.NormalB = normalB;
            this.NormalC = normalC;
            this.UvA = UvA;
            this.UvB = UvB;
            this.UvC = UvC;
        }
    }

    public readonly struct Point
    {
        public readonly Vector3 position;
        public readonly Vector3 normal;
        public readonly Vector2 uv;
        
        public Point(Vector3 position, Vector3 normal, Vector2 uv)
        {
            this.position = position;
            this.normal = normal;
            this.uv = uv;
        }
    }
    
    public struct TriangleHitInfo
    {
        public bool didHit;
        public float dst;
        public Vector3 hitPoint;
        public Vector3 normal;
        public int triIndex;
    };
    
    public struct Ray
    {
        public Vector3 origin;
        public Vector3 dir;
        public Vector3 invDir;

        public Ray(Vector3 origin, Vector3 dir)
        {
            this.origin = origin;
            this.dir = dir;
            this.invDir = new Vector3(1.0f/dir.x, 1.0f/dir.y, 1.0f/dir.z);
        }
    };
    TriangleHitInfo RayTriangle(Ray ray, Triangle tri)
    {
	    Vector3 edgeAB = tri.PosB - tri.PosA;
	    Vector3 edgeAC = tri.PosC - tri.PosA;
	    Vector3 normalVector = Vector3.Cross(edgeAB, edgeAC);
	    Vector3 ao = ray.origin - tri.PosA;
	    Vector3 dao = Vector3.Cross(ao, ray.dir);

	    float determinant = -Vector3.Dot(ray.dir, normalVector);
	    float invDet = 1 / determinant;

	    // Calculate dst to triangle & barycentric coordinates of intersection point
	    float dst = Vector3.Dot(ao, normalVector) * invDet;
	    float u = Vector3.Dot(edgeAC, dao) * invDet;
	    float v = -Vector3.Dot(edgeAB, dao) * invDet;
	    float w = 1 - u - v;

	    // Initialize hit info
	    TriangleHitInfo hitInfo=new TriangleHitInfo();
	    hitInfo.didHit = Mathf.Abs(determinant) >= 1E-8 && dst >= 0 && u >= 0 && v >= 0 && w >= 0;
	    hitInfo.hitPoint = ray.origin + ray.dir * dst;
	    hitInfo.normal = Vector3.Normalize(tri.NormalA * w + tri.NormalB * u + tri.NormalC * v);
	    hitInfo.dst = dst;
	    return hitInfo;
    }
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

    // Thanks to https://tavianator.com/2011/ray_box.html
    float RayBoundingBoxDst(Ray ray, Vector3 boxMin, Vector3 boxMax)
    {
        Vector3 temp = boxMin - ray.origin;
	    Vector3 tMin = new Vector3(temp.x * ray.invDir.x, temp.y * ray.invDir.y, temp.z * ray.invDir.z);
        temp = boxMax - ray.origin;
	    Vector3 tMax = new Vector3(temp.x * ray.invDir.x, temp.y * ray.invDir.y, temp.z * ray.invDir.z);
	    Vector3 t1 = Vector3.Min(tMin, tMax);
	    Vector3 t2 = Vector3.Max(tMin, tMax);
	    float tNear = Mathf.Max(Mathf.Max(t1.x, t1.y), t1.z);
	    float tFar = Mathf.Min(Mathf.Min(t2.x, t2.y), t2.z);

	    bool hit = tFar >= tNear && tFar > 0;
	    float dst = hit ? tNear > 0 ? tNear : 0 : float.PositiveInfinity;
	    return dst;
    }


    public bool RayTriangleBVH(in Ray ray, float rayLength, int nodeOffset, int triOffset)
    {
	    int[] stack;
        stack = new int[32];
	    int stackIndex = 0;
	    stack[stackIndex++] = nodeOffset + 0;
	    while (stackIndex > 0)
	    {
		    ref Node node = ref allNodes.Nodes[stack[--stackIndex]];;
            float dst = RayBoundingBoxDst(ray, node.BoundsMin, node.BoundsMax);
            if (dst >= float.PositiveInfinity) continue;
		    bool isLeaf = node.TriangleCount > 0;

		    if (isLeaf)
		    {
			    for (int i = 0; i < node.TriangleCount; i++)
			    {
				    Triangle tri = allTris[triOffset + node.StartIndex + i];
                    // if (RayTriangle(ray.origin, ray.dir, tri.PosA, tri.PosB, tri.PosC, out float t))
                    //     return true;
				    TriangleHitInfo triHitInfo = RayTriangle(ray, tri);
                    if (triHitInfo.didHit)
				    {
                         return true;
                     }
			    }
		    }
		    else
		    {
			    int childIndexA = nodeOffset + node.StartIndex + 0;
			    int childIndexB = nodeOffset + node.StartIndex + 1;

			    stack[stackIndex++] = childIndexA;
			    stack[stackIndex++] = childIndexB;
		    }
	    }
	    return false;
    }
    
    [System.Serializable]
    public class BuildStats
    {
        public int TimeMs;
        public int TriangleCount;
        public int TotalNodeCount;
        public int LeafNodeCount;

        public int LeafDepthMax;
        public int LeafDepthMin = int.MaxValue;
        public int LeafDepthSum;

        public int LeafMaxTriCount;
        public int LeafMinTriCount = int.MaxValue;

        public void RecordNode(int depth, bool isLeaf, int triCount = 0)
        {
            TotalNodeCount++;

            if (isLeaf)
            {
                LeafNodeCount++;
                LeafDepthSum += depth;
                LeafDepthMin = Mathf.Min(LeafDepthMin, depth);
                LeafDepthMax = Mathf.Max(LeafDepthMax, depth);
                TriangleCount += triCount;

                LeafMaxTriCount = Mathf.Max(LeafMaxTriCount, triCount);
                LeafMinTriCount = Mathf.Min(LeafMinTriCount, triCount);
            }
        }


        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Time (BVH): {TimeMs} ms");
            sb.AppendLine($"Triangles: {TriangleCount}");
            sb.AppendLine($"Node Count: {TotalNodeCount}");
            sb.AppendLine($"Leaf Count: {LeafNodeCount}");
            sb.AppendLine($"Leaf Depth:");
            sb.AppendLine($" - Min: {LeafDepthMin}");
            sb.AppendLine($" - Max: {LeafDepthMax}");
            sb.AppendLine($" - Mean: {LeafDepthSum / (float)LeafNodeCount:0.####}");
            sb.AppendLine($"Leaf Tris:");
            sb.AppendLine($" - Min: {LeafMinTriCount}");
            sb.AppendLine($" - Max: {LeafMaxTriCount}");
            sb.AppendLine($" - Mean: {TriangleCount / (float)LeafNodeCount:0.####}");

            return sb.ToString();
        }
    }
}
