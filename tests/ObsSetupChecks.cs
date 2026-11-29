using System.Text.Json;
using ApexCamera;

static class ObsSetupChecks
{
    static void Check(bool ok, string text)
    {
        if (!ok)
            throw new Exception(text);
        Console.WriteLine("PASS " + text);
    }

    public static async Task Run()
    {
        const string url = "http://127.0.0.1:17381/obs#token=new";
        var obs = new FakeObs();
        var added = await ObsSourceSetup.Ensure(obs.Request, true, url, 1280, 720);
        var updatedResult = await ObsSourceSetup.Ensure(obs.Request, true, url, 1920, 1080);
        Check(
            added.AddedToScene && !updatedResult.AddedToScene && added.SourceName == updatedResult.SourceName,
            "OBS setup distinguishes a successful addition from an update of the same source"
        );
        Check(
            obs.Inputs.Count == 1 && obs.Items.Count == 1 && obs.Created == 1,
            "repeated OBS browser setup updates resolution without duplicate inputs or scene items"
        );
        Check(obs.Inputs.Values.Single().Settings.GetProperty("width").GetInt32() == 1920, "OBS browser receives the current output dimensions");
        var value = obs.Inputs.Single();
        obs.Inputs.Clear();
        obs.Inputs["Renamed by user"] = value.Value;
        obs.Items.Clear();
        obs.Items.Add("Renamed by user");
        await ObsSourceSetup.Ensure(obs.Request, true, url.Replace("new", "rotated"), 640, 480);
        Check(
            obs.Created == 1 && obs.Items.Count == 1 && obs.Inputs.Values.Single().Settings.GetProperty("url").GetString()!.EndsWith("rotated"),
            "renamed browser and rotated token reuse the same OBS source"
        );
        obs.Items.Clear();
        await ObsSourceSetup.Ensure(obs.Request, true, url, 640, 480);
        await ObsSourceSetup.Ensure(obs.Request, true, url, 640, 480);
        Check(obs.Inputs.Count == 1 && obs.Items.Count == 1, "existing input is added once to a new OBS scene");
        await ObsSourceSetup.Ensure(obs.Request, true, url, 640, 480, "Chosen scene");
        Check(obs.LastScene == "Chosen scene", "OBS setup targets the user-selected scene without switching the current program scene");
        obs.Nested = true;
        obs.Items.Clear();
        await ObsSourceSetup.Ensure(obs.Request, true, url, 640, 480);
        Check(obs.Items.Count == 0 && obs.Created == 1, "a source inside an OBS group is not added again to the scene root");
        var conflict = new FakeObs();
        conflict.Inputs["APEX CameraD · Browser"] = ("browser_source", JsonSerializer.SerializeToElement(new
        {
            url = "https://example.org"
        }));
        bool rejected = false;
        try
        {
            await ObsSourceSetup.Ensure(conflict.Request, true, url, 640, 480);
        }
        catch (System.IO.IOException)
        {
            rejected = true;
        }

        Check(rejected && conflict.Created == 0, "an unrelated OBS source name collision is preserved");
        var camera = new FakeObs();
        await ObsSourceSetup.Ensure(camera.Request, false, url, 1280, 720);
        await ObsSourceSetup.Ensure(camera.Request, false, url, 1280, 720);
        Check(
            camera.Created == 1 && camera.Inputs.Count == 1 && camera.Items.Count == 1,
            "repeated virtual camera setup recognizes the Windows Virtual Camera suffix and adds no duplicates"
        );
        Check(
            camera.Inputs.Values.Single().Settings.GetProperty("video_device_id").GetString() == FakeObs.Device,
            "virtual camera setup uses the actual OBS device identifier"
        );
        Check(
            camera.Filters.Count == 1 && camera.FiltersCreated == 1 && obs.Filters.Count == 0,
            "camera setup adds one Chroma Key filter while browser setup adds none"
        );
        var filter = camera.Filters.Single();
        camera.Filters.Clear();
        camera.Filters["User renamed key"] = (filter.Value.Kind, JsonSerializer.SerializeToElement(new
        {
            similarity = 777,
            key_color = 0
        }), false);
        await ObsSourceSetup.Ensure(camera.Request, false, url, 1280, 720, chromaColor: "#112233");
        var updated = camera.Filters.Single().Value;
        Check(
            camera.Filters.Count == 1 && camera.FiltersCreated == 1 && updated.Enabled && updated.Settings.GetProperty("key_color").GetUInt32() == 0xff332211 && updated.Settings.GetProperty("similarity").GetInt32() == 777,
            "renamed chroma filters are reused, enabled and synchronized to the custom RGB color without losing tuning"
        );
        var missing = new FakeObs
        {
            DeviceAvailable = false
        };
        rejected = false;
        try
        {
            await ObsSourceSetup.Ensure(missing.Request, false, url, 640, 480);
        }
        catch (System.IO.IOException)
        {
            rejected = true;
        }

        Check(rejected && missing.Inputs.Count == 0 && missing.Items.Count == 0, "a missing virtual camera leaves no temporary OBS input");
        Check(
            new Settings().Ui.VirtualCameraEnabled && !new Settings().BrowserOutputEnabled,
            "virtual camera defaults on and browser output defaults off"
        );
    }

