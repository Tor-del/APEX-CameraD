using System.Text.RegularExpressions;

namespace ApexCamera;

public sealed record RecognitionRule
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Module { get; init; } = "hands";
    public string Gesture { get; init; } = "thumbs_up";
    public string Side { get; init; } = "any";
    public string EventName { get; init; } = "thumbs_up";
    public string Name { get; init; } = "";
    public string? OwnerAppId
    {
        get; init;
    }
    public string? OwnerAppName
    {
        get; init;
    }
    public bool Enabled { get; init; } = true;
    public float Threshold { get; init; } = .6f;
    public int MinDuration { get; init; } = 250;
    public int Cooldown { get; init; } = 1000;

    public static bool ValidName(string? value) => value != null && Regex.IsMatch(value, "^[A-Za-z][A-Za-z0-9_.:-]{0,63}$");
    public static bool ValidLabel(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 80 && !value.Any(char.IsControl);
    public RecognitionRule Normalize() => this with
    {
        Id = Regex.IsMatch(Id ?? "", "^[a-zA-Z0-9_-]{1,64}$") ? Id! : Guid.NewGuid().ToString("N"),
        Name = ValidLabel(Name) ? Name.Trim() : RecognitionCatalog.Label(Gesture),
        Side = RecognitionCatalog.HasSide(Module, Gesture) && Side is "left" or "right" ? Side : "any",
        EventName = ValidName(EventName) ? EventName : Module + "_" + Gesture,
        Threshold = EffectOptions.Clamp(Threshold, .1f, .95f),
        MinDuration = Math.Clamp(MinDuration, 0, 5000),
        Cooldown = Math.Clamp(Cooldown, 100, 30000)
    };
}

public static class RecognitionCatalog
{
    public static string[] Gestures(string module) => module switch
    {
        "face" => ["smile", "mouth_open", "blink", "wink"],
        "hands" => ["thumbs_up", "open_palm", "fist", "victory"],
        "pose" => ["arm_raised"],
        _ => []
    };
    public static bool Valid(string module, string gesture) => Gestures(module).Contains(gesture);
    public static string Label(string gesture) => gesture switch
    {
        "smile" => "Smile",
        "mouth_open" => "Mouth open",
        "blink" => "Both eyes closed",
        "wink" => "Wink",
        "thumbs_up" => "Thumbs up",
        "open_palm" => "Open palm",
        "fist" => "Fist",
        "victory" => "Victory",
        "arm_raised" => "Arm raised",
        _ => gesture
    };
    public static RecognitionRule[] Defaults() => (
        from module in new[] {
            "face",
            "hands",
            "pose"
        }

        from gesture in Gestures(module)
        select new RecognitionRule
        {
            Id = "builtin_" + module + "_" + gesture,
            Name = Label(gesture),
            Module = module,
            Gesture = gesture,
            EventName = module + "_" + gesture,
            Threshold = module == "hands" ? .75f : module == "pose" ? .5f : .6f,
            MinDuration = gesture == "blink" ? 50 : gesture == "wink" ? 150 : 250
        }

    ).ToArray();
    public static RecognitionRule[] Normalize(RecognitionRule[]? rules) => (rules ?? []).Where(r => r != null && Valid(r.Module, r.Gesture)).Select(r => r.Normalize()).DistinctBy(r => r.Id).Take(256).ToArray();
    public static bool HasSide(string module, string gesture) => module is "hands" or "pose" || gesture == "wink";
}

public sealed record RecognitionMatch(float Score, string[] Sides);

public sealed record RecognitionEvent(
    string Type,
    string Name,
    string RuleId,
    string Module,
    string Gesture,
    string Side,
    string[] MatchedSides,
    float Score,
    string SessionId,
    long FrameNumber,
    double CapturedMs,
    string? DisplayName = null,
    string? OwnerAppId = null
);

// Worker-owned gates. An "any" rule aggregates both sides before debounce.
public sealed class RecognitionEvents
{
    sealed class Gate(RecognitionRule rule)
    {
        public RecognitionRule Rule = rule;
        public double? Since;
        public double LastSeen;
        public double Fired = double.NegativeInfinity;
        public bool Latched;
    }

    readonly Dictionary<string, Gate> gates = [];

