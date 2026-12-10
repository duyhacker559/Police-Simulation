using System;
using System.Threading;
using System.Threading.Tasks;

namespace PoliceInterrogation
{
    /// <summary>
    /// Minimal HTTP/transport boundary for chat-completion LLM calls.
    /// Implemented by LMStudioChatClient; mockable in EditMode tests without network access.
    /// </summary>
    public interface ILlmChatClient
    {
        Task<string> CompleteJsonAsync(
            string systemPrompt,
            string userPrompt,
            float temperature,
            int maxTokens,
            CancellationToken cancellationToken = default);
    }

    internal static class LlmJsonUtility
    {
        /// <summary>
        /// Strips markdown code fences and extracts the outermost JSON object if present.
        /// </summary>
        public static string ExtractJsonObject(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            string trimmed = raw.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                int firstNewline = trimmed.IndexOf('\n');
                if (firstNewline >= 0)
                {
                    trimmed = trimmed.Substring(firstNewline + 1);
                }

                int closingFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
                if (closingFence >= 0)
                {
                    trimmed = trimmed.Substring(0, closingFence);
                }

                trimmed = trimmed.Trim();
            }

            int start = trimmed.IndexOf('{');
            int end = trimmed.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                return trimmed.Substring(start, end - start + 1);
            }

            return trimmed;
        }
    }
}
