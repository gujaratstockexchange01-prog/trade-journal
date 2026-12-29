using System.IO;
using BharatTruck.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BharatTruck.Editor
{
    /// <summary>
    /// Generates the truck prefabs, terrain and test scene from code. Runs once when the project is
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

        [MenuItem("Bharat Truck/Rebuild Scene and Trucks")]
        private static void RunFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (EditorUtility.DisplayDialog("Rebuild prototype",
                    "This replaces the TestGround scene, the truck prefabs and the terrain. " +
                    "Manual edits to them are lost. The truck configs are kept.", "Rebuild", "Cancel"))
                Run();
        }

        /// <summary>Entry point for -executeMethod BharatTruck.Editor.ProjectSetup.Run</summary>
        public static void Run()
        {
            TruckCatalogue trucks = TruckPrefabBuilder.BuildAll();
            TestGroundSceneBuilder.Build(trucks);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ProjectPaths.Scene, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Bharat Truck Simulator: scene and six trucks are ready. Press Play.");
        }
    }
}
