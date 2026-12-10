using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// Persistent JSON cache for EmbeddingRecord entries keyed by (documentId, contentHash, modelId, indexVersion).
    /// Ensures unchanged documents and runtime Fear/Trust updates do not trigger redundant re-embedding.
    /// </summary>
    public sealed class JsonEmbeddingCache : IEmbeddingCache
    {
        [Serializable]
        private class CacheFileDto
        {
            public List<EmbeddingRecord> records = new List<EmbeddingRecord>();
        }

        private readonly string _filePath;
        private readonly Dictionary<string, EmbeddingRecord> _recordsByDocId = new Dictionary<string, EmbeddingRecord>(StringComparer.Ordinal);

        public int Count => _recordsByDocId.Count;
        public string FilePath => _filePath;

        public JsonEmbeddingCache(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Cache file path cannot be empty.", nameof(filePath));
            }
            _filePath = filePath;
        }

        public static JsonEmbeddingCache CreateForCase(string caseId, EmbeddingSettingsData embeddingSettings)
        {
            string safeCase = string.IsNullOrWhiteSpace(caseId) ? "default" : caseId.Trim();
            string relDir = string.IsNullOrWhiteSpace(embeddingSettings?.cacheRelativeDirectory)
                ? "InterrogationCache/Embeddings"
                : embeddingSettings.cacheRelativeDirectory.Trim();
            string fullPath = Path.Combine(Application.persistentDataPath, relDir, $"{safeCase}_embeddings.json");
            return new JsonEmbeddingCache(fullPath);
        }

        public bool TryGet(string documentId, string contentHash, string modelId, int indexVersion, out float[] vector)
        {
            vector = null;
            if (string.IsNullOrWhiteSpace(documentId) || string.IsNullOrWhiteSpace(contentHash))
            {
                return false;
            }

            if (!_recordsByDocId.TryGetValue(documentId, out EmbeddingRecord rec) || rec == null || rec.vector == null)
            {
                return false;
            }

            if (!string.Equals(rec.contentHash, contentHash, StringComparison.Ordinal) ||
                !string.Equals(rec.modelId ?? string.Empty, modelId ?? string.Empty, StringComparison.Ordinal) ||
                rec.indexVersion != indexVersion)
            {
                return false;
            }

            vector = rec.vector;
            return true;
        }

        public void Upsert(EmbeddingRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.documentId) || record.vector == null)
            {
                return;
            }
            _recordsByDocId[record.documentId] = record;
        }

        public void UpsertRange(IEnumerable<EmbeddingRecord> records)
        {
            if (records == null) return;
            foreach (EmbeddingRecord record in records)
            {
                Upsert(record);
            }
        }

        public void Clear()
        {
            _recordsByDocId.Clear();
        }

        public void Load()
        {
            _recordsByDocId.Clear();
            if (!File.Exists(_filePath)) return;

            string json = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(json)) return;

            CacheFileDto dto = JsonUtility.FromJson<CacheFileDto>(json);
            if (dto?.records == null) return;

            for (int i = 0; i < dto.records.Count; i++)
            {
                Upsert(dto.records[i]);
            }
        }

        public void Save()
        {
            string dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var dto = new CacheFileDto();
            foreach (EmbeddingRecord rec in _recordsByDocId.Values)
            {
                dto.records.Add(rec);
            }

            string json = JsonUtility.ToJson(dto, prettyPrint: false);
            string tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, json);

            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }
            File.Move(tempPath, _filePath);
        }
    }
}
