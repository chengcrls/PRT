using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using Random = UnityEngine.Random;

namespace PRT.Editor
{
    struct LightTransportData
    {
        public Vector3 sh1;
        public Vector3 sh2;
        public Vector3 sh3;
        public Vector3 sh4;
        public Vector3 sh5;
        public Vector3 sh6;
        public Vector3 sh7;
        public Vector3 sh8;
        public Vector3 sh9;
    }
    public class PRTPrecomputeWindow : EditorWindow
    {
        [MenuItem("PRT/Precompute Window")] private static void Open() => GetWindow<PRTPrecomputeWindow>(false, "PRT Precompute");

        // Environment
        private Cubemap _envCubemap;
        private string _envAssetPath = "Assets/PRT/Outputs/PRT_EnvironmentSH.asset";

        // Transport
        private MeshFilter _targetMeshFilter;
        private ComputeShader _LightTransportBaked;
        private int _samples = 256;
        private bool _shadowed = false;
        private bool _interReflection = false;
        private int _numRaysPerPoint = 1000;
        private int _maxBounceCount = 3;
        private string _meshSavePath = "Assets/PRT/Outputs";
        private Texture2D _albedoTexture;
        private float _baseColor;
        
        private Vector2 _scroll;

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            GUILayout.Label("Environment SH (Order 2)", EditorStyles.boldLabel);
            _envCubemap = (Cubemap)EditorGUILayout.ObjectField("Cubemap", _envCubemap, typeof(Cubemap), false);
            _envAssetPath = EditorGUILayout.TextField("Save As", _envAssetPath);
            if (GUILayout.Button("Project Cubemap to SH (9 coeffs per channel)"))
            {
                if (_envCubemap == null)
                {
                    EditorUtility.DisplayDialog("PRT", "Please assign a Cubemap.", "OK");
                }
                else
                {
                    ProjectEnvironmentSH();
                }
            }

            EditorGUILayout.Space(12);
            GUILayout.Label("Transport Precompute (Per-Vertex SH9)", EditorStyles.boldLabel);
            _targetMeshFilter = (MeshFilter)EditorGUILayout.ObjectField("Target MeshFilter", _targetMeshFilter, typeof(MeshFilter), true);
            _albedoTexture = (Texture2D)EditorGUILayout.ObjectField("Albedo Texture", _albedoTexture, typeof(Texture2D), true);
            _baseColor = EditorGUILayout.Slider("Base Color", _baseColor,0,1);
            _LightTransportBaked = (ComputeShader)EditorGUILayout.ObjectField(_LightTransportBaked, typeof(ComputeShader), true);
            _samples = EditorGUILayout.IntSlider("Samples per Vertex", Mathf.Max(16, _samples), 16, 4096);
            _shadowed = EditorGUILayout.Toggle("Shadowed (Raycast Visibility)", _shadowed);
            _interReflection = EditorGUILayout.Toggle("InterReflect", _interReflection);
            using (new EditorGUI.DisabledGroupScope(!_interReflection))
            {
                _numRaysPerPoint = EditorGUILayout.IntField("Number of rays per point", _numRaysPerPoint);
                _maxBounceCount = EditorGUILayout.IntField("Max bounce count", _maxBounceCount);
            }

