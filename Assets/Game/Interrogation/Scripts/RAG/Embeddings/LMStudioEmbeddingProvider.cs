using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// LM Studio / OpenAI-compatible /v1/embeddings client configured for BGE-M3 (or any configured model).
    /// Produces L2-normalized vectors and validates expected dimensions.
    /// </summary>
    public sealed class LMStudioEmbeddingProvider : IBatchEmbeddingProvider, IDisposable
    {
        [Serializable]
        private class EmbeddingRequestDto
        {
            public string model;
            public string[] input;
        }

        [Serializable]
        private class EmbeddingResponseDto
        {
            public EmbeddingItemDto[] data = null;
        }

        [Serializable]
        private class EmbeddingItemDto
        {
            public int index = 0;
            public float[] embedding = null;
        }

        private readonly EmbeddingSettingsData _settings;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private readonly string _endpointUrl;

        public LMStudioEmbeddingProvider(
            EmbeddingSettingsData settings,
            float timeoutSeconds = 30f,
            HttpMessageHandler customHandler = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            string baseUrl = (_settings.apiBaseUrl ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new ArgumentException("Embedding API base URL cannot be empty.", nameof(settings));
            }
            if (string.IsNullOrWhiteSpace(_settings.embeddingModelId))
            {
                throw new ArgumentException("Embedding model ID cannot be empty.", nameof(settings));
            }

            _endpointUrl = baseUrl + "/embeddings";

            if (customHandler != null)
            {
                _httpClient = new HttpClient(customHandler, disposeHandler: false);
                _ownsHttpClient = true;
            }
            else
            {
                _httpClient = new HttpClient();
                _ownsHttpClient = true;
            }

            _httpClient.Timeout = TimeSpan.FromSeconds(Mathf.Max(1f, timeoutSeconds));
        }

        public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("Text to embed cannot be null or whitespace.", nameof(text));
            }

            IReadOnlyList<float[]> results = await EmbedBatchAsync(new[] { text }, cancellationToken).ConfigureAwait(false);
            if (results == null || results.Count != 1)
            {
                throw new InvalidOperationException("Embedding endpoint did not return exactly 1 vector.");
            }
            return results[0];
        }

        public async Task<IReadOnlyList<float[]>> EmbedBatchAsync(
            IReadOnlyList<string> texts,
            CancellationToken cancellationToken)
        {
            if (texts == null) throw new ArgumentNullException(nameof(texts));
            if (texts.Count == 0) return Array.Empty<float[]>();

            for (int i = 0; i < texts.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(texts[i]))
                {
                    throw new ArgumentException($"Input text at index {i} cannot be null or whitespace.", nameof(texts));
                }
            }

            int batchSize = Mathf.Max(1, _settings.batchSize);
            var allVectors = new List<float[]>(texts.Count);

            for (int offset = 0; offset < texts.Count; offset += batchSize)
            {
                int count = Math.Min(batchSize, texts.Count - offset);
                var chunk = new string[count];
                for (int i = 0; i < count; i++)
                {
                    chunk[i] = texts[offset + i];
                }

                float[][] chunkVectors = await SendBatchRequestAsync(chunk, cancellationToken).ConfigureAwait(false);
                allVectors.AddRange(chunkVectors);
            }

            return allVectors;
        }

        private async Task<float[][]> SendBatchRequestAsync(string[] inputs, CancellationToken cancellationToken)
        {
            var payload = new EmbeddingRequestDto
            {
                model = _settings.embeddingModelId,
                input = inputs
            };

            string jsonBody = JsonUtility.ToJson(payload);
            using (var request = new HttpRequestMessage(HttpMethod.Post, _endpointUrl))
            {
                request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                using (HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    string responseBody = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        string snippet = responseBody.Length > 300 ? responseBody.Substring(0, 300) : responseBody;
                        throw new InvalidOperationException(
                            $"LM Studio embedding request failed with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}): {snippet}");
                    }

                    EmbeddingResponseDto parsed = JsonUtility.FromJson<EmbeddingResponseDto>(responseBody);
                    if (parsed == null || parsed.data == null || parsed.data.Length != inputs.Length)
                    {
                        int actual = parsed?.data?.Length ?? 0;
                        throw new InvalidOperationException(
                            $"Embedding response count mismatch: expected {inputs.Length}, got {actual}.");
                    }

                    // Sort by index because OpenAI-compatible servers may return items out of order.
                    Array.Sort(parsed.data, (a, b) => a.index.CompareTo(b.index));

                    var vectors = new float[inputs.Length][];
                    for (int i = 0; i < parsed.data.Length; i++)
                    {
                        float[] raw = parsed.data[i]?.embedding;
                        if (raw == null || raw.Length == 0)
                        {
                            throw new InvalidOperationException($"Empty embedding vector returned at index {i}.");
                        }

                        if (_settings.expectedDimension > 0 && raw.Length != _settings.expectedDimension)
                        {
                            throw new InvalidOperationException(
                                $"Embedding dimension mismatch for model '{_settings.embeddingModelId}': expected {_settings.expectedDimension}, got {raw.Length}.");
                        }

                        vectors[i] = VectorMath.NormalizeL2(raw);
                    }

                    return vectors;
                }
            }
        }

        public void Dispose()
        {
            if (_ownsHttpClient)
            {
                _httpClient.Dispose();
            }
        }
    }
}
