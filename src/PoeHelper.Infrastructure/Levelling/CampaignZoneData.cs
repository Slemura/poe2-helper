using System.Reflection;
using System.Text.Json.Nodes;
using PoeHelper.Domain.Levelling;

namespace PoeHelper.Infrastructure.Levelling;

// campaign-zones.json: area levels of the current campaign (acts and interludes), read from a Client.txt
// ("Generating level N area" followed by the zone's scene name).
public static class CampaignZoneData
{
    public static CampaignZones Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PoeHelper.Infrastructure.Levelling.campaign-zones.json")
                           ?? throw new InvalidOperationException("campaign-zones.json is not embedded");
        return Parse(JsonNode.Parse(stream)!.AsObject());
    }

    public static CampaignZones Parse(JsonObject json) => new(json["zones"]!.AsArray().Select(z => new CampaignZone(
        (string)z!["code"]!, (int)z["level"]!, ((string?)z["name"] ?? (string)z["code"]!).Trim())));
}
