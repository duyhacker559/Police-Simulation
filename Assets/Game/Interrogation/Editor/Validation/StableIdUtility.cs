using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PoliceInterrogation.Editor
{
    /// <summary>
    /// Explicit Editor utility for scanning, generating, and repairing stable GameDataSO IDs.
    /// </summary>
    public static class StableIdUtility
    {
        public struct IdScanResult
        {
            public List<GameDataSO> missingIdAssets;
            public Dictionary<string, List<GameDataSO>> duplicateIdGroups;
            public int totalScanned;
        }

        [MenuItem("Tools/Interrogation/IDs/Scan Missing & Duplicate IDs")]
        public static void ScanMenu()
        {
            IdScanResult result = ScanAllAssets();
            Debug.Log($"[Interrogation] Scanned {result.totalScanned} GameDataSO assets. Missing IDs: {result.missingIdAssets.Count}, Duplicate ID groups: {result.duplicateIdGroups.Count}.");

            foreach (GameDataSO missing in result.missingIdAssets)
            {
                Debug.LogWarning($"[Interrogation] Missing stable ID on asset '{missing.name}'.", missing);
            }

            foreach (KeyValuePair<string, List<GameDataSO>> kvp in result.duplicateIdGroups)
            {
                foreach (GameDataSO asset in kvp.Value)
                {
                    Debug.LogError($"[Interrogation] Duplicate ID '{kvp.Key}' on asset '{asset.name}'.", asset);
                }
            }
        }

        [MenuItem("Tools/Interrogation/IDs/Assign Missing Stable IDs")]
        public static void AssignMissingIdsMenu()
        {
            int assigned = AssignMissingIds();
            Debug.Log($"[Interrogation] Assigned stable IDs to {assigned} asset(s).");
        }

        [MenuItem("Tools/Interrogation/IDs/Repair Duplicate IDs")]
        public static void RepairDuplicateIdsMenu()
        {
            IdScanResult scan = ScanAllAssets();
            if (scan.duplicateIdGroups.Count == 0)
            {
                EditorUtility.DisplayDialog("Repair Duplicate IDs", "No duplicate GameDataSO IDs were found.", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog(
                    "Repair Duplicate IDs",
                    $"Found {scan.duplicateIdGroups.Count} duplicate ID group(s). Keep the first asset in each group and regenerate IDs for the duplicates?",
                    "Repair",
                    "Cancel"))
            {
                return;
            }

            int repaired = RepairDuplicateIds();
            Debug.Log($"[Interrogation] Repaired {repaired} duplicate ID(s).");
        }

        public static IdScanResult ScanAllAssets()
        {
            var result = new IdScanResult
            {
                missingIdAssets = new List<GameDataSO>(),
                duplicateIdGroups = new Dictionary<string, List<GameDataSO>>(StringComparer.Ordinal)
            };

            string[] guids = AssetDatabase.FindAssets("t:GameDataSO");
            var byId = new Dictionary<string, List<GameDataSO>>(StringComparer.Ordinal);

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameDataSO asset = AssetDatabase.LoadAssetAtPath<GameDataSO>(path);
                if (asset == null) continue;

                result.totalScanned++;
                if (string.IsNullOrWhiteSpace(asset.Id))
                {
                    result.missingIdAssets.Add(asset);
                    continue;
                }

                if (!byId.TryGetValue(asset.Id, out List<GameDataSO> list))
                {
                    list = new List<GameDataSO>();
                    byId[asset.Id] = list;
                }
                list.Add(asset);
            }

            foreach (KeyValuePair<string, List<GameDataSO>> kvp in byId)
            {
                if (kvp.Value.Count > 1)
                {
                    result.duplicateIdGroups[kvp.Key] = kvp.Value;
                }
            }

            return result;
        }

        public static int AssignMissingIds()
        {
            IdScanResult scan = ScanAllAssets();
            if (scan.missingIdAssets.Count == 0) return 0;

            var used = CollectAllExistingIds();
            int count = 0;
            for (int i = 0; i < scan.missingIdAssets.Count; i++)
            {
                GameDataSO asset = scan.missingIdAssets[i];
                string newId = GenerateUniqueId(asset, used);
                Undo.RecordObject(asset, "Assign Stable ID");
                asset.SetIdEditor(newId);
                EditorUtility.SetDirty(asset);
                used.Add(newId);
                count++;
            }

            AssetDatabase.SaveAssets();
            return count;
        }

        public static int RepairDuplicateIds()
        {
            IdScanResult scan = ScanAllAssets();
            if (scan.duplicateIdGroups.Count == 0) return 0;

            var used = CollectAllExistingIds();
            int repaired = 0;

            foreach (KeyValuePair<string, List<GameDataSO>> kvp in scan.duplicateIdGroups)
            {
                List<GameDataSO> duplicates = kvp.Value;
                // Preserve index 0; regenerate unique IDs for subsequent copies (e.g., duplicated assets).
                for (int i = 1; i < duplicates.Count; i++)
                {
                    GameDataSO asset = duplicates[i];
                    string newId = GenerateUniqueId(asset, used);
                    Undo.RecordObject(asset, "Repair Duplicate ID");
                    asset.SetIdEditor(newId);
                    EditorUtility.SetDirty(asset);
                    used.Add(newId);
                    repaired++;
                }
            }

            AssetDatabase.SaveAssets();
            return repaired;
        }

        public static List<GameDataSO> FindAssetsWithId(string id)
        {
            var matches = new List<GameDataSO>();
            if (string.IsNullOrWhiteSpace(id)) return matches;

            string[] guids = AssetDatabase.FindAssets("t:GameDataSO");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameDataSO asset = AssetDatabase.LoadAssetAtPath<GameDataSO>(path);
                if (asset != null && string.Equals(asset.Id, id, StringComparison.Ordinal))
                {
                    matches.Add(asset);
                }
            }
            return matches;
        }

        public static string GenerateUniqueId(GameDataSO asset, HashSet<string> usedIds)
        {
            string prefix = asset != null ? asset.GetType().Name.Replace("SO", string.Empty).ToUpperInvariant() : "DATA";
            string candidate;
            do
            {
                candidate = $"{prefix}_{Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant()}";
            }
            while (usedIds != null && usedIds.Contains(candidate));

            return candidate;
        }

        private static HashSet<string> CollectAllExistingIds()
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            string[] guids = AssetDatabase.FindAssets("t:GameDataSO");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameDataSO asset = AssetDatabase.LoadAssetAtPath<GameDataSO>(path);
                if (asset != null && !string.IsNullOrWhiteSpace(asset.Id))
                {
                    used.Add(asset.Id);
                }
            }
            return used;
        }
    }
}
