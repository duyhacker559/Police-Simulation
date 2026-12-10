using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    public sealed class GenerationReport
    {
        public int Created;
        public int Skipped;
        public int Updated;
        public readonly List<string> IncompleteItems = new List<string>();
        public CaseDefinitionSO CaseAsset;
        public AISettingsSO AISettingsAsset;

        public string FormatSummary()
        {
            return $"Created: {Created}, Skipped (preserved): {Skipped}, Updated: {Updated}, Incomplete items: {IncompleteItems.Count}";
        }
    }

    /// <summary>
    /// Idempotent Editor generator and migration helper for the simplified 6-SO interrogation architecture.
    /// Preserves existing designer-authored data by default unless explicit overwrite is requested.
    /// </summary>
    public static partial class Case001AssetGenerator
    {
        public const string RootPath = "Assets/Game/Interrogation";
        public const string PromptsPath = RootPath + "/Prompts";
        public const string GameDataPath = RootPath + "/GameData";
        public const string Case001Path = GameDataPath + "/Cases/CASE_001";

        [MenuItem("Tools/Interrogation/Create Case 001 Assets")]
        public static void CreateCase001AssetsMenu()
        {
            GenerationReport report = GenerateCase001(overwriteExisting: false);
            Debug.Log($"[CASE_001 Generator] Completed (Preserve Existing). {report.FormatSummary()}", report.CaseAsset);
            LogIncomplete(report);
            EditorUtility.DisplayDialog("CASE_001 Asset Generator", report.FormatSummary(), "OK");
        }

        [MenuItem("Tools/Interrogation/Rebuild Case 001 Assets (Overwrite)")]
        public static void RebuildCase001AssetsMenu()
        {
            if (!EditorUtility.DisplayDialog(
                    "Overwrite CASE_001 Assets",
                    "This will overwrite existing AISettings and CASE_001 assets with default simplified values. Continue?",
                    "Overwrite",
                    "Cancel"))
            {
                return;
            }

            GenerationReport report = GenerateCase001(overwriteExisting: true);
            Debug.Log($"[CASE_001 Generator] Completed (Overwrite). {report.FormatSummary()}", report.CaseAsset);
            LogIncomplete(report);
            EditorUtility.DisplayDialog("CASE_001 Asset Generator (Overwrite)", report.FormatSummary(), "OK");
        }

        public static void MigrateAndCleanupBatchmode()
        {
            GenerationReport report = GenerateCase001(overwriteExisting: true);
            ValidationReport valReport = CaseDataValidator.Validate(report.CaseAsset, checkProjectWideDuplicates: false);
            Debug.Log($"[CASE_001 Migration] {report.FormatSummary()} | Validation Errors={valReport.ErrorCount}, Warnings={valReport.WarningCount}", report.CaseAsset);
            LogIncomplete(report);

            if (valReport.IsValid)
            {
                int deleted = CleanupLegacyAssetsInInterrogation();
                Debug.Log($"[CASE_001 Cleanup] Removed {deleted} obsolete legacy asset/folder entries after validation passed.");
            }
            else
            {
                Debug.LogError("[CASE_001 Cleanup] Skipped legacy cleanup because validation reported errors.");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static GenerationReport GenerateCase001(bool overwriteExisting = false)
        {
            var report = new GenerationReport();
            EnsureFolderHierarchy();

            AISettingsSO aiSettings = CreateAISettings(overwriteExisting, report);
            CaseDefinitionSO caseDef = PopulateCase001(overwriteExisting, report);

            report.AISettingsAsset = aiSettings;
            report.CaseAsset = caseDef;

            ValidationReport valReport = CaseDataValidator.Validate(caseDef, checkProjectWideDuplicates: false);
            for (int i = 0; i < valReport.Issues.Count; i++)
            {
                ValidationIssue issue = valReport.Issues[i];
                if (issue.errorCode == "INCOMPLETE_STRUCTURED_VALUE" || issue.errorCode == "PLACEHOLDER_MEDIA")
                {
                    report.IncompleteItems.Add($"[{issue.errorCode}] {issue.description}");
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return report;
        }

        public static int CleanupLegacyAssetsInInterrogation()
        {
            string[] legacyFolders =
            {
                GameDataPath + "/Shared",
                GameDataPath + "/Configurations",
                Case001Path + "/Knowledge",
                Case001Path + "/Rules",
                Case001Path + "/CoverStories",
                Case001Path + "/Locations",
                Case001Path + "/Progression",
                Case001Path + "/Objectives",
                Case001Path + "/Endings"
            };

            int deleted = 0;
            for (int i = 0; i < legacyFolders.Length; i++)
            {
                if (AssetDatabase.IsValidFolder(legacyFolders[i]))
                {
                    if (AssetDatabase.DeleteAsset(legacyFolders[i]))
                    {
                        deleted++;
                    }
                }
            }
            return deleted;
        }

        private static void LogIncomplete(GenerationReport report)
        {
            for (int i = 0; i < report.IncompleteItems.Count; i++)
            {
                Debug.LogWarning($"[CASE_001 Incomplete] {report.IncompleteItems[i]}");
            }
        }

        private static void EnsureFolderHierarchy()
        {
            string[] folders =
            {
                PromptsPath,
                GameDataPath,
                Case001Path,
                Case001Path + "/NPCs",
                Case001Path + "/Facts",
                Case001Path + "/Evidence",
                Case001Path + "/Deals"
            };

            for (int i = 0; i < folders.Length; i++)
            {
                EnsureFolder(folders[i]);
            }
        }

        private static void EnsureFolder(string folderPath)
        {
            string normalized = folderPath.Replace("\\", "/");
            if (AssetDatabase.IsValidFolder(normalized)) return;

            string parent = Path.GetDirectoryName(normalized)?.Replace("\\", "/");
            string folderName = Path.GetFileName(normalized);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(folderName))
            {
                AssetDatabase.CreateFolder(parent, folderName);
            }
        }

        private static T GetOrCreateAsset<T>(
            string assetPath,
            string stableId,
            bool overwriteExisting,
            GenerationReport report,
            Action<T> populate) where T : GameDataSO
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing != null)
            {
                if (!overwriteExisting)
                {
                    if (string.IsNullOrWhiteSpace(existing.Id))
                    {
                        existing.SetIdEditor(stableId);
                        EditorUtility.SetDirty(existing);
                        report.Updated++;
                    }
                    else
                    {
                        report.Skipped++;
                    }
                    return existing;
                }

                existing.SetIdEditor(stableId);
                populate?.Invoke(existing);
                EditorUtility.SetDirty(existing);
                report.Updated++;
                return existing;
            }

            T asset = ScriptableObject.CreateInstance<T>();
            asset.SetIdEditor(stableId);
            populate?.Invoke(asset);
            AssetDatabase.CreateAsset(asset, assetPath);
            report.Created++;
            return asset;
        }

        private static AISettingsSO CreateAISettings(bool overwrite, GenerationReport report)
        {
            string path = $"{GameDataPath}/AISettings.asset";
            return GetOrCreateAsset<AISettingsSO>(path, "AI_SETTINGS_DEFAULT", overwrite, report, s =>
            {
                s.SetDisplayTitleEditor("Default AI Settings (LM Studio: Qwen 7B + BGE-M3)");
                s.llm = new LLMSettingsData
                {
                    providerType = LLMProviderType.LMStudio,
                    baseUrl = "http://localhost:1234/v1",
                    chatModelId = "Qwen 7B Instruct",
                    intentTemperature = 0.1f,
                    actorTemperature = 0.65f,
                    contextBudgetTokens = 2048,
                    maxOutputTokens = 256,
                    timeoutSeconds = 30f,
                    maxRetries = 1
                };
                s.embedding = new EmbeddingSettingsData
                {
                    providerType = EmbeddingProviderType.LMStudio,
                    apiBaseUrl = "http://localhost:1234/v1",
                    embeddingModelId = "BGE-M3",
                    expectedDimension = 1024,
                    batchSize = 16,
                    enableCache = true
                };
                s.rag = new RAGSettingsData
                {
                    semanticTopK = 20,
                    keywordTopK = 20,
                    rrfK = 60,
                    maxCaseDocuments = 5,
                    maxMemoryDocuments = 4,
                    contextTokenBudget = 1500,
                    indexVersion = 1
                };
                s.prompts = new PromptSettingsData
                {
                    intentAnalyzerPrompt = AssetDatabase.LoadAssetAtPath<TextAsset>($"{PromptsPath}/Prompt_IntentAnalyzer.txt"),
                    npcActorPrompt = AssetDatabase.LoadAssetAtPath<TextAsset>($"{PromptsPath}/Prompt_NPCActor.txt"),
                    responseValidatorPrompt = AssetDatabase.LoadAssetAtPath<TextAsset>($"{PromptsPath}/Prompt_ResponseValidator.txt"),
                    memoryExtractorPrompt = AssetDatabase.LoadAssetAtPath<TextAsset>($"{PromptsPath}/Prompt_MemoryExtractor.txt")
                };
            });
        }
    }
}
