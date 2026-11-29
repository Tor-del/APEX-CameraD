namespace ApexCamera;

public sealed partial class LocalServer
{
    Task ChangeSettings(Func<Settings, Settings> change)
    {
        if (EditSettings != null)
            return EditSettings(change);
        Apply(change(pipeline.Settings));
        return Task.CompletedTask;
    }

    async Task<RegisteredGesture[]> InstallIntegrationGestures(AuthorizedApp app, RequestedGesture[] definitions)
    {
        var rules = definitions.Select(v => v.ToRule(app).Normalize()).ToArray();
        await ChangeSettings(s =>
        {
            if (s.RecognitionRules.Length + rules.Length > 256)
                throw new ArgumentException("Gesture limit reached");
            return s with
            {
                RecognitionRules = s.RecognitionRules.Concat(rules).ToArray()
            };
        });
        return definitions.Zip(rules, (definition, rule) => new RegisteredGesture(definition.Key, rule.Id, rule.Name)).ToArray();
    }

    Task RemoveIntegrationGestures(string id) => ChangeSettings(s => s with { RecognitionRules = s.RecognitionRules.Where(r => r.OwnerAppId != id).ToArray() });
}
