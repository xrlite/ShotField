import addon_utils
import bpy

addon_utils.enable("blender_mcp_addon", default_set=True)


def start_server():
    try:
        bpy.ops.blendermcp.start_server()
    except Exception as exc:
        print("[ShotField] Blender MCP start failed:", exc)
    return None


bpy.app.timers.register(start_server, first_interval=2.0)
