using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ChemSculptor.Reporting;

/// <summary>
/// 对证据快照和来源记录生成稳定的规范 JSON SHA-256。
/// 哈希前递归排序对象键，并清空快照自身的标识和摘要字段，
/// 避免字典枚举顺序、重复构建时间或摘要字段造成不确定性。
/// </summary>
public static class ReportEvidenceSnapshotHasher
{
    /// <summary>计算快照的规范 SHA-256。</summary>
    public static string ComputeSha256(ReportEvidenceSnapshot snapshot)
    {
        if (snapshot == null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        JsonSerializerOptions options =
            ReportContractSerializer.CreateOptions();
        JsonNode node = JsonSerializer.SerializeToNode(snapshot, options)
            ?? new JsonObject();

        if (node is JsonObject root)
        {
            root["snapshotId"] = string.Empty;
            root["snapshotSha256"] = string.Empty;
        }

        return ComputeCanonicalSha256(node);
    }

    /// <summary>计算任意来源对象的规范 SHA-256。</summary>
    public static string ComputeCanonicalSha256<T>(T value)
    {
        if (value == null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        JsonSerializerOptions options =
            ReportContractSerializer.CreateOptions();
        JsonNode node = JsonSerializer.SerializeToNode(value, options)
            ?? new JsonObject();

        return ComputeCanonicalSha256(node);
    }

    /// <summary>把对象写成递归排序对象键后的紧凑 JSON。</summary>
    public static string SerializeCanonical<T>(T value)
    {
        if (value == null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        JsonSerializerOptions options =
            ReportContractSerializer.CreateOptions();
        JsonNode node = JsonSerializer.SerializeToNode(value, options)
            ?? new JsonObject();

        return SerializeCanonical(node);
    }

    private static string ComputeCanonicalSha256(JsonNode node)
    {
        string json = SerializeCanonical(node);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string SerializeCanonical(JsonNode node)
    {
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream))
        {
            WriteCanonical(writer, node);
            writer.Flush();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonical(
        Utf8JsonWriter writer,
        JsonNode? node)
    {
        if (node == null)
        {
            writer.WriteNullValue();
            return;
        }

        if (node is JsonObject obj)
        {
            writer.WriteStartObject();
            foreach (KeyValuePair<string, JsonNode?> property in obj
                .OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(property.Key);
                WriteCanonical(writer, property.Value);
            }

            writer.WriteEndObject();
            return;
        }

        if (node is JsonArray array)
        {
            writer.WriteStartArray();
            foreach (JsonNode? item in array)
            {
                WriteCanonical(writer, item);
            }

            writer.WriteEndArray();
            return;
        }

        node.WriteTo(writer);
    }
}
