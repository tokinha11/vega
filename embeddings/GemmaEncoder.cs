using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Tokenizers.DotNet;

namespace Vega
{
    public sealed class GemmaEncoder : IDisposable
    {
        private const int Dimensions = 768;
        private const int MaxTokens = 2048;
        private const string Output = "sentence_embedding";
        private const string QueryPrompt = "task: search result | query: ";
        private const string DocumentPrompt = "title: none | text: ";
        private readonly object gate = new object();
        private readonly InferenceSession session;
        private readonly Tokenizer tokenizer;
        private bool disposed;

        public GemmaEncoder()
        {
            if (!Environment.Is64BitProcess)
                throw new PlatformNotSupportedException("EmbeddingGemma requires an x64 process.");

            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Vega.Gemma.model");
            string modelPath = RequiredFile(folder, "model_quantized.onnx");
            RequiredFile(folder, "model_quantized.onnx_data");
            string tokenizerPath = RequiredFile(folder, "tokenizer.json");

            using (var options = new SessionOptions
            {
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                IntraOpNumThreads = Math.Min(2, Environment.ProcessorCount),
                InterOpNumThreads = 1,
                // Avoid keeping a large CPU arena reserved between short searches.
                EnableCpuMemArena = false
            })
            {
                session = new InferenceSession(modelPath, options);
            }
            try { tokenizer = new Tokenizer(tokenizerPath); }
            catch
            {
                session.Dispose();
                throw;
            }
        }

        public float[] Encode(string text, bool query, CancellationToken token)
        {
            if (text == null) throw new ArgumentNullException("text");
            token.ThrowIfCancellationRequested();
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("GemmaEncoder");
                token.ThrowIfCancellationRequested();
                uint[] tokens = tokenizer.Encode((query ? QueryPrompt : DocumentPrompt) + text);
                token.ThrowIfCancellationRequested();

                int length = Math.Min(tokens.Length, MaxTokens);
                var shape = new[] { 1, length };
                var ids = new DenseTensor<long>(shape);
                var mask = new DenseTensor<long>(shape);
                for (int i = 0; i < length; i++)
                {
                    ids[0, i] = tokens[i];
                    mask[0, i] = 1;
                }
                // The pinned tokenizer appends EOS; keep it when truncating.
                if (tokens.Length > length) ids[0, length - 1] = tokens[tokens.Length - 1];

                var inputs = new[]
                {
                    NamedOnnxValue.CreateFromTensor("input_ids", ids),
                    NamedOnnxValue.CreateFromTensor("attention_mask", mask)
                };
                using (var run = new RunOptions())
                using (token.Register(() => run.Terminate = true))
                {
                    try
                    {
                        using (var results = session.Run(inputs, new[] { Output }, run))
                        {
                            token.ThrowIfCancellationRequested();
                            return Normalize(results.Single().AsTensor<float>().ToArray());
                        }
                    }
                    catch (OnnxRuntimeException)
                    {
                        token.ThrowIfCancellationRequested();
                        throw;
                    }
                }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                try { tokenizer.Dispose(); }
                finally { session.Dispose(); }
            }
        }

        private static string RequiredFile(string folder, string name)
        {
            string path = Path.Combine(folder, name);
            if (!File.Exists(path))
                throw new FileNotFoundException("Missing EmbeddingGemma artifact. Run setup-embeddings.cmd.", path);
            return path;
        }

        private static float[] Normalize(float[] vector)
        {
            if (vector.Length != Dimensions)
                throw new InvalidDataException("EmbeddingGemma did not return 768 dimensions.");
            double squared = 0;
            foreach (float component in vector) squared += (double)component * component;
            if (!(squared > 0) || double.IsInfinity(squared))
                throw new InvalidDataException("EmbeddingGemma returned an invalid embedding.");
            double norm = Math.Sqrt(squared);
            for (int i = 0; i < vector.Length; i++) vector[i] = (float)(vector[i] / norm);
            return vector;
        }
    }
}
