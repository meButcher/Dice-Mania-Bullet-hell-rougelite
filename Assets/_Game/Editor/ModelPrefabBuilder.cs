using System.IO;
using DiceMania.Data;
using DiceMania.Presentation;
using UnityEditor;
using UnityEngine;

namespace DiceMania.EditorTools
{
    /// <summary>
    /// Writes every model the game draws as an editable prefab in <c>Assets/_Game/Resources/Models</c>
    /// (MeshFilter + MeshRenderer; the root's scale multiplies the in-game size), with the meshes saved in
    /// <c>Assets/_Game/Art/Meshes</c> and the materials in <c>Assets/_Game/Art/Materials</c>.
    /// Existing prefabs are never overwritten, so your edits are safe; run it again after adding enemies to the sheet
    /// to get their <c>Enemy_&lt;id&gt;</c> prefabs. Swap a prefab's mesh / material / scale and the game uses it.
    /// </summary>
    public static class ModelPrefabBuilder
    {
        const string ModelDir = "Assets/_Game/Resources/Models";
        const string MeshDir = "Assets/_Game/Art/Meshes";
        const string MatDir = "Assets/_Game/Art/Materials";

        [MenuItem("Dice Mania/Setup/Create Model Prefabs", priority = 62)]
        public static void CreateMenu() => Create();

        /// <summary>CLI: -executeMethod DiceMania.EditorTools.ModelPrefabBuilder.CreateBatch</summary>
        public static void CreateBatch()
        {
            Create();
            EditorApplication.Exit(0);
        }

