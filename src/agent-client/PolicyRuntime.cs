using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;

namespace iWebIT.SecureBrowser.AgentClient;

public sealed record PolicyRuntimeSnapshot(
    [property: JsonPropertyName("policyState")] string PolicyState,
    [property: JsonPropertyName("policyVersion")] int? PolicyVersion,
    [property: JsonPropertyName("lastSyncAt")] DateTimeOffset? LastSyncAt,
    [property: JsonPropertyName("nextSyncAt")] DateTimeOffset? NextSyncAt,
    [property: JsonPropertyName("connectionState")] string ConnectionState,
    [property: JsonPropertyName("blocklistCount")] int BlocklistCount,
    [property: JsonPropertyName("allowlistCount")] int AllowlistCount,
    [property: JsonPropertyName("extensionsManaged")] bool ExtensionsManaged,
    [property: JsonPropertyName("errorCode")] string? ErrorCode = null);

public sealed class PolicyRuntime
{
    private readonly AgentClient _agentClient;

    public PolicyRuntime(AgentClient? agentClient = null)
    {
        _agentClient = agentClient ?? new AgentClient();
    }

    public BrowserPolicyDocument? CurrentPolicy { get; private set; }

    public JsonObject? CurrentChromiumPolicy { get; private set; }

    public async Task<PolicyRuntimeSnapshot> SynchronizeAsync(
        string deviceId,
        string syncToken,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _agentClient.GetPolicyAsync(
                deviceId,
                syncToken,
                cancellationToken);

            var browserPolicy = PolicyEngine.ParsePolicy(response.Policy);
            var document = new BrowserPolicyDocument(
                response.PolicyVersion,
                browserPolicy,
                response.IssuedAt,
                response.ExpiresAt);

            CurrentPolicy = document;
            CurrentChromiumPolicy = ChromiumPolicyMapper.ToManagedPolicy(document, now);

            return BuildSnapshot(
                document,
                now,
                "Ligado ao serviço iWebIT",
                response.NextPolicySyncSeconds);
        }
        catch
        {
            if (CurrentPolicy is not null)
            {
                return BuildSnapshot(
                    CurrentPolicy,
                    now,
                    "Offline — a usar política local",
                    nextSyncSeconds: null,
                    errorCode: "policy_sync_failed");
            }

            return new PolicyRuntimeSnapshot(
                "unavailable",
                null,
                null,
                null,
                "Sem política local válida",
                0,
                0,
                false,
                "policy_unavailable");
        }
    }

    public static PolicyRuntimeSnapshot BuildSnapshot(
        BrowserPolicyDocument document,
        DateTimeOffset now,
        string connectionState,
        int? nextSyncSeconds,
        string? errorCode = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        var browser = document.Browser;
        var blocklistCount = browser?.UrlBlocklist?.Count ?? 0;
        var allowlistCount = browser?.UrlAllowlist?.Count ?? 0;
        var extensionsManaged = browser?.Extensions is not null;

        var policyState = "active";
        var snapshotError = errorCode;

        if (document.ExpiresAt.HasValue && document.ExpiresAt.Value <= now)
        {
            policyState = "expired";
            snapshotError ??= "policy_expired";
        }
        else
        {
            var validation = PolicyValidator.Validate(document, now);
            if (!validation.IsValid)
            {
                policyState = "invalid";
                snapshotError ??= "policy_invalid";
            }
        }

        return new PolicyRuntimeSnapshot(
            policyState,
            document.PolicyVersion,
            document.IssuedAt,
            nextSyncSeconds.HasValue
                ? now.AddSeconds(Math.Max(0, nextSyncSeconds.Value))
                : null,
            connectionState,
            blocklistCount,
            allowlistCount,
            extensionsManaged,
            snapshotError);
    }

    public static string SerializeForInternalPage(PolicyRuntimeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return JsonSerializer.Serialize(snapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}
