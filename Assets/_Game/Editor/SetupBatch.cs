using UnityEditor;

namespace DiceMania.EditorTools
{
    /// <summary>
    /// CLI: -executeMethod DiceMania.EditorTools.SetupBatch.All - the safe setup steps in one editor launch: add missing UI
    /// to the prefab (never overwrites edits), create missing model prefabs, apply the hand-drawn models bake the
    /// codex portraits and re-export the design workbook.
    /// </summary>
    public static class SetupBatch
    {
        public static void All()
        {
            UiPrefabBuilder.AddMissing();
            ModelPrefabBuilder.Create();
            ModelPrefabBuilder.ApplyInk();
            int made = PortraitBaker.Bake();
            DataWorkbook.Export(force: true);   // keep DiceMania_Data.xlsx in step with the CSVs
            EditorApplication.Exit(made > 0 ? 0 : 1);
        }
    }
}
