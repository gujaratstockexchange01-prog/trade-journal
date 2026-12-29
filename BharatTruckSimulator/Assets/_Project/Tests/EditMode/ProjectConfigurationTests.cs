using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using GraphicsTier = BharatTruck.Settings.GraphicsTier;

namespace BharatTruck.Tests
{
    /// <summary>Needs the Unity editor: checks project settings and generated content.</summary>
    public sealed class ProjectConfigurationTests
    {
        [Test]
        public void EveryGraphicsTier_HasAQualityLevelWithAPipeline()
        {
            foreach (string tier in Enum.GetNames(typeof(GraphicsTier)))
            {
                int index = Array.IndexOf(QualitySettings.names, tier);
                Assert.That(index, Is.GreaterThanOrEqualTo(0), tier);
                Assert.That(QualitySettings.GetRenderPipelineAssetAt(index), Is.Not.Null, tier);
            }
            Assert.That(GraphicsSettings.defaultRenderPipeline, Is.Not.Null);
        }

        [Test]
        public void AndroidSettings_AreReadyForArm64()
        {
            Assert.That(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android), Is.EqualTo(ScriptingImplementation.IL2CPP));
            Assert.That(PlayerSettings.Android.targetArchitectures, Is.EqualTo(AndroidArchitecture.ARM64));
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo("com.bharattruck.simulator"));
            Assert.That((int)PlayerSettings.Android.targetSdkVersion, Is.EqualTo(36));
            Assert.That(PlayerSettings.colorSpace, Is.EqualTo(ColorSpace.Linear));
        }

        [Test]
        public void GeneratedScene_IsInTheBuild_WithNoMissingScripts()
        {
            string path = EditorBuildSettings.scenes.Single(s => s.enabled).path;
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(path), Is.Not.Null);

            var truck = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/PrototypeTruck.prefab");
            Assert.That(truck, Is.Not.Null);
            Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(truck), Is.Zero);
            Assert.That(truck.GetComponent<BharatTruck.Vehicle.TruckController>().WheelCount, Is.EqualTo(4));
        }
    }
}
