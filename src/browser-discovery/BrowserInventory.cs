using System.Text.Json.Serialization;

namespace iWebIT.WebControl.BrowserDiscovery;

public sealed record BrowserProfile(
    [property: JsonPropertyName("profileId")] string ProfileId,
    [property: JsonPropertyName("displayName")] string? DisplayName,
    [property: JsonPropertyName("path")] string Path);

public sealed record BrowserInstallation(
    [property: JsonPropertyName("family")] string Family,
    [property: JsonPropertyName("engine")] string Engine,
    [property: JsonPropertyName("channel")] string Channel,
    [property: JsonPropertyName("version")] string? Version,
    [property: JsonPropertyName("executablePath")] string ExecutablePath,
    [property: JsonPropertyName("architecture")] string Architecture,
    [property: JsonPropertyName("profiles")] IReadOnlyList<BrowserProfile> Profiles,
    [property: JsonPropertyName("canApplyPolicies")] bool CanApplyPolicies,
    [property: JsonPropertyName("canCollectTelemetry")] bool CanCollectTelemetry,
    [property: JsonPropertyName("managementMode")] string ManagementMode = "detected-only",
    [property: JsonPropertyName("policyAdapter")] string? PolicyAdapter = null,
    [property: JsonPropertyName("telemetrySource")] string? TelemetrySource = null);

public sealed record BrowserDiscoverySnapshot(
    [property: JsonPropertyName("discoveredAtUtc")] DateTimeOffset DiscoveredAtUtc,
    [property: JsonPropertyName("browsers")] IReadOnlyList<BrowserInstallation> Browsers);
