using System;

namespace PoliceInterrogation
{
    /// <summary>
    /// Lightweight vector math helpers for L2 normalization and cosine similarity.
    /// </summary>
    public static class VectorMath
    {
        public static float[] NormalizeL2(float[] source)
        {
            if (source == null || source.Length == 0)
            {
                throw new ArgumentException("Embedding vector cannot be null or empty.", nameof(source));
            }

            double sumSq = 0d;
            for (int i = 0; i < source.Length; i++)
            {
                float v = source[i];
                if (float.IsNaN(v) || float.IsInfinity(v))
                {
                    throw new InvalidOperationException($"Embedding vector contains non-finite value at index {i}.");
                }
                sumSq += (double)v * v;
            }

            if (sumSq <= 1e-12d)
            {
                throw new InvalidOperationException("Embedding vector norm is zero and cannot be L2-normalized.");
            }

            float invNorm = (float)(1.0d / Math.Sqrt(sumSq));
            var normalized = new float[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                normalized[i] = source[i] * invNorm;
            }
            return normalized;
        }

        public static float Dot(float[] a, float[] b)
        {
            if (a == null || b == null) throw new ArgumentNullException(a == null ? nameof(a) : nameof(b));
            if (a.Length != b.Length)
            {
                throw new ArgumentException($"Vector dimension mismatch: {a.Length} vs {b.Length}.");
            }

            double dot = 0d;
            for (int i = 0; i < a.Length; i++)
            {
                dot += (double)a[i] * b[i];
            }
            return (float)dot;
        }
    }
}
