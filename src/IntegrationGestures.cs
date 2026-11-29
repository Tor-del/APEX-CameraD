namespace ApexCamera;

public sealed record RequestedGesture(
    string Key,
    string Name,
    string Module,
    string Gesture,
    string Side = "any",
    float Threshold = .6f,
    int MinDuration = 250,
    int Cooldown = 1000
)
{
    public static RequestedGesture[] Validate(RequestedGesture[]? values)
    {
        if (values == null)
            return [];
        if (values.Length > 16)
            throw new ArgumentException("At most 16 gestures per request");
        if (values.Any(v => v == null || !RecognitionRule.ValidName(v.Key) || !RecognitionRule.ValidLabel(v.Name) || !RecognitionCatalog.Valid(v.Module, v.Gesture) || v.Side is not ("any" or "left" or "right") || (!RecognitionCatalog.HasSide(v.Module, v.Gesture) && v.Side != "any") || !float.IsFinite(v.Threshold) || v.Threshold < .1f || v.Threshold > .95f || v.MinDuration < 0 || v.MinDuration > 5000 || v.Cooldown < 100 || v.Cooldown > 30000) || values.Select(v => v.Key).Distinct().Count() != values.Length)
            throw new ArgumentException("Invalid or duplicate gesture definition");
        return values.Select(v => v with { Name = v.Name.Trim() }).ToArray();
    }

    public RecognitionRule ToRule(AuthorizedApp app) => new()
    {
        Name = Name,
        Module = Module,
        Gesture = Gesture,
        Side = Side,
        EventName = Key,
        Threshold = Threshold,
        MinDuration = MinDuration,
        Cooldown = Cooldown,
        OwnerAppId = app.Id,
        OwnerAppName = app.AppName
    };
}

public sealed record RegisteredGesture(string Key, string RuleId, string Name);