    sealed class FakeObs
    {
        public const string Device = "APEX CameraD Windows Virtual Camera:symbolic-link";
        public Dictionary<string, (string Kind, JsonElement Settings)> Inputs = [];
        public List<string> Items = [];
        public int Created;
        public bool DeviceAvailable = true, Nested;
        public string? LastScene;
        public Dictionary<string, (string Kind, JsonElement Settings, bool Enabled)> Filters = [];
        public int FiltersCreated;

        public Task<JsonElement> Request(string type, object request)
        {
            var data = JsonSerializer.SerializeToElement(request);
            string Name() => data.GetProperty("inputName").GetString()!;
            object result = new
            {
            };
            if (data.TryGetProperty("sceneName", out var scene))
                LastScene = scene.GetString();
            switch (type)
            {
                case "GetCurrentProgramScene":
                    result = new
                    {
                        currentProgramSceneName = "Scene"
                    };
                    break;
                case "GetInputList":
                    result = new
                    {
                        inputs = Inputs.Select(i => new { inputName = i.Key, inputKind = i.Value.Kind }).ToArray()
                    };
                    break;
                case "GetInputSettings":
                    result = new
                    {
                        inputSettings = Inputs[Name()].Settings
                    };
                    break;
                case "CreateInput":
                    Inputs.Add(Name(), (data.GetProperty("inputKind").GetString()!, data.GetProperty("inputSettings").Clone()));
                    Items.Add(Name());
                    Created++;
                    break;
                case "SetInputSettings":
                    var input = Inputs[Name()];
                    Inputs[Name()] = (input.Kind, data.GetProperty("inputSettings").Clone());
                    break;
                case "GetSceneItemList":
                    result = Nested ? new
                    {
                        sceneItems = new[] {
                            new
                            {
                                sourceName = "Group",
                                sceneItemId = 10,
                                isGroup = true
                            }
                        }
                    } : (object)new
                    {
                        sceneItems = Items.Select((n, i) => new { sourceName = n, sceneItemId = i }).ToArray()
                    };
                    break;
                case "GetGroupSceneItemList":
                    result = new
                    {
                        sceneItems = new[] {
                            new
                            {
                                sourceName = Inputs.Keys.Single(),
                                sceneItemId = 11
                            }
                        }
                    };
                    break;
                case "CreateSceneItem":
                    Items.Add(data.GetProperty("sourceName").GetString()!);
                    break;
                case "SetSceneItemEnabled":
                    break;
                case "GetInputPropertiesListPropertyItems":
                    result = new
                    {
                        propertyItems = DeviceAvailable ? new[] {
                            new
                            {
                                itemName = "APEX CameraD Windows Virtual Camera",
                                itemValue = Device,
                                itemEnabled = true
                            }
                        } : []
                    };
                    break;
                case "RemoveInput":
                    Inputs.Remove(Name());
                    Items.RemoveAll(n => n == Name());
                    break;
                case "GetSourceFilterList":
                    result = new
                    {
                        filters = Filters.Select(f => new { filterName = f.Key, filterKind = f.Value.Kind }).ToArray()
                    };
                    break;
                case "CreateSourceFilter":
                    Filters.Add(
                        data.GetProperty("filterName").GetString()!,
                        (data.GetProperty("filterKind").GetString()!, data.GetProperty("filterSettings").Clone(), true)
                    );
                    FiltersCreated++;
                    break;
                case "SetSourceFilterSettings":
                    {
                        string name = data.GetProperty("filterName").GetString()!;
                        var f = Filters[name];
                        var merged = f.Settings.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
                        foreach (var p in data.GetProperty("filterSettings").EnumerateObject())
                            merged[p.Name] = p.Value.Clone();
                        Filters[name] = (f.Kind, JsonSerializer.SerializeToElement(merged), f.Enabled);
                        break;
                    }

                case "SetSourceFilterEnabled":
                    {
                        string name = data.GetProperty("filterName").GetString()!;
                        var f = Filters[name];
                        Filters[name] = (f.Kind, f.Settings, data.GetProperty("filterEnabled").GetBoolean());
                        break;
                    }

                default:
                    throw new Exception("Unexpected OBS request: " + type);
            }

            return Task.FromResult(JsonSerializer.SerializeToElement(result));
        }
    }
}
