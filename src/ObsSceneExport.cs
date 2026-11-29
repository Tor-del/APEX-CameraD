using System.Text.Json;

namespace ApexCamera;

public static class ObsSceneExport
{
    public static string Browser(string url, int width, int height)
    {
        string source = "APEX CameraD · Browser", scene = "APEX CameraD", sourceId = Guid.NewGuid().ToString(), sceneId = Guid.NewGuid().ToString();
        return JsonData.Serialize(new
        {
            name = scene,
            current_scene = scene,
            current_program_scene = scene,
            scene_order = new[] { new { name = scene } },
            sources = new object[] { new { name = source, uuid = sourceId, id = "browser_source", versioned_id = "browser_source", enabled = true, settings = new { url, width, height } }, new { name = scene, uuid = sceneId, id = "scene", versioned_id = "scene", settings = new { id_counter = 1, custom_size = false, items = new[] { new { name = source, source_uuid = sourceId, id = 1, visible = true, locked = false, rot = 0, align = 5, pos = new { x = 0, y = 0 }, scale = new { x = 1.0, y = 1.0 }, bounds_type = 0, bounds = new { x = 0, y = 0 }, crop_left = 0, crop_right = 0, crop_top = 0, crop_bottom = 0 } } } } },
            groups = Array.Empty<object>(),
            transitions = Array.Empty<object>(),
            current_transition = "Fade",
            transition_duration = 300,
            resolution = new
            {
                x = width,
                y = height
            }
        });
    }
}
