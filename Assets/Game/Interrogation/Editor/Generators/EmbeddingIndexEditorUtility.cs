using System;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    /// <summary>
    /// Editor helper to build and persist BGE-M3 embeddings for the active CaseDefinitionSO via LM Studio.
    /// </summary>
    public static class EmbeddingIndexEditorUtility
    {
        [MenuItem("Tools/Interrogation/Build RAG Embeddings (LM Studio)")]
        public static async void BuildRagEmbeddingsMenu()
        {
            string[] aiGuids = AssetDatabase.FindAssets("t:AISettingsSO");
            string[] caseGuids = AssetDatabase.FindAssets("t:CaseDefinitionSO");

            if (aiGuids.Length == 0 || caseGuids.Length == 0)
            {
                EditorUtility.DisplayDialog("Build RAG Embeddings",
                    "Missing AISettingsSO or CaseDefinitionSO. Run Tools/Interrogation/Create Case 001 Assets first.", "OK");
                return;
            }

            AISettingsSO aiSettings = AssetDatabase.LoadAssetAtPath<AISettingsSO>(AssetDatabase.GUIDToAssetPath(aiGuids[0]));
            CaseDefinitionSO caseDef = Selection.activeObject as CaseDefinitionSO
                ?? AssetDatabase.LoadAssetAtPath<CaseDefinitionSO>(AssetDatabase.GUIDToAssetPath(caseGuids[0]));

            var cache = JsonEmbeddingCache.CreateForCase(caseDef.Id, aiSettings.embedding);
            using (var provider = new LMStudioEmbeddingProvider(aiSettings.embedding, aiSettings.llm.timeoutSeconds))
            {
                var indexer = new CaseEmbeddingIndexer(new RAGDocumentBuilder(), provider, cache, aiSettings);
                try
                {
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Mathf.Max(15f, aiSettings.llm.timeoutSeconds * 4f))))
                    {
                        EmbeddingIndexResult res = await indexer.BuildOrUpdateIndexAsync(caseDef, cts.Token);
                        string msg = $"Case: {caseDef.Id}\nTotal Docs: {res.TotalDocuments}\nCache Hits: {res.CacheHits}\nNewly Embedded: {res.NewlyEmbedded}\nCache File: {cache.FilePath}";
                        Debug.Log($"[Interrogation Embeddings] {msg.Replace("\n", " | ")}", caseDef);
                        EditorUtility.DisplayDialog("Build RAG Embeddings Complete", msg, "OK");
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[Interrogation Embeddings] Failed: {ex.Message}\nEnsure LM Studio local server is running with embedding model '{aiSettings.embedding.embeddingModelId}'.");
                    EditorUtility.DisplayDialog("Build RAG Embeddings Failed", ex.Message, "OK");
                }
            }
        }
    }
}
