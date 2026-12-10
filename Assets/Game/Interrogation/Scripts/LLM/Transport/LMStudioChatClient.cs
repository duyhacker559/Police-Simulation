using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PoliceInterrogation
{
    /// <summary>
    /// OpenAI-compatible /v1/chat/completions client for LM Studio (Qwen 7B Instruct).
    /// </summary>
    public sealed class LMStudioChatClient : ILlmChatClient, IDisposable
    {
        [Serializable]
        private class ChatMessageDto
        {
            public string role = string.Empty;
            public string content = string.Empty;
        }

        [Serializable]
        private class ChatCompletionRequestDto
        {
            public string model = string.Empty;
            public ChatMessageDto[] messages = null;
            public float temperature = 0.2f;
            public int max_tokens = 256;
        }

        [Serializable]
        private class ChatCompletionResponseDto
        {
            public ChatChoiceDto[] choices = null;
        }

        [Serializable]
        private class ChatChoiceDto
        {
            public int index = 0;
            public ChatMessageDto message = null;
        }

        private readonly LLMSettingsData _settings;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private readonly string _endpointUrl;

        public LMStudioChatClient(LLMSettingsData settings, HttpMessageHandler customHandler = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));

            string baseUrl = (_settings.baseUrl ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new ArgumentException("LLM base URL cannot be empty.", nameof(settings));
            }
            if (string.IsNullOrWhiteSpace(_settings.chatModelId))
            {
                throw new ArgumentException("LLM chatModelId cannot be empty.", nameof(settings));
            }

            _endpointUrl = baseUrl + "/chat/completions";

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

            float timeout = _settings.timeoutSeconds > 0f ? _settings.timeoutSeconds : 30f;
            _httpClient.Timeout = TimeSpan.FromSeconds(timeout);
        }

        public async Task<string> CompleteJsonAsync(
            string systemPrompt,
            string userPrompt,
            float temperature,
            int maxTokens,
            CancellationToken cancellationToken = default)
        {
            var payload = new ChatCompletionRequestDto
            {
                model = _settings.chatModelId,
                temperature = Mathf.Clamp(temperature, 0f, 2f),
                max_tokens = Mathf.Max(16, maxTokens),
                messages = new[]
                {
                    new ChatMessageDto { role = "system", content = systemPrompt ?? string.Empty },
                    new ChatMessageDto { role = "user", content = userPrompt ?? string.Empty }
                }
            };

            string jsonBody = JsonUtility.ToJson(payload);
            int maxAttempts = Mathf.Max(1, _settings.maxRetries + 1);
            Exception lastError = null;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    using (var content = new StringContent(jsonBody, Encoding.UTF8, "application/json"))
                    using (HttpResponseMessage response = await _httpClient.PostAsync(_endpointUrl, content, cancellationToken))
                    {
                        string responseText = await response.Content.ReadAsStringAsync();

                        if (!response.IsSuccessStatusCode)
                        {
                            bool transient = response.StatusCode == (HttpStatusCode)429 || (int)response.StatusCode >= 500;
                            var httpEx = new HttpRequestException(
                                $"LM Studio chat error {(int)response.StatusCode} ({response.StatusCode}): {responseText}");

                            if (transient && attempt + 1 < maxAttempts)
                            {
                                lastError = httpEx;
                                continue;
                            }

                            throw httpEx;
                        }

                        var parsed = JsonUtility.FromJson<ChatCompletionResponseDto>(responseText);
                        string assistantText = parsed?.choices != null && parsed.choices.Length > 0
                            ? parsed.choices[0]?.message?.content
                            : null;

                        if (string.IsNullOrWhiteSpace(assistantText))
                        {
                            throw new InvalidOperationException("LM Studio returned empty chat completion content.");
                        }

                        return assistantText;
                    }
                }
                catch (HttpRequestException ex) when (attempt + 1 < maxAttempts)
                {
                    lastError = ex;
                }
                catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested && attempt + 1 < maxAttempts)
                {
                    lastError = ex;
                }
            }

            throw lastError ?? new HttpRequestException("LM Studio chat request failed after retries.");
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
