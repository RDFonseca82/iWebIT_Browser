using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using iWebIT.SecureBrowser.AgentClient;

namespace iWebIT.SecureBrowser.WindowsRuntime;

public sealed class PolicyCacheStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public PolicyCacheStore(string? cachePath = null)
    {
        CachePath = cachePath ??
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "iWebIT",
                "SecureBrowser",
                "policy-cache.json");
    }

    public string CachePath { get; }

    public void Save(
        PolicyResponse response,
        JsonObject managedPolicy,
        PolicyRuntimeSnapshot runtimeSnapshot)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(managedPolicy);
        ArgumentNullException.ThrowIfNull(runtimeSnapshot);

        var cache = new JsonObject
        {
            ["policyVersion"] = response.PolicyVersion,
            ["issuedAt"] = response.IssuedAt.ToString("O"),
            ["expiresAt"] = response.ExpiresAt?.ToString("O"),
            ["policy"] = JsonNode.Parse(response.Policy.GetRawText()),
            ["chromiumPolicy"] = managedPolicy,
            ["runtime"] = JsonNode.Parse(
                JsonSerializer.Serialize(runtimeSnapshot, JsonOptions))
        };

        var directory = Path.GetDirectoryName(CachePath);
        if (string.IsNullOrWhiteSpace(directory))
            throw new InvalidOperationException("Caminho da cache de política inválido.");

        Directory.CreateDirectory(directory);

        var temporaryPath = $"{CachePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(
                temporaryPath,
                cache.ToJsonString(JsonOptions),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            File.Move(temporaryPath, CachePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public JsonObject? Load()
    {
        if (!File.Exists(CachePath))
            return null;

        try
        {
            return JsonNode.Parse(File.ReadAllText(CachePath))?.AsObject();
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