    public void Reset(string? module = null)
    {
        foreach (var key in gates.Where(p => module == null || p.Value.Rule.Module == module).Select(p => p.Key).ToArray())
            gates.Remove(key);
    }

    public RecognitionEvent[] Evaluate(
        string module,
        RecognitionRule[] rules,
        RawFrame frame,
        string session,
        Func<RecognitionRule, RecognitionMatch> match,
        double maxGapMs = 500
    )
    {
        var active = rules.Where(r => r.Module == module && r.Enabled).ToArray();
        var ids = active.Select(r => r.Id).ToHashSet();
        foreach (var key in gates.Where(p => p.Value.Rule.Module == module && !ids.Contains(p.Key)).Select(p => p.Key).ToArray())
            gates.Remove(key);
        var events = new List<RecognitionEvent>();
        foreach (var rule in active)
        {
            if (!gates.TryGetValue(rule.Id, out var gate) || gate.Rule != rule)
                gates[rule.Id] = gate = new(rule);
            var observation = match(rule);
            bool fresh = frame.CapturedMs >= gate.LastSeen && frame.CapturedMs - gate.LastSeen <= maxGapMs;
            gate.LastSeen = frame.CapturedMs;
            if (!fresh)
            {
                gate.Since = null;
                gate.Latched = false;
            }

            if (!float.IsFinite(observation.Score) || observation.Score < rule.Threshold || observation.Sides.Length == 0)
            {
                gate.Since = null;
                gate.Latched = false;
                continue;
            }

            gate.Since ??= frame.CapturedMs;
            if (!gate.Latched && frame.CapturedMs - gate.Since >= rule.MinDuration && frame.CapturedMs - gate.Fired >= rule.Cooldown)
            {
                gate.Latched = true;
                gate.Fired = frame.CapturedMs;
                events.Add(new(
                        "recognition",
                        rule.EventName,
                        rule.Id,
                        module,
                        rule.Gesture,
                        rule.Side,
                        observation.Sides,
                        observation.Score,
                        session,
                        frame.Number,
                        frame.CapturedMs,
                        rule.Name,
                        rule.OwnerAppId
                    ));
            }
        }

        return events.ToArray();
    }

    public static RecognitionMatch Hands(RecognitionRule rule, HandTrackingResult result)
    {
        var hands = result.Hands.Where(h => h.Gesture == rule.Gesture && (rule.Side == "any" || h.Side == rule.Side)).ToArray();
        return new(hands.Length == 0 ? 0 : hands.Max(h => h.Confidence), hands.Select(h => h.Side).Distinct().ToArray());
    }

    public static RecognitionMatch Pose(RecognitionRule rule, TrackingResult result)
    {
        var sides = new[] {
            "left",
            "right"
        }.Where(s => rule.Side == "any" || rule.Side == s)
            .Where(s => PoseGeometry.ArmRaised(result, s, rule.Threshold))
            .ToArray();
        float score = sides.Length == 0 ? 0 : sides.Max(s => Math.Min(result.Points.First(p => p.Name == s + "_wrist").Confidence, result.Points.First(p => p.Name == s + "_shoulder").Confidence));
        return new(score, sides);
    }

    public static RecognitionMatch Face(RecognitionRule rule, FaceTrackingResult result)
    {
        if (result.State != "present" || result.Measurements is not { } m)
            return new(0, []);
        float left = 1 - Math.Clamp(m.LeftEyeOpenRatio / .25f, 0, 1), right = 1 - Math.Clamp(m.RightEyeOpenRatio / .25f, 0, 1);
        return rule.Gesture switch
        {
            "smile" => new(m.SmileScore, ["face"]),
            "mouth_open" => new(Math.Clamp(m.MouthOpenRatio / .5f, 0, 1), ["face"]),
            "blink" => new(Math.Min(left, right), ["face"]),
            "wink" => Wink(),
            _ => new(0, [])
        };
        RecognitionMatch Wink()
        {
            var sides = new List<string>();
            float score = 0;
            if (rule.Side is "any" or "left" && m.RightEyeOpenRatio > .15f)
            {
                sides.Add("left");
                score = left;
            }

            if (rule.Side is "any" or "right" && m.LeftEyeOpenRatio > .15f)
            {
                sides.Add("right");
                score = Math.Max(score, right);
            }

            return new(score, sides.ToArray());
        }
    }
}
