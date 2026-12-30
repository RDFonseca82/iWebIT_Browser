using System.Text.Json.Nodes;

namespace iWebIT.WebControl.AgentClient;

public static class BrowserPolicyMapper
{
    public static JsonObject ToManagedPolicy(
        BrowserPolicyDocument document,
        DateTimeOffset now)
    {
        var validation = PolicyValidator.Validate(document, now);
        if (!validation.IsValid)
        {
            throw new InvalidDataException(
                $"Política inválida: {string.Join(" ", validation.Errors)}");
        }

        return ToManagedPolicy(document.Browser!);
    }

    public static JsonObject ToManagedPolicy(BrowserPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (policy.UrlBlocklist is null || policy.UrlAllowlist is null)
            throw new InvalidDataException(
                "URLBlocklist e URLAllowlist são obrigatórias.");

        var managed = new JsonObject
        {
            ["URLBlocklist"] = ToStringArray(policy.UrlBlocklist),
            ["URLAllowlist"] = ToStringArray(policy.UrlAllowlist)
        };

        if (policy.IncognitoMode is not null)
        {
            managed["IncognitoModeAvailability"] = policy.IncognitoMode.ToLowerInvariant() switch
            {
                "allowed" or "enabled" => 0,
                "disabled" => 1,
                "forced" => 2,
                _ => throw Unsupported("incognitoMode", policy.IncognitoMode)
            };
        }

        if (policy.GuestMode is not null)
        {
            managed["BrowserGuestModeEnabled"] = policy.GuestMode.ToLowerInvariant() switch
            {
                "allowed" or "enabled" => true,
                "disabled" => false,
                _ => throw Unsupported("guestMode", policy.GuestMode)
            };
        }

        if (policy.DevTools is not null)
        {
            managed["DeveloperToolsAvailability"] = policy.DevTools.ToLowerInvariant() switch
            {
                "allowed" or "enabled" => 1,
                "disabled" => 2,
                _ => throw Unsupported("devTools", policy.DevTools)
            };
        }

        if (policy.Downloads is not null)
        {
            managed["DownloadRestrictions"] = policy.Downloads.ToLowerInvariant() switch
            {
                "allowed" => 0,
                "blocked" => 3,
                "restricted" => 4,
                _ => throw Unsupported("downloads", policy.Downloads)
            };
        }

        if (policy.Extensions is not null)
        {
            if (policy.Extensions.Allowlist is not null)
                managed["ExtensionInstallAllowlist"] =
                    ToStringArray(policy.Extensions.Allowlist);

            if (policy.Extensions.Blocklist is not null)
                managed["ExtensionInstallBlocklist"] =
                    ToStringArray(policy.Extensions.Blocklist);

            if (policy.Extensions.ForceInstall is not null)
                managed["ExtensionInstallForcelist"] =
                    ToStringArray(policy.Extensions.ForceInstall);
        }

        return managed;
    }

    private static JsonArray ToStringArray(IReadOnlyList<string> values)
    {
        var result = new JsonArray();
        foreach (var value in values)
            result.Add(value);

        return result;
    }

    private static InvalidDataException Unsupported(string setting, string value) =>
        new($"Valor não suportado em {setting}: {value}.");
}