        public static void Create()
        {
            Directory.CreateDirectory(ModelDir);
            Directory.CreateDirectory(MeshDir);
            Directory.CreateDirectory(MatDir);

            var opaque = Mat("DM_Opaque", "Shaders/DMInstanced", null);
            var additive = Mat("DM_Additive", "Shaders/DMAdditive", null);
            var glow = Mat("DM_Glow", "Shaders/DMGlow", 0f);
            var streak = Mat("DM_Streak", "Shaders/DMGlow", 1f);

            var sphere = MeshAsset("Sphere", MeshFactory.Sphere());
            var cube = MeshAsset("Cube", MeshFactory.Cube());
            var diamond = MeshAsset("Diamond", MeshFactory.Diamond());
            var discM = MeshAsset("Disc", MeshFactory.Disc());
            var ringM = MeshAsset("Ring", MeshFactory.Ring());
            var glowM = MeshAsset("Glow", MeshFactory.Disc(24));
            var streakM = MeshAsset("Streak", MeshFactory.Quad(1f, "DM_Streak"));
            var splat = MeshAsset("Splat", MeshFactory.Splat());

            int made = 0;
            // The 8 base shapes (bullets, particles, props, anything without its own model).
            made += Prefab("Shape_Sphere", sphere, opaque);
            made += Prefab("Shape_Cube", cube, opaque);
            made += Prefab("Shape_Diamond", diamond, opaque);
            made += Prefab("Shape_Disc", discM, additive);
            made += Prefab("Shape_Ring", ringM, additive);
            made += Prefab("Shape_Glow", glowM, glow);
            made += Prefab("Shape_Streak", streakM, streak);
            made += Prefab("Shape_Splat", splat, opaque);

            // Gameplay models.
            made += Prefab("Player", sphere, opaque);
            made += Prefab("Gun", cube, opaque);
            made += Prefab("Clone", sphere, opaque);
            made += Prefab("Decoy", sphere, opaque);
            made += Prefab("Missile", diamond, opaque);
            made += Prefab("PlayerBullet", sphere, opaque);
            made += Prefab("EnemyBullet", sphere, opaque);
            made += Prefab("Xp", diamond, opaque);
            made += Prefab("Gold", cube, opaque);
            made += Prefab("Heal", sphere, opaque);
            made += Prefab("Chest", cube, opaque);
            made += Prefab("Shell", cube, opaque);
            made += Prefab("Sandal", cube, opaque);   // the Sandal Mom's thrown sandal (a box for now)

            // One per hero (Characters sheet): each hero has its own figure (see InkHeroes).
            GameDatabase.Load();
            foreach (var ch in GameDatabase.Characters) made += Prefab("Hero_" + ch.Id, sphere, opaque);

            // One per enemy in the sheet (shape from its Shape column).
            foreach (var e in GameDatabase.Enemies)
            {
                var m = e.Shape == ShapeId.Cube ? cube : e.Shape == ShapeId.Diamond ? diamond : sphere;
                made += Prefab(string.IsNullOrEmpty(e.Model) ? "Enemy_" + e.Id : e.Model, m, opaque);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[DiceMania Models] {made} new model prefab(s) in {ModelDir} (existing ones were left as they are).");
        }

        // ------------------------------------------------------------------ hand-drawn cast

        const string InkMeshDir = "Assets/_Game/Art/Meshes/Ink";

        [MenuItem("Dice Mania/Setup/Apply Hand-Drawn Models", priority = 63)]
        public static void ApplyInkMenu() => ApplyInk();

        /// <summary>CLI: -executeMethod DiceMania.EditorTools.ModelPrefabBuilder.ApplyInkBatch</summary>
        public static void ApplyInkBatch()
        {
            Create();
            ApplyInk();
            EditorApplication.Exit(0);
        }

        /// <summary>
        /// Puts the hand-drawn models (<see cref="InkModels"/>) into the hero, enemy, boss and prop prefabs. This one does
        /// replace the prefabs' meshes (the meshes are saved in Art/Meshes/Ink and updated in place on later runs).
        /// </summary>
        public static void ApplyInk()
        {
            Directory.CreateDirectory(InkMeshDir);
            var student = InkAsset("Student", InkModels.Student());
            var blob = InkAsset("Blob", InkModels.Blob());
            var golem = InkAsset("Golem", InkModels.Golem());
            var imp = InkAsset("Imp", InkModels.Imp());
            // The cast: zombies, dolls, school bullies, judgmental uncles and aunties, betrayers and exes (see InkPeople).
            var zombie = InkAsset("Zombie", InkModels.Zombie(0));
            var special = new System.Collections.Generic.Dictionary<string, Mesh>
            {
                ["grunt"] = zombie,
                ["fatzombie"] = InkAsset("ZombieBloated", InkModels.Zombie(1)),
                ["juggernaut"] = InkAsset("ZombieGiant", InkModels.Zombie(2)),
                ["swarmer"] = InkAsset("Doll", InkModels.Doll(false)),
                ["splitter"] = InkAsset("DollCursed", InkModels.Doll(true)),
                ["rusher"] = InkAsset("Bully", InkModels.Bully(false)),
                ["seniorbully"] = InkAsset("BullySenior", InkModels.Bully(true)),
                ["brute"] = InkAsset("Uncle", InkModels.Uncle(0)),
                ["warden"] = InkAsset("UncleLecture", InkModels.Uncle(1)),
                ["gunner"] = InkAsset("Aunty", InkModels.Aunty(0)),
                ["spinner"] = InkAsset("AuntyNosy", InkModels.Aunty(1)),
                ["lancer"] = InkAsset("Betrayer", InkModels.Betrayer(false)),
                ["reaper"] = InkAsset("Backstabber", InkModels.Betrayer(true)),
                ["sniper"] = InkAsset("Ex", InkModels.Ex(false)),
                ["hexer"] = InkAsset("ExToxic", InkModels.Ex(true)),
                ["croupier"] = InkAsset("Croupier", InkModels.Croupier()),
                ["snakeeyes"] = InkAsset("SnakeEyes", InkModels.SnakeEyes()),
                ["thehouse"] = InkAsset("House", InkModels.House()),
                ["mom"] = InkAsset("Mom", InkModels.Mom()),
            };
            int n = 0;
            n += SetMesh("Player", student) + SetMesh("Clone", student) + SetMesh("Decoy", student);
            n += SetMesh("Sandal", InkAsset("Sandal", InkModels.Sandal()));
            n += SetMesh("Gold", InkAsset("Coin", InkModels.Coin()));
            n += SetMesh("Chest", InkAsset("Chest", InkModels.Chest()));
            n += SetMesh("Heal", InkAsset("Heart", InkModels.Heart()));
            GameDatabase.Load();
            foreach (var ch in GameDatabase.Characters)
            {
                var hm = InkModels.Hero(ch.Id);
                n += SetMesh("Hero_" + ch.Id, hm != null ? InkAsset("Hero_" + ch.Id, hm) : student);
            }
            foreach (var e in GameDatabase.Enemies)
            {
                var m = special.TryGetValue(e.Id, out var sm) ? sm : e.Shape == ShapeId.Cube ? golem : e.Shape == ShapeId.Diamond ? imp : blob;
                n += SetMesh(string.IsNullOrEmpty(e.Model) ? "Enemy_" + e.Id : e.Model, m);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[DiceMania Models] Hand-drawn models put into {n} prefab(s).");
        }

        static Mesh InkAsset(string name, Mesh generated)
        {
            string path = InkMeshDir + "/Ink_" + name + ".asset";
            generated.name = "Ink_" + name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(generated, path); return generated; }
            EditorUtility.CopySerialized(generated, existing);   // keeps the asset (and every reference to it)
            Object.DestroyImmediate(generated);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static int SetMesh(string prefabName, Mesh mesh)
        {
            string path = ModelDir + "/" + prefabName + ".prefab";
            if (!File.Exists(path)) return 0;
            var root = PrefabUtility.LoadPrefabContents(path);
            var mf = root.GetComponentInChildren<MeshFilter>();
            bool found = mf != null;
            if (found) mf.sharedMesh = mesh;
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            return found ? 1 : 0;
        }

        static Material Mat(string name, string shaderPath, float? streak)
        {
            string path = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Resources.Load<Shader>(shaderPath)) { enableInstancing = true, name = name };
            if (streak.HasValue) m.SetFloat("_Streak", streak.Value);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Mesh MeshAsset(string name, Mesh generated)
        {
            string path = MeshDir + "/" + name + ".asset";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (m != null) { Object.DestroyImmediate(generated); return m; }
            generated.name = name;
            AssetDatabase.CreateAsset(generated, path);
            return generated;
        }

        static int Prefab(string name, Mesh mesh, Material mat)
        {
            string path = ModelDir + "/" + name + ".prefab";
            if (File.Exists(path)) return 0;
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return 1;
        }
    }
}
