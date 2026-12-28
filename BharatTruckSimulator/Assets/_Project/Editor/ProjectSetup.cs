using System.IO;
using BharatTruck.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BharatTruck.Editor
{
    /// <summary>
    /// Generates the truck prefab, terrain and test scene from code. Runs once when the project is
    /// first opened, and on demand from the menu or from batch mode.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        static ProjectSetup()
        {
            if (!Application.isBatchMode && !File.Exists(ProjectPaths.Scene))
                EditorApplication.delayCall += Run;
        }

        [MenuItem("Bharat Truck/Rebuild Prototype Scene and Truck")]
        private static void RunFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (EditorUtility.DisplayDialog("Rebuild prototype",
                    "This replaces the TestGround scene, the prototype truck prefab and the terrain. " +
                    "Manual edits to them are lost. The truck config is kept.", "Rebuild", "Cancel"))
                Run();
        }

        /// <summary>Entry point for -executeMethod BharatTruck.Editor.ProjectSetup.Run</summary>
        public static void Run()
        {
            TruckController truck = TruckPrefabBuilder.Build();
            TestGroundSceneBuilder.Build(truck);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ProjectPaths.Scene, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Bharat Truck Simulator: Stage 1 prototype scene is ready. Press Play.");
        }
    }
}
