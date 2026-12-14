using System.Security.Cryptography;
using System.Text;

namespace Faro.Ai;

/// <summary>Splits documents into fragments by paragraph, at most <c>maxChars</c> each (UC-122). Pure and deterministic. / Divide documentos en fragmentos por párrafo, de a lo sumo <c>maxChars</c> (UC-122). Puro y determinista.</summary>
public static class Chunker
{
    public static IReadOnlyList<PolicyChunk> Split(Guid tenantId, PolicyDocument doc, int maxChars = 600)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var chunks = new List<PolicyChunk>();
        var buffer = new StringBuilder();
        foreach (var paragraph in doc.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (buffer.Length > 0 && buffer.Length + paragraph.Length + 1 > maxChars)
            {
                Flush();
            }

            if (buffer.Length > 0)
            {
                buffer.Append('\n');
            }

            buffer.Append(paragraph.Length > maxChars ? paragraph[..maxChars] : paragraph);
        }

        Flush();
        return chunks;

        void Flush()
        {
            if (buffer.Length == 0)
            {
                return;
            }

            var text = buffer.ToString();
            chunks.Add(new PolicyChunk(tenantId, doc.Source, chunks.Count, text, Hash(doc.Source, chunks.Count, text)));
            buffer.Clear();
        }
    }

    public static string Hash(string source, int ordinal, string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{source}|{ordinal}|{text}")));
}
