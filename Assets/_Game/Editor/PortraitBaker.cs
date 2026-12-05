using System.IO;
using DiceMania.Data;
using DiceMania.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DiceMania.EditorTools
{
    /// <summary>
    /// Bakes the codex portraits: every hero (the Player model in the hero's colour) and every enemy and boss (its
    /// Enemy_&lt;id&gt; model or shape, in its colour) rendered with the game's own ink shader into
    /// <c>Assets/_Game/Resources/Portraits/hero_&lt;id&gt;.png</c> / <c>enemy_&lt;id&gt;.png</c> (transparent background).
    /// Re-run after changing a model prefab or adding a hero / enemy row; the codex shows a coloured initial until then.
    /// CLI: -executeMethod DiceMania.EditorTools.PortraitBaker.BakeBatch (needs graphics, so no -nographics).
    /// </summary>
    public static class PortraitBaker
    {
        public const string Dir = "Assets/_Game/Resources/Portraits";
        const int Size = 256;

        [MenuItem("Dice Mania/Setup/Bake Codex Portraits", priority = 63)]
        public static void BakeMenu() => Bake();

        public static void BakeBatch()
        {
            int made = Bake();
            EditorApplication.Exit(made > 0 ? 0 : 1);
        }

        public static int Bake()
        {
            GameDatabase.Load();
            Directory.CreateDirectory(Dir);
            var scene = EditorSceneManager.NewPreviewScene();
            var rt = new RenderTexture(Size * 2, Size * 2, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            var camGo = new GameObject("PortraitCamera");
            SceneManager.MoveGameObjectToScene(camGo, scene);
            var cam = camGo.AddComponent<Camera>();
            cam.scene = scene;
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 24f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 100f;
            cam.targetTexture = rt;
            int made = 0;
            try
            {
                foreach (var ch in GameDatabase.Characters)
                    made += Render(cam, scene, Resources.Load<GameObject>("Models/Hero_" + ch.Id) != null ? "Hero_" + ch.Id : "Player", ShapeId.Sphere, new Color(ch.Color.r, ch.Color.g, ch.Color.b, 0.5f), "hero_" + ch.Id);
                foreach (var e in GameDatabase.Enemies)
                    made += Render(cam, scene, string.IsNullOrEmpty(e.Model) ? "Enemy_" + e.Id : e.Model, e.Shape,
                        new Color(e.Color.r, e.Color.g, e.Color.b, e.IsBoss ? 0.45f : 0.3f), "enemy_" + e.Id);
            }
            finally
            {
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                EditorSceneManager.ClosePreviewScene(scene);
            }
            AssetDatabase.Refresh();
            foreach (var f in Directory.GetFiles(Dir, "*.png")) MakeSprite(f.Replace('\\', '/'));
            AssetDatabase.SaveAssets();
            Debug.Log($"[DiceMania] Baked {made} codex portraits into {Dir}");
            return made;
        }

        static int Render(Camera cam, Scene scene, string model, ShapeId fallback, Color tint, string file)
        {
            var prefab = Resources.Load<GameObject>("Models/" + model) ?? Resources.Load<GameObject>("Models/Shape_" + fallback);
            if (prefab == null) { Debug.LogWarning("[DiceMania] No model for portrait " + file); return 0; }
            var mf = prefab.GetComponentInChildren<MeshFilter>();
            var mr = prefab.GetComponentInChildren<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null || mr.sharedMaterial == null) return 0;

            var go = new GameObject("PortraitModel");
            SceneManager.MoveGameObjectToScene(go, scene);
            var mesh = mr.sharedMaterial.HasProperty("_OutlineWidth") ? InkMesh.WithOutlineNormals(mf.sharedMesh) : mf.sharedMesh;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mr.sharedMaterial;
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", tint);
            r.SetPropertyBlock(block);
            // Models face +X in the game; turn them three-quarters toward the camera.
            go.transform.rotation = Quaternion.Euler(0f, 62f, 0f);
            go.transform.localScale = prefab.transform.localScale;

            var b = r.bounds;
            float radius = Mathf.Max(0.1f, b.extents.magnitude);
            var view = new Vector3(0f, Mathf.Sin(18f * Mathf.Deg2Rad), -Mathf.Cos(18f * Mathf.Deg2Rad));
            float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.86f;
            cam.transform.position = b.center + view * dist;
            cam.transform.LookAt(b.center);

            // Render on black and on white: the difference gives exact transparency whatever the shader writes to alpha.
            var onBlack = Grab(cam, Color.black);
            var onWhite = Grab(cam, Color.white);
            Object.DestroyImmediate(go);
            if (mesh != mf.sharedMesh) Object.DestroyImmediate(mesh);

            var outPx = new Color[Size * Size];
            var pb = onBlack.GetPixels();
            var pw = onWhite.GetPixels();
            int big = Size * 2;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                // 2x2 downsample for smooth edges.
                Color sum = Color.clear;
                for (int k = 0; k < 4; k++)
                {
                    int i = (y * 2 + (k >> 1)) * big + x * 2 + (k & 1);
                    Color cb = pb[i], cw = pw[i];
                    float a = Mathf.Clamp01(1f - ((cw.r - cb.r) + (cw.g - cb.g) + (cw.b - cb.b)) / 3f);
                    Color c = a > 0.004f ? new Color(cb.r / a, cb.g / a, cb.b / a, 1f) : Color.clear;
                    sum += new Color(c.r * a, c.g * a, c.b * a, a);
                }
                sum /= 4f;
                outPx[y * Size + x] = sum.a > 0.004f ? new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a) : Color.clear;
            }
            Object.DestroyImmediate(onBlack);
            Object.DestroyImmediate(onWhite);
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.SetPixels(outPx);
            tex.Apply();
            File.WriteAllBytes(Dir + "/" + file + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return 1;
        }

        static Texture2D Grab(Camera cam, Color background)
        {
            cam.backgroundColor = background;
            cam.Render();
            var rt = cam.targetTexture;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            return t;
        }

        static void MakeSprite(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            if (imp.textureType == TextureImporterType.Sprite && !imp.mipmapEnabled && imp.alphaIsTransparency) return;
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
        }
    }
}
