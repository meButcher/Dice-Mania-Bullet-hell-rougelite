using Unity.Burst;

namespace DiceMania.ECS
{
    /// <summary>Model ids (see RenderAssets) for things spawned inside Burst systems: bullets, pickups, shells.</summary>
    public struct GameplayModels
    {
        public byte EnemyBullet, PlayerBullet, Xp, Gold, Heal, Chest, Shell, Sandal;
    }

    /// <summary>
    /// Burst-readable table of <see cref="GameplayModels"/>, filled by the GameDirector at boot from the prefabs in
    /// Resources/Models (EnemyBullet, PlayerBullet, Xp, Gold, Heal, Chest, Shell, Sandal).
    /// </summary>
    public static class Models
    {
        class Key { }
        static readonly SharedStatic<GameplayModels> table = SharedStatic<GameplayModels>.GetOrCreate<Key>();

        public static ref GameplayModels Table => ref table.Data;

        /// <summary>Base shapes until the GameDirector fills the table.</summary>
        public static void SetDefaults()
        {
            Table = new GameplayModels
            {
                EnemyBullet = (byte)Data.ShapeId.Sphere, PlayerBullet = (byte)Data.ShapeId.Sphere, Xp = (byte)Data.ShapeId.Diamond,
                Gold = (byte)Data.ShapeId.Cube, Heal = (byte)Data.ShapeId.Sphere, Chest = (byte)Data.ShapeId.Cube, Shell = (byte)Data.ShapeId.Cube,
                Sandal = (byte)Data.ShapeId.Cube,
            };
        }
    }
}
