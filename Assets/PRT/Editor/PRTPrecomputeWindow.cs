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
        private ComputeShader _lightTransportBaked;
        private ReflectionMode _reflectionMode = ReflectionMode.SingleBounce;
        private int _samples = 256;
        private bool _shadowed = false;
        private int _maxBounceCount = 3;
        private string _meshSavePath = "Assets/PRT/Outputs";
        private Texture2D _albedoTexture;
        private Color _baseColor = Color.white;
        
        private Vector2 _scroll;

        private enum ReflectionMode
        {
            SingleBounce,
            MultiBounce
        }
        private void OnGUI()
        {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        // Environment SH
        GUILayout.Label("Environment SH (Order 2)", EditorStyles.boldLabel);
        _envCubemap = (Cubemap)EditorGUILayout.ObjectField("Cubemap", _envCubemap, typeof(Cubemap), false);
        _envAssetPath = EditorGUILayout.TextField("Save As", _envAssetPath);
        if (GUILayout.Button("Project Cubemap to SH (9 coeffs per channel)"))
        {
            if (_envCubemap == null)
                EditorUtility.DisplayDialog("PRT", "Please assign a Cubemap.", "OK");
            else
                ProjectEnvironmentSH();
        }

        EditorGUILayout.Space(12);
        GUILayout.Label("Transport Precompute (Per-Vertex SH9)", EditorStyles.boldLabel);
        _targetMeshFilter = (MeshFilter)EditorGUILayout.ObjectField("Target MeshFilter", _targetMeshFilter, typeof(MeshFilter), true);
        _albedoTexture = (Texture2D)EditorGUILayout.ObjectField("Albedo Texture", _albedoTexture, typeof(Texture2D), true);
        _lightTransportBaked = (ComputeShader)EditorGUILayout.ObjectField("Compute Shader", _lightTransportBaked, typeof(ComputeShader), true);
        EditorGUILayout.Space(16);
        _baseColor = EditorGUILayout.ColorField("Base Color", _baseColor);
        _samples = EditorGUILayout.IntSlider("Samples per Vertex", Mathf.Max(16, _samples), 16, 4096);
        EditorGUILayout.Space(16);
        // --- 新增下拉框 ---
        _reflectionMode = (ReflectionMode)EditorGUILayout.EnumPopup("Reflection Mode", _reflectionMode);

        // --- 根据反射模式显示不同参数 ---
        if (_reflectionMode == ReflectionMode.SingleBounce)
        {
            _shadowed = EditorGUILayout.Toggle("Shadowed (Raycast Visibility)", _shadowed);
        }
        else // MultiBounce
        {
            _maxBounceCount = EditorGUILayout.IntField("Max bounce count", _maxBounceCount);
        }

        _meshSavePath = EditorGUILayout.TextField("Save Mesh Copy To", _meshSavePath);
        if (GUILayout.Button("Bake Transport (writes SH9 into UV2/3/4)"))
        {
            if (_targetMeshFilter == null || _targetMeshFilter.sharedMesh == null)
                EditorUtility.DisplayDialog("PRT", "Please assign a MeshFilter with a Mesh.", "OK");
            else
                BakeTransport();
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
            
            BVH bvh = new (vertices, indices, normals, uvs);
            
            var lightBuffer = new ComputeBuffer(vcount, Marshal.SizeOf<LightTransportData>());
            var Triangles = new ComputeBuffer(indices.Length/3,Marshal.SizeOf<BVH.Triangle>());
            var Nodes = new ComputeBuffer(bvh.allNodes.NodeCount, Marshal.SizeOf<BVH.Node>());
            var Points = new ComputeBuffer(vcount, Marshal.SizeOf<BVH.Point>());
            
            LightTransportData[] sh = new LightTransportData[vcount];
            lightBuffer.SetData(sh);
            Triangles.SetData(bvh.GetTriangles());
            Nodes.SetData(bvh.GetNodes());
            Points.SetData(bvh.GetPoints());
            
            int MultiBounce = _lightTransportBaked.FindKernel("MultiBounce");
            int SingleBounce = _lightTransportBaked.FindKernel("SingleBounce");
            
            float row = Mathf.Floor(Mathf.Sqrt(vcount));
            int threadGroupX = Mathf.CeilToInt(row/8);
            int threadGroupY = Mathf.CeilToInt(vcount/(float)threadGroupX/8.0f/8.0f);
            
            _lightTransportBaked.SetInt("MaxBounceCount",_maxBounceCount);
            _lightTransportBaked.SetInt("NumRaysPerPoint",_samples);
            _lightTransportBaked.SetInt("rowSize",threadGroupX*8);
            _lightTransportBaked.SetInt("pointCount", vcount);
            _lightTransportBaked.SetVector("baseColor", new Vector3(_baseColor.r, _baseColor.g, _baseColor.b));
            _lightTransportBaked.SetBool("useTexture",useTexture);
            
            if (_reflectionMode==ReflectionMode.MultiBounce)
            {
                _lightTransportBaked.SetBuffer(MultiBounce, "lightBuffer", lightBuffer);
                _lightTransportBaked.SetBuffer(MultiBounce, "Triangles", Triangles);
                _lightTransportBaked.SetBuffer(MultiBounce, "Nodes", Nodes);
                _lightTransportBaked.SetBuffer(MultiBounce, "Points", Points);
                if(useTexture)
                    _lightTransportBaked.SetTexture(MultiBounce, "albedoMap", _albedoTexture);
                else
                    _lightTransportBaked.SetTexture(MultiBounce, "albedoMap",Texture2D.whiteTexture);
                
                _lightTransportBaked.Dispatch(MultiBounce, threadGroupX,threadGroupY,1);
            }
            else if(_reflectionMode==ReflectionMode.SingleBounce)
            {
                _lightTransportBaked.SetBool("shadow",_shadowed);
                
                _lightTransportBaked.SetBuffer(SingleBounce, "lightBuffer", lightBuffer);
                _lightTransportBaked.SetBuffer(SingleBounce, "Triangles", Triangles);
                _lightTransportBaked.SetBuffer(SingleBounce, "Nodes", Nodes);
                _lightTransportBaked.SetBuffer(SingleBounce, "Points", Points);
                if(useTexture)
                    _lightTransportBaked.SetTexture(SingleBounce, "albedoMap", _albedoTexture);
                else
                    _lightTransportBaked.SetTexture(SingleBounce, "albedoMap",Texture2D.whiteTexture);
                
                _lightTransportBaked.Dispatch(SingleBounce, threadGroupX,threadGroupY,1);
            }

            
            lightBuffer.GetData(sh);
            var outMesh = Instantiate(mesh);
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
                    t7[i].z = sh[i].sh9.z;
                }

                string name="";
                if (_reflectionMode == ReflectionMode.MultiBounce)
                {
                    name = "PRT_InterReflect";
                    name += useTexture ? "useTexture" : "";
                }
                else if (_reflectionMode == ReflectionMode.SingleBounce)
                {
                    name  = "PRT_SingleBounce";
                    name += _shadowed ? "_shadow" : "";
                    name += useTexture ? "_useTexture" : "";
                }
                outMesh.name = mesh.name + name;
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
    }
}