            _meshSavePath = EditorGUILayout.TextField("Save Mesh Copy To", _meshSavePath);
            if (GUILayout.Button("Bake Transport (writes SH9 into UV2/3/4)"))
            {
                if (_targetMeshFilter == null || _targetMeshFilter.sharedMesh == null)
                {
                    EditorUtility.DisplayDialog("PRT", "Please assign a MeshFilter with a Mesh.", "OK");
                }
                else
                {
                    BakeTransport();
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private static LayerMask LayerMaskField(string label, LayerMask selected)
        {
            var layers = InternalEditorUtility.layers;
            var layerNumbers = new int[layers.Length];
            for (int i = 0; i < layers.Length; i++)
                layerNumbers[i] = LayerMask.NameToLayer(layers[i]);

            int maskWithoutEmpty = 0;
            for (int i = 0; i < layerNumbers.Length; i++)
            {
                if (((selected.value >> layerNumbers[i]) & 1) == 1)
                    maskWithoutEmpty |= 1 << i;
            }
            maskWithoutEmpty = EditorGUILayout.MaskField(label, maskWithoutEmpty, layers);
            int mask = 0;
            for (int i = 0; i < layerNumbers.Length; i++)
            {
                if ((maskWithoutEmpty & (1 << i)) != 0)
                    mask |= 1 << layerNumbers[i];
            }
            selected.value = mask;
            return selected;
        }

        private void ProjectEnvironmentSH()
        {
            var size = _envCubemap.width; // assume square faces
            var faces = new[]
            {
                CubemapFace.PositiveX, CubemapFace.NegativeX,
                CubemapFace.PositiveY, CubemapFace.NegativeY,
                CubemapFace.PositiveZ, CubemapFace.NegativeZ
            };

            double[] Lr = new double[9];
            double[] Lg = new double[9];
            double[] Lb = new double[9];
            float[] y = new float[9];

            foreach (var face in faces)
            {
                var cols = _envCubemap.GetPixels(face);
                for (int yPix = 0; yPix < size; yPix++)
                {
                    for (int xPix = 0; xPix < size; xPix++)
                    {
                        int idx = yPix * size + xPix;
                        var c = cols[idx];
                        // Texel center in [-1,1]
                        float u = (2f * (xPix + 0.5f) / size) - 1f;
                        float v = (2f * (yPix + 0.5f) / size) - 1f;
                        Vector3 dir = PRT.SH.FaceUVToDir(face, u, v);
                        PRT.SH.EvalBasis9(dir, y);
                        double dOmega = PRT.SH.TexelSolidAngle(xPix, yPix, size);
                        for (int i = 0; i < 9; i++)
                        {
                            Lr[i] += c.r * y[i] * dOmega;
                            Lg[i] += c.g * y[i] * dOmega;
                            Lb[i] += c.b * y[i] * dOmega;
                        }
                    }
                }
            }

            // Pack into asset
            var asset = ScriptableObject.CreateInstance<PRT.PRTEnvironmentSH>();
            asset.r = new Vector4[3]; asset.g = new Vector4[3]; asset.b = new Vector4[3];
            asset.r[0] = new Vector4((float)Lr[0], (float)Lr[1], (float)Lr[2], (float)Lr[3]);
            asset.r[1] = new Vector4((float)Lr[4], (float)Lr[5], (float)Lr[6], (float)Lr[7]);
            asset.r[2] = new Vector4((float)Lr[8], 0, 0, 0);
            asset.g[0] = new Vector4((float)Lg[0], (float)Lg[1], (float)Lg[2], (float)Lg[3]);
            asset.g[1] = new Vector4((float)Lg[4], (float)Lg[5], (float)Lg[6], (float)Lg[7]);
            asset.g[2] = new Vector4((float)Lg[8], 0, 0, 0);
            asset.b[0] = new Vector4((float)Lb[0], (float)Lb[1], (float)Lb[2], (float)Lb[3]);
            asset.b[1] = new Vector4((float)Lb[4], (float)Lb[5], (float)Lb[6], (float)Lb[7]);
            asset.b[2] = new Vector4((float)Lb[8], 0, 0, 0);

            Directory.CreateDirectory(Path.GetDirectoryName(_envAssetPath));
            AssetDatabase.CreateAsset(asset, _envAssetPath);
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(asset);
            Debug.Log($"PRT: Saved environment SH to {_envAssetPath}");
        }

        private void BakeTransport()
        {
            bool useTexture = _albedoTexture != null;
            var mf = _targetMeshFilter;
            var mesh = mf.sharedMesh;
            int vcount = mesh.vertexCount;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var indices = mesh.triangles;
            var uvs = mesh.uv;
            if (normals == null || normals.Length != vcount)
            {
                Debug.LogWarning("PRT: Mesh has no normals. Recalculating.");
                mesh.RecalculateNormals();
                normals = mesh.normals;
            }

            // Progress tracking
            double totalWork = (double)Mathf.Max(1, vcount) * Mathf.Max(1, _samples) * Mathf.Max(1, _samples);
            long workDone = 0;
            int updateStride = Mathf.Max(1, _samples); // update roughly once per row of samples
            EditorUtility.DisplayProgressBar("PRT Bake", "Preparing...", 0f);
            
            // Setup occluders if needed
            List<MeshCollider> tempColliders = null;
            try
            {
                var shValue = new float[9];
                var localToWorld = mf.transform.localToWorldMatrix;
                //var bvh = MeshBVH.Build(mesh, localToWorld);
                BVH bvh = new (vertices, indices, normals, uvs);
                
                // for (int vi = 0; vi < vcount; vi++)
                // {
                //     var pWS = localToWorld.MultiplyPoint3x4(vertices[vi]);
                //     var nWS = localToWorld.MultiplyVector(normals[vi]).normalized;
                //
                //     double c0d=0, c1d=0, c2d=0, c3d=0, c4d=0, c5d=0, c6d=0, c7d=0, c8d=0;
                //
                //     Func<float, float, float> shFunc = (phi, theta) =>
                //     {
                //         Vector3 wi = SH.ToVector(phi, theta);
                //         float H = Vector3.Dot(wi.normalized, nWS);
                //
                //         if (!_shadowed)
                //             return Mathf.Max(H, 0f);
                //
                //         // BVH-accelerated exact triangle test against the same mesh (self-occlusion), skipping the originating vertex
                //         //if (H > 0f && !bvh.RayAnyHit(pWS, wi.normalized, vi, 0.001f, Mathf.Infinity))
                //         if (H > 0f && !bvh.RayTriangleBVH(new BVH.Ray(pWS+nWS*0.00001f, wi.normalized), float.PositiveInfinity, 0, 0))
                //             return H;
                //
                //         return 0f;
                //     };
                //
                //
                //     for (int t = 0; t < _samples; t++)
                //     {
                //         for(int p = 0; p < _samples; p++)
                //         {
                //             float u = Random.value;
                //             float alpha = (t+u)/_samples;
                //             float beta = (p+u)/_samples;
                //
                //             float phi = 2*Mathf.PI*beta;
                //             float theta = Mathf.Acos(2.0f*alpha-1.0f);
                //
                //             float funcVaule = shFunc(phi,theta);
                //
                //             Vector3 wi = SH.ToVector(phi, theta);
                //
                //
                //             PRT.SH.EvalBasis9(wi, shValue);
                //             c0d += funcVaule * shValue[0]; c1d += funcVaule * shValue[1]; c2d += funcVaule * shValue[2]; c3d += funcVaule * shValue[3];
                //             c4d += funcVaule * shValue[4]; c5d += funcVaule * shValue[5]; c6d += funcVaule * shValue[6]; c7d += funcVaule * shValue[7]; c8d += funcVaule * shValue[8];
                //
                //             // Progress update (throttled by stride)
                //             workDone++;
                //             if ((workDone % updateStride) == 0)
                //             {
                //                 float progress = (float)(workDone / totalWork);
                //                 EditorUtility.DisplayProgressBar(
                //                     "PRT Bake",
                //                     $"Baking {vi + 1}/{vcount} vertices, sample {(t * _samples + p + 1)}/{_samples * _samples}",
                //                     Mathf.Clamp01(progress));
                //             }
                //         }
                //     }
                //
                //     double scale = 4 * Math.PI / (_samples * _samples);
                //     t0[vi] = new Vector4((float)(c0d*scale), (float)(c1d*scale), (float)(c2d*scale), (float)(c3d*scale));
                //     t1[vi] = new Vector4((float)(c4d*scale), (float)(c5d*scale), (float)(c6d*scale), (float)(c7d*scale));
                //     t2[vi] = new Vector4((float)(c8d*scale), 0,0,0);
                // }
                
                
                var lightBuffer = new ComputeBuffer(vcount, Marshal.SizeOf<LightTransportData>());
                var Triangles = new ComputeBuffer(indices.Length/3,Marshal.SizeOf<BVH.Triangle>());
                var Nodes = new ComputeBuffer(bvh.allNodes.NodeCount, Marshal.SizeOf<BVH.Node>());
                var Points = new ComputeBuffer(vcount, Marshal.SizeOf<BVH.Point>());
                
                LightTransportData[] sh = new LightTransportData[vcount];
                lightBuffer.SetData(sh);
                Triangles.SetData(bvh.GetTriangles());
                Nodes.SetData(bvh.GetNodes());
                Points.SetData(bvh.GetPoints());
                
                int Interreflection = _LightTransportBaked.FindKernel("PathTracing");
                _LightTransportBaked.SetBuffer(Interreflection, "lightBuffer", lightBuffer);
                _LightTransportBaked.SetBuffer(Interreflection, "Triangles", Triangles);
                _LightTransportBaked.SetBuffer(Interreflection, "Nodes", Nodes);
                _LightTransportBaked.SetBuffer(Interreflection, "Points", Points);
                if(useTexture)
                    _LightTransportBaked.SetTexture(Interreflection, "albedoMap", _albedoTexture);
                else
                    _LightTransportBaked.SetTexture(Interreflection, "albedoMap",Texture2D.whiteTexture);
                _LightTransportBaked.SetFloat("baseColor", _baseColor);
                _LightTransportBaked.SetBool("useTexture",useTexture);
                
                float row = Mathf.Floor(Mathf.Sqrt(vcount));
                int threadGroupX = Mathf.CeilToInt(row/8);
                int threadGroupY = Mathf.CeilToInt(vcount/(float)threadGroupX/8.0f/8.0f);
                
                _LightTransportBaked.SetInt("MaxBounceCount",_maxBounceCount);
                _LightTransportBaked.SetInt("NumRaysPerPoint",_numRaysPerPoint);
                _LightTransportBaked.SetInt("rowSize",threadGroupX*8);
                _LightTransportBaked.SetInt("pointCount", vcount);
                
                _LightTransportBaked.Dispatch(Interreflection, threadGroupX,threadGroupY,1);
                
                lightBuffer.GetData(sh);
                var outMesh = Instantiate(mesh);
                if (!useTexture)
                {
                    var t1 = new Vector4[vcount]; // c0..c3
                    var t2 = new Vector4[vcount]; // c4..c7
                    var t3 = new Vector4[vcount]; // c8 in x
                    for (int i = 0; i < vcount; i++)
                    {
                        t1[i] = new Vector4(sh[i].sh1.x, sh[i].sh2.x, sh[i].sh3.x, sh[i].sh4.x);
                        t2[i] = new Vector4(sh[i].sh5.x, sh[i].sh6.x, sh[i].sh7.x, sh[i].sh8.x);
                        t3[i] = new Vector4(sh[i].sh9.x, 0, 0, 0);
                    }

                    // Save mesh copy with UV2/3/4
                    outMesh.name = mesh.name + (_shadowed ? "_PRT_Shadowed" : "_PRT_InterReflect");
                    outMesh.SetUVs(1, new List<Vector4>(t1));
                    outMesh.SetUVs(2, new List<Vector4>(t2));
                    outMesh.SetUVs(3, new List<Vector4>(t3));
                }
                else
                {
                    var t1 = new Vector4[vcount];
                    var t2 = new Vector4[vcount];
                    var t3 = new Vector4[vcount];
                    var t4 = new Vector4[vcount];
                    var t5 = new Vector4[vcount];
                    var t6 = new Vector4[vcount];
                    var t7 = new Vector4[vcount];
                    for (int i = 0; i < vcount; i++)
                    {
                        t1[i] = new Vector4(sh[i].sh1.x, sh[i].sh2.x, sh[i].sh3.x, sh[i].sh4.x);
                        t2[i] = new Vector4(sh[i].sh5.x, sh[i].sh6.x, sh[i].sh7.x, sh[i].sh8.x);
                        t7[i].x = sh[i].sh9.x;
                        t3[i] = new Vector4(sh[i].sh1.y, sh[i].sh2.y, sh[i].sh3.y, sh[i].sh4.y);
                        t4[i] = new Vector4(sh[i].sh5.y, sh[i].sh6.y, sh[i].sh7.y, sh[i].sh8.y);
                        t7[i].y = sh[i].sh9.y;
                        t5[i] = new Vector4(sh[i].sh1.z, sh[i].sh2.z, sh[i].sh3.z, sh[i].sh4.z);
                        t6[i] = new Vector4(sh[i].sh5.z, sh[i].sh6.z, sh[i].sh7.z, sh[i].sh8.z);
                        t7[i].y = sh[i].sh9.z;
                    }
                    outMesh.name = mesh.name + (_shadowed ? "_PRT_Shadowed" : "_PRT_InterReflect_Texture");
                    outMesh.SetUVs(1, new List<Vector4>(t1));
                    outMesh.SetUVs(2, new List<Vector4>(t2));
                    outMesh.SetUVs(3, new List<Vector4>(t3));                    
                    outMesh.SetUVs(4, new List<Vector4>(t4));
                    outMesh.SetUVs(5, new List<Vector4>(t5));
                    outMesh.SetUVs(6, new List<Vector4>(t6));
                    outMesh.SetUVs(7, new List<Vector4>(t7));
               }

                lightBuffer.Release();
                Triangles.Release();
                Nodes.Release();
                Points.Release();

                EditorUtility.DisplayProgressBar("PRT Bake", "Saving mesh asset...", 0.98f);
                Directory.CreateDirectory(_meshSavePath);
                string assetPath = Path.Combine(_meshSavePath, outMesh.name + ".asset");
                AssetDatabase.CreateAsset(outMesh, assetPath);
                AssetDatabase.SaveAssets();
                EditorGUIUtility.PingObject(outMesh);
                Debug.Log($"PRT: Saved mesh with transport to {assetPath}");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (tempColliders != null)
                {
                    foreach (var c in tempColliders)
                    {
                        if (c != null)
                        {
                            // Only remove if we added? For simplicity, keep colliders; or mark hideFlags?
                            // Here we keep them to avoid destroying user components unexpectedly.
                        }
                    }
                }
            }
        }
    }
}
