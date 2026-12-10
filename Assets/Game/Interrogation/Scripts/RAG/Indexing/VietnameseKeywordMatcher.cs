using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PoliceInterrogation
{
    /// <summary>
    /// Vietnamese-aware keyword and BM25 matcher operating on RAGDocument.searchText and RAGDocument.keywords.
    /// Normalizes diacritics (including đ/Đ -> d) and never reads locked assets directly.
    /// </summary>
    public sealed class VietnameseKeywordMatcher
    {
        private const float Bm25K1 = 1.2f;
        private const float Bm25B = 0.75f;
        private const float ExactKeywordPhraseBoost = 2.0f;

        /// <summary>
        /// Lowercases, strips Vietnamese diacritics (mapping đ/Đ to d), keeps letters/digits, and collapses spaces.
        /// </summary>
        public static string Fold(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;

            string decomposed = input.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            bool lastSpace = true;

            for (int i = 0; i < decomposed.Length; i++)
            {
                char c = decomposed[i];
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                if (c == '\u0111' || c == '\u0110')
                {
                    c = 'd';
                }

                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(char.ToLowerInvariant(c));
                    lastSpace = false;
                }
                else if (!lastSpace)
                {
                    sb.Append(' ');
                    lastSpace = true;
                }
            }

            return sb.ToString().Trim();
        }

        public static List<string> Tokenize(string foldedText)
        {
            var tokens = new List<string>();
            if (string.IsNullOrWhiteSpace(foldedText)) return tokens;

            string[] parts = foldedText.Split(' ');
            for (int i = 0; i < parts.Length; i++)
            {
                if (!string.IsNullOrEmpty(parts[i]))
                {
                    tokens.Add(parts[i]);
                }
            }
            return tokens;
        }

        public IReadOnlyList<ScoredDocument> Search(
            IReadOnlyList<RAGDocument> scopedDocuments,
            string queryText,
            string[] keywordHints,
            int topK)
        {
            if (scopedDocuments == null || scopedDocuments.Count == 0 || topK <= 0)
            {
                return Array.Empty<ScoredDocument>();
            }

            var queryParts = new List<string>();
            string foldedQuery = Fold(queryText);
            if (!string.IsNullOrEmpty(foldedQuery)) queryParts.Add(foldedQuery);

            if (keywordHints != null)
            {
                for (int i = 0; i < keywordHints.Length; i++)
                {
                    string hint = Fold(keywordHints[i]);
                    if (!string.IsNullOrEmpty(hint)) queryParts.Add(hint);
                }
            }

            if (queryParts.Count == 0)
            {
                return Array.Empty<ScoredDocument>();
            }

            string combinedFoldedQuery = string.Join(" ", queryParts);
            string paddedQuery = " " + combinedFoldedQuery + " ";
            List<string> rawQueryTokens = Tokenize(combinedFoldedQuery);
            var uniqueQueryTerms = new HashSet<string>(rawQueryTokens, StringComparer.Ordinal);
            if (uniqueQueryTerms.Count == 0)
            {
                return Array.Empty<ScoredDocument>();
            }

            int docCount = scopedDocuments.Count;
            var docTokenFreqs = new List<Dictionary<string, int>>(docCount);
            var docLengths = new int[docCount];
            var df = new Dictionary<string, int>(StringComparer.Ordinal);
            double totalLength = 0d;

            for (int i = 0; i < docCount; i++)
            {
                RAGDocument doc = scopedDocuments[i];
                string source = doc != null
                    ? (!string.IsNullOrWhiteSpace(doc.searchText) ? doc.searchText : doc.content)
                    : string.Empty;

                List<string> tokens = Tokenize(Fold(source));
                docLengths[i] = tokens.Count;
                totalLength += tokens.Count;

                var tf = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int t = 0; t < tokens.Count; t++)
                {
                    string tok = tokens[t];
                    tf[tok] = tf.TryGetValue(tok, out int existing) ? existing + 1 : 1;
                }
                docTokenFreqs.Add(tf);

                foreach (string term in tf.Keys)
                {
                    if (uniqueQueryTerms.Contains(term))
                    {
                        df[term] = df.TryGetValue(term, out int c) ? c + 1 : 1;
                    }
                }
            }

            double avgDocLen = totalLength > 0d ? totalLength / docCount : 1d;
            var results = new List<ScoredDocument>();

            for (int i = 0; i < docCount; i++)
            {
                RAGDocument doc = scopedDocuments[i];
                if (doc == null) continue;

                Dictionary<string, int> tf = docTokenFreqs[i];
                int docLen = docLengths[i];
                double bm25Score = 0d;

                foreach (string term in uniqueQueryTerms)
                {
                    if (!tf.TryGetValue(term, out int freq) || freq <= 0) continue;

                    int docFreq = df.TryGetValue(term, out int dfVal) ? dfVal : 0;
                    double idf = Math.Log(1.0d + (docCount - docFreq + 0.5d) / (docFreq + 0.5d));
                    double denom = freq + Bm25K1 * (1.0d - Bm25B + Bm25B * (docLen / avgDocLen));
                    bm25Score += idf * ((freq * (Bm25K1 + 1.0d)) / denom);
                }

                // Exact whole-phrase keyword bonus
                double keywordBoost = 0d;
                if (doc.keywords != null)
                {
                    for (int k = 0; k < doc.keywords.Length; k++)
                    {
                        string foldedKw = Fold(doc.keywords[k]);
                        if (!string.IsNullOrEmpty(foldedKw) && paddedQuery.Contains(" " + foldedKw + " "))
                        {
                            keywordBoost += ExactKeywordPhraseBoost;
                        }
                    }
                }

                float totalScore = (float)(bm25Score + keywordBoost);
                if (totalScore > 0f)
                {
                    results.Add(new ScoredDocument
                    {
                        document = doc,
                        score = totalScore
                    });
                }
            }

            results.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                if (cmp != 0) return cmp;
                cmp = b.document.importance.CompareTo(a.document.importance);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.document.documentId, b.document.documentId);
            });

            if (results.Count > topK)
            {
                results.RemoveRange(topK, results.Count - topK);
            }

            return results;
        }
    }
}
