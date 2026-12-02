using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Unity2DGems.PixelTreeWind.Editor
{
    /// <summary>
    /// Generates crisp OpenGL tangent-space convex dome normal maps (+X right, +Y up, +Z camera-facing)
    /// for selected pixel-art leaf sprites, imports them uncompressed with Point filtering, and binds
    /// each map into the sprite's _NormalMap secondary texture slot.
    /// </summary>
    public static class PixelLeafNormalGenerator
    {
        const float NormalStrength = 1.65f;
        static readonly string[] Platforms = { "Standalone", "Android", "iPhone", "WebGL" };

        [MenuItem("Tools/Unity2DGems/Pixel Tree Wind/Generate & Bind OpenGL Leaf Normal Maps")]
        public static void GenerateForSelectedTextures()
        {
            var textures = Selection.GetFiltered<Texture2D>(SelectionMode.Assets);
            if (textures == null || textures.Length == 0)
            {
                Debug.LogWarning("[PixelLeafNormalGenerator] Select one or more leaf PNG sprites in the Project window first.");
                return;
            }

            int processed = 0;
            foreach (var tex in textures)
            {
                string colorPath = AssetDatabase.GetAssetPath(tex);
                if (string.IsNullOrEmpty(colorPath) || !colorPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (colorPath.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase))
                    continue;

                string dir = Path.GetDirectoryName(colorPath).Replace('\\', '/');
                string stem = Path.GetFileNameWithoutExtension(colorPath);
                string normDir = dir + "/NormalMap_OpenGL";
                string normPath = normDir + "/" + stem + "_n.png";

                Directory.CreateDirectory(normDir);
                byte[] pngBytes = BuildOpenGlNormalPng(File.ReadAllBytes(colorPath));
                File.WriteAllBytes(normPath, pngBytes);

                AssetDatabase.ImportAsset(normPath, ImportAssetOptions.ForceSynchronousImport);
                var ni = AssetImporter.GetAtPath(normPath) as TextureImporter;
                if (ni != null)
                {
                    ni.textureType = TextureImporterType.NormalMap;
                    ni.spriteImportMode = SpriteImportMode.None;
                    ni.convertToNormalmap = false;
                    ni.flipGreenChannel = false;
                    ni.sRGBTexture = false;
                    ni.mipmapEnabled = false;
                    ni.alphaSource = TextureImporterAlphaSource.FromInput;
                    ni.alphaIsTransparency = false;
                    ni.filterMode = FilterMode.Point;
                    ni.wrapMode = TextureWrapMode.Clamp;
                    ni.npotScale = TextureImporterNPOTScale.None;
                    ni.textureCompression = TextureImporterCompression.Uncompressed;
                    ni.crunchedCompression = false;
                    foreach (string p in Platforms) ni.ClearPlatformTextureSettings(p);
                    var plat = ni.GetDefaultPlatformTextureSettings();
                    plat.format = TextureImporterFormat.RGBA32;
                    plat.textureCompression = TextureImporterCompression.Uncompressed;
                    ni.SetPlatformTextureSettings(plat);
                    ni.SaveAndReimport();
                }

                var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);
                var ci = AssetImporter.GetAtPath(colorPath) as TextureImporter;
                if (ci != null && normalTex != null)
                {
                    var sec = (ci.secondarySpriteTextures ?? Array.Empty<SecondarySpriteTexture>())
                        .Where(t => t.name != "_NormalMap")
                        .ToList();
                    sec.Add(new SecondarySpriteTexture { name = "_NormalMap", texture = normalTex });
                    ci.secondarySpriteTextures = sec.ToArray();
                    ci.SaveAndReimport();
                    processed++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[PixelLeafNormalGenerator] Generated & bound OpenGL _NormalMap for {processed} leaf sprite(s). " +
                      "If your leaves are packed in a SpriteAtlas, repack the atlas so the ?_NormalMap page is updated.");
        }

        /// <summary>
        /// Derives a pixel-exact OpenGL tangent-space normal map from an RGBA leaf PNG:
        /// 72% exact Euclidean Distance Transform convex pillow dome + 28% interior luminance micro-relief.
        /// </summary>
        static byte[] BuildOpenGlNormalPng(byte[] sourcePng)
        {
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!src.LoadImage(sourcePng))
                    throw new InvalidDataException("Failed to decode source PNG.");

                int w = src.width, h = src.height;
                var px = src.GetPixels32();
                var mask = new bool[w * h];
                var luma = new float[w * h];
                float lMin = 1f, lMax = 0f;

                for (int i = 0; i < w * h; i++)
                {
                    mask[i] = px[i].a > 128;
                    float l = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f;
                    luma[i] = l;
                    if (mask[i])
                    {
                        if (l < lMin) lMin = l;
                        if (l > lMax) lMax = l;
                    }
                }

                // Exact Euclidean Distance Transform to nearest transparent boundary pixel (1px padded border).
                var edt = new float[w * h];
                float maxDist = 1f;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    if (!mask[idx]) continue;
                    int minD2 = int.MaxValue;
                    for (int by = -1; by <= h; by++)
                    for (int bx = -1; bx <= w; bx++)
                    {
                        bool outside = bx < 0 || by < 0 || bx >= w || by >= h || !mask[by * w + bx];
                        if (!outside) continue;
                        int dx = bx - x, dy = by - y;
                        int d2 = dx * dx + dy * dy;
                        if (d2 < minD2) minD2 = d2;
                    }
                    float d = Mathf.Sqrt(minD2);
                    edt[idx] = d;
                    if (d > maxDist) maxDist = d;
                }

                var height = new float[w * h];
                float lSpan = Mathf.Max(0.08f, lMax - lMin);
                for (int i = 0; i < w * h; i++)
                {
                    if (!mask[i]) continue;
                    float dome = Mathf.Sqrt(Mathf.Clamp01(edt[i] / maxDist));
                    float relief = Mathf.Clamp01((luma[i] - lMin) / lSpan);
                    height[i] = 0.72f * dome + 0.28f * relief;
                }

                Func<int, int, float> sampleH = (sx, sy) =>
                    (sx < 0 || sy < 0 || sx >= w || sy >= h) ? 0f : height[sy * w + sx];

                var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var outPx = new Color32[w * h];
                try
                {
                    // Note: Unity Texture2D y=0 is BOTTOM, y=h-1 is TOP (unlike top-down image arrays!).
                    // Higher height above (y+1) -> outward normal leans DOWN (-Y); higher height below (y-1) -> leans UP (+Y).
                    for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int idx = y * w + x;
                        if (!mask[idx])
                        {
                            outPx[idx] = new Color32(0, 0, 0, 0);
                            continue;
                        }

                        float gx = ((sampleH(x + 1, y - 1) + 2f * sampleH(x + 1, y) + sampleH(x + 1, y + 1)) -
                                    (sampleH(x - 1, y - 1) + 2f * sampleH(x - 1, y) + sampleH(x - 1, y + 1))) / 8f;
                        float gy = ((sampleH(x - 1, y + 1) + 2f * sampleH(x, y + 1) + sampleH(x + 1, y + 1)) -
                                    (sampleH(x - 1, y - 1) + 2f * sampleH(x, y - 1) + sampleH(x + 1, y - 1))) / 8f;

                        // OpenGL tangent-space normal (+X right, +Y up, +Z camera): n = normalize(-dh/dx, -dh/dy_up, 1)
                        Vector3 n = new Vector3(-gx * NormalStrength, -gy * NormalStrength, 1f).normalized;
                        outPx[idx] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                            255);
                    }
                    outTex.SetPixels32(outPx);
                    outTex.Apply();
                    return outTex.EncodeToPNG();
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(outTex);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(src);
            }
        }
    }
}
