using System.IO;
using UnityEditor;
using UnityEngine;

namespace PoliceSimulation.Interrogation.Editor
{
    public static class WarehouseCaseAssetGenerator
    {
        [MenuItem("Tools/Interrogation/Generate Demo Assets")]
        public static void GenerateAssets()
        {
            EnsureFolder("Assets/GameData/Interrogation/Cases/WarehouseCase");
            EnsureFolder("Assets/GameData/Interrogation/Profiles");
            EnsureFolder("Assets/GameData/Interrogation/Tuning");
            EnsureFolder("Assets/Resources/Interrogation");

            var caseData = WarehouseCaseFactory.CreateWarehouseCase();

            // CaseDefinition
            var caseAsset = ScriptableObject.CreateInstance<CaseDefinition>();
            caseAsset.data = caseData;
            SaveAsset(caseAsset, "Assets/Resources/Interrogation/WarehouseCaseDefinition.asset");

            // Tuning
            var tuningAsset = ScriptableObject.CreateInstance<InterrogationTuning>();
            tuningAsset.data = new TuningData();
            SaveAsset(tuningAsset, "Assets/Resources/Interrogation/InterrogationTuning.asset");

            // LLM Settings (never stores auth tokens)
            var llmAsset = ScriptableObject.CreateInstance<InterrogationLlmSettings>();
            llmAsset.baseUrl = "http://127.0.0.1:1234/v1";
            llmAsset.modelId = "qwen2.5-7b-instruct-1m";
            SaveAsset(llmAsset, "Assets/Resources/Interrogation/InterrogationLlmSettings.asset");

            // Profiles
            foreach (var p in caseData.npcProfiles)
            {
                var profAsset = ScriptableObject.CreateInstance<NpcInterrogationProfile>();
                profAsset.data = p;
                SaveAsset(profAsset, $"Assets/GameData/Interrogation/Profiles/{p.npcDefinitionId}.asset");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Interrogation] Generated Warehouse Case demo assets in Assets/Resources/Interrogation and Assets/GameData/Interrogation.");
        }

        private static void EnsureFolder(string path)
        {
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
        }

        private static void SaveAsset(Object asset, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Object>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(asset, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(asset);
            }
            else
            {
                AssetDatabase.CreateAsset(asset, path);
            }
        }
    }
}
