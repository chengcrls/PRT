using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PRT.Editor
{
    public static class CubemapBuilder
    {
        [MenuItem("PRT/Build Cubemaps From Assets/cubemap")] 
        public static void BuildCubemaps()
        {
            string root = "Assets/PRT/cubemap";
            if (!AssetDatabase.IsValidFolder(root))
            {
                // Fallback to common typo the user mentioned
                if (AssetDatabase.IsValidFolder("Asset/cubemap"))
                    root = "Asset/cubemap";
                else
                {
                    EditorUtility.DisplayDialog("PRT", $"Folder not found: {root}", "OK");
                    return;
                }
            }

            var folders = new List<string> { root };
            folders.AddRange(AssetDatabase.GetSubFolders(root));

            int built = 0;
            foreach (var folder in folders)
            {
                if (TryBuildCubemapInFolder(folder))
                    built++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("PRT", $"Cubemap build complete. Built {built} asset(s).", "OK");
        }
        private static Color[] FlipY(Texture2D tex)
        {
            var w = tex.width;
            var h = tex.height;
            var src = tex.GetPixels();
            var dst = new Color[src.Length];
            for (int y = 0; y < h; y++)
            {
                Array.Copy(src, y * w, dst, (h - 1 - y) * w, w);
            }
            return dst;
        }
        private static bool TryBuildCubemapInFolder(string folder)
        {
            // Find textures and map by face key
            // Supported keys: posx/negx/posy/negy/posz/negz (case-insensitive)
            var guidList = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
            if (guidList == null || guidList.Length == 0)
                return false;

            var faceMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                {"posx", null}, {"negx", null},
                {"posy", null}, {"negy", null},
                {"posz", null}, {"negz", null}
            };

            foreach (var guid in guidList)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                foreach (var key in faceMap.Keys.ToList())
                {
                    if (file.Contains(key))
                    {
                        faceMap[key] = path;
                    }
                }
            }

            if (faceMap.Values.Any(v => string.IsNullOrEmpty(v)))
            {
                // Not a full set; skip quietly
                return false;
            }

            // Load textures and ensure readable
            var faces = new (string key, CubemapFace face)[]
            {
                ("posx", CubemapFace.PositiveX),
                ("negx", CubemapFace.NegativeX),
                ("posy", CubemapFace.PositiveY),
                ("negy", CubemapFace.NegativeY),
                ("posz", CubemapFace.PositiveZ),
                ("negz", CubemapFace.NegativeZ),
            };

            var loaded = new Dictionary<CubemapFace, Texture2D>();
            try
            {
                foreach (var (key, face) in faces)
                {
                    var path = faceMap[key];
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer != null)
                    {
                        bool changed = false;
                        if (!importer.isReadable) { importer.isReadable = true; changed = true; }
                        if (importer.mipmapEnabled) { importer.mipmapEnabled = false; changed = true; }
                        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                        {
                            importer.textureCompression = TextureImporterCompression.Uncompressed; changed = true;
                        }
                        if (changed)
                        {
                            importer.SaveAndReimport();
                        }
                    }

                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (tex == null)
                    {
                        Debug.LogWarning($"PRT: Failed to load texture at {path}");
                        return false;
                    }
                    loaded[face] = tex;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"PRT: Error preparing textures in {folder}: {e.Message}");
                return false;
            }

            // Validate sizes
            int size = loaded.First().Value.width;
            foreach (var kv in loaded)
            {
                if (kv.Value.width != kv.Value.height)
                {
                    Debug.LogWarning($"PRT: Texture for {kv.Key} is not square: {AssetDatabase.GetAssetPath(kv.Value)}");
                    return false;
                }
                if (kv.Value.width != size)
                {
                    Debug.LogWarning($"PRT: Face sizes mismatch in {folder}. Skipping.");
                    return false;
                }
            }

            // Build cubemap
            var cube = new Cubemap(size, TextureFormat.RGBA32, false);
            foreach (var (key, face) in faces)
            {
                var tex = loaded[face];
                var cols = FlipY(tex);
                cube.SetPixels(cols, face, 0);
            }
            cube.Apply(false, false);

            // Save asset
            var folderName = Path.GetFileName(folder.TrimEnd('/'));
            if (string.IsNullOrEmpty(folderName)) folderName = "Cubemap";
            var outPath = Path.Combine(folder, folderName + ".cubemap").Replace("\\", "/");

            var existing = AssetDatabase.LoadAssetAtPath<Cubemap>(outPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(cube, outPath);
                Debug.Log($"PRT: Created {outPath}");
            }
            else
            {
                EditorUtility.CopySerialized(cube, existing);
                UnityEngine.Object.DestroyImmediate(cube);
                Debug.Log($"PRT: Updated {outPath}");
            }

            // Highlight folder
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folder));
            return true;
        }
    }
}

