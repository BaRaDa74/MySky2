# MySky2 — MCP for Unity: how to control the editor

**Last verified:** 2026-11-30
**Scope:** the `com.coplaydev.unity-mcp` bridge that lets an agent drive the open Unity Editor.
This is *not* the game spec — see `mysky2-stage1-spec.md` and `production-status.md` for that.

---

## 1. What is running

| Thing | Value |
|---|---|
| Package | `com.coplaydev.unity-mcp` **10.3.0** (`Library/PackageCache/com.coplaydev.unity-mcp@…`) |
| Server | `mcp-for-unity-server` **3.4.11** on FastMCP 3.4.11 |
| Transport | **streamable HTTP**, endpoint `http://127.0.0.1:8080/mcp` |
| Health | `GET http://127.0.0.1:8080/health` → `{"status":"healthy","version":"10.3.0"}` |
| Server PID | `Library/MCPForUnity/RunState/mcp_http_8080.pid` (15808 as of last check) |
| Server log | `Library/MCPForUnity/Logs/server-launch-8080.log` |
| Editor bridge | WebSocket `/hub/plugin`, plugin room = instances resource |
| Visible surface | **49 tools**, **19 resources** |

Unity → server is a **WebSocket the editor opens** (`/hub/plugin`). That means the HTTP port being
open is *not* proof the editor is reachable: `127.0.0.1:8080` is a separate Python process, and if the
editor is closed the server stays up and reports zero instances. Always check `mcpforunity://instances`
before blaming a tool.

Last observed session: instance `MySky2@bf7c3a5df91033d7`, Unity `6000.3.17f1`, platform
`WindowsEditor`, scene `Assets/Scenes/GalaxyTest.unity`, not playing, `ready_for_tools: true`.

---

## 2. Health / readiness check (do this first)

```bash
curl -s -m 5 http://127.0.0.1:8080/health
```

Expect `{"status":"healthy",…}`. A 404 on `/` is **normal** — there is no web UI.

Then confirm the editor is actually attached, via the instance list (§4). Fast truth table:

| Symptom | Meaning |
|---|---|
| `/health` connection refused | server process is dead — restart the bridge from Unity |
| `/health` OK, `instance_count: 0` | server up, **editor not connected** (closed, or domain reloading) |
| Tool returns `ready_for_tools: false` | editor busy (compiling, importing, play-mode change) — read `blocking_reasons` |
| `POST /mcp` → **406 Not Acceptable** | missing `Accept: application/json, text/event-stream` |

---

## 3. Protocol gotchas (cost me time — read these)

1. **`Accept` header is mandatory.** Send `Accept: application/json, text/event-stream` or you get
   `406`. A plain `POST` with only `Content-Type` will not work.
2. **Two-step handshake.** `initialize` → read the `mcp-session-id` **response header** → send
   `notifications/initialized` with that header → then real calls. No session header = no tools.
3. **Responses are SSE.** Every reply is `event: message` followed by `data: {json}`. Strip the
   `data: ` prefix before parsing. Out-of-band log notifications can arrive on the same stream, so
   filter for the frame that has `"id"` / `"result"`.
4. **Reuse the session id.** Each fresh `initialize` creates a new transport (visible as
   `Created new transport with session ID` spam in the launch log). Initialize once per shell and keep
   the id.
5. **Resources are addressed by URI, never name.** `mcpforunity://editor/state` works;
   `editor_state` (the *name*) 404s. Don't swap `/` and `_`.
6. **Resource payloads are wrapped**: the content is under a top-level `data` object, and inside the
   SSE text it is a JSON **string** that needs a second parse.
7. **Paths are relative to `Assets/`** and use forward slashes.
8. **Paging for big payloads**: `manage_scene(action="get_hierarchy")` with `page_size`≈50 + `cursor`;
   `manage_components(action="get_components")` with `include_properties=false` and `page_size`≈10.

---

## 4. Controlling it — copy/paste helper

Drop this in `~/.mcp.sh`, `chmod +x`, then `./mcp.sh tools/list`, `./mcp.sh resources/read '{"uri":"…"}'`, etc.

```bash
#!/bin/bash
# usage: mcp.sh <method> <params-json>      e.g. mcp.sh tools/list '{}'
SID=/tmp/mcp_sid
if [ ! -s "$SID" ]; then
  curl -s -m 20 -D /tmp/hdr -X POST http://127.0.0.1:8080/mcp \
    -H 'Content-Type: application/json' \
    -H 'Accept: application/json, text/event-stream' \
    -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"buffy","version":"1.0"}}}' >/dev/null
  grep -i '^mcp-session-id:' /tmp/hdr | tr -d '\r' | awk '{print $2}' > "$SID"
  curl -s -m 20 -X POST http://127.0.0.1:8080/mcp \
    -H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream' \
    -H "mcp-session-id: $(cat $SID)" \
    -d '{"jsonrpc":"2.0","method":"notifications/initialized"}' >/dev/null
fi
curl -s -m "${TIMEOUT:-30}" -X POST http://127.0.0.1:8080/mcp \
  -H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream' \
  -H "mcp-session-id: $(cat $SID)" \
  -d "{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"$1\",\"params\":${2:-{\}}}" \
  | sed -n 's/^data: //p'
```

Delete `/tmp/mcp_sid` to force a re-handshake after a server restart.

Quick calls:

```bash
./mcp.sh resources/read '{"uri":"mcpforunity://instances"}'
./mcp.sh resources/read '{"uri":"mcpforunity://editor/state"}'
./mcp.sh resources/read '{"uri":"mcpforunity://project/info"}'
./mcp.sh tools/call '{"name":"read_console","arguments":{"action":"get","types":["error","warning"],"count":20}}'
./mcp.sh tools/call '{"name":"manage_scene","arguments":{"action":"get_hierarchy","page_size":50}}'
```

---

## 5. Tool inventory (49 visible)

**Core (always on, 25).** `batch_execute`, `execute_menu_item`, `find_gameobjects`, `find_in_file`,
`manage_asset`, `manage_build`, `manage_camera`, `manage_components`, `manage_editor`,
`manage_gameobject`, `manage_graphics`, `manage_material`, `manage_packages`, `manage_physics`,
`manage_prefabs`, `manage_scene`, `refresh_unity`, `apply_text_edits`, `create_script`,
`delete_script`, `validate_script`, `manage_script`, `get_sha`, `read_console`, `script_apply_edits`

**Scripting extras.** `manage_script_capabilities`, `manage_scriptable_object`, `manage_shader`,
`manage_texture`, `execute_code` (arbitrary C# method body in the Editor), `execute_custom_tool`

**Testing.** `run_tests` (async → `job_id`), `get_test_job` (poll)

**Docs / reflection.** `unity_reflect` (live C# API via reflection), `unity_docs` — *use these before
writing Unity API code; training data on URP / Input System / shaders is unreliable.*

**Other groups.** `manage_animation`, `manage_ui` (UI Toolkit), `manage_vfx`, `manage_profiler`,
`manage_probuilder`, `manage_tools` (toggle groups), `set_active_instance`, `blender_bridge`,
`generate_image` / `generate_audio` / `generate_model`, `import_model`, `import_model_file`,
`debug_request_context`

### Resources (19)

```
mcpforunity://instances              active editor sessions
mcpforunity://editor/state           play mode, scene, compilation, ready_for_tools
mcpforunity://editor/selection       current selection
mcpforunity://editor/active-tool     active editor tool
mcpforunity://editor/windows         open editor windows
mcpforunity://editor/prefab-stage    prefab stage
mcpforunity://project/info           root, name, Unity version, platform
mcpforunity://project/tags
mcpforunity://project/layers
mcpforunity://tests                  test inventory
mcpforunity://tool-groups            group ↔ tool mapping
mcpforunity://menu-items             valid paths for execute_menu_item
mcpforunity://custom-tools           project custom tools (check first)
mcpforunity://scene/cameras
mcpforunity://scene/volumes
mcpforunity://scene/gameobject-api
mcpforunity://rendering/stats
mcpforunity://pipeline/renderer-features
mcpforunity://prefab-api
```

---

## 6. Standard workflows for this project

**After any C# edit**
```bash
./mcp.sh tools/call '{"name":"refresh_unity","arguments":{"action":"refresh","compile":"request"}}'
./mcp.sh tools/call '{"name":"read_console","arguments":{"action":"get","types":["error","warning"],"count":30}}'
```
`read_console` returning `Retrieved 0 log entries` is the clean state. Don't trust a compile until you
have seen that.

**Play mode** (needed for the still-unverified §4 checklist)
```
manage_editor  {"action":"play"}      # then read mcpforunity://editor/state
manage_editor  {"action":"stop"}
```
Entering Play mode on `GalaxyTest` is the one thing `production-status.md` §4 still owes. Static
inspection of the HUD is **not** verification — the camera must be watched, and `F1`/`F2`/`F3` must
change the readout without moving it.

**Tests** — `run_tests` is async: `run_tests` → `job_id` → `get_test_job`. This runs **in the live
editor** and is fine for a quick signal, but the authoritative suite record is still the batchmode
recipe in `production-status.md` §3 (throwaway copy, because the open editor holds the project lock).
Copy results over `Logs/editmode-results.xml` only from that run.

**Execution** — `execute_code` runs a C# method body inside the Editor with full API access. Fast and
powerful; it can mutate saved state, so prefer `manage_*` tools and use this for read-only probes.

---

## 7. Constraints that still apply through MCP

`production-status.md` §6 is binding for anything written this way too:

- `MySky2.Core` keeps `noEngineReferences: true` and `"references": []` — no `UnityEngine` types.
- **No new packages**; `com.unity.mathematics` must not be added.
- No `UnityEngine.Random` / `System.Random` in `MySky2.Core`.
- One public type per file; folder ↔ namespace 1:1.
- Do not touch `SampleScene`, `Assets/TutorialInfo/*`, `Assets/Readme.asset`,
  `Assets/InputSystem_Actions.inputactions`, or `ProjectSettings/*` (beyond the applied
  `EditorBuildSettings.asset` entry).
- Suite must stay green with a clean console before moving past a stage.
- No Stage 6 exists in the spec — the next scope is the user's call.

---

## 8. Restarting the bridge

If the server is dead (`/health` refuses) or the editor is not in `mcpforunity://instances`:

1. Server is normally started/owned by the Unity package window (`MCP for Unity` → HTTP server). The
   manual equivalent, as recorded in `server-launch-8080.log`, is launching the FastMCP server on
   `127.0.0.1:8080`; it is a pip/FastMCP install, not a project dependency.
2. Restart it, then re-open/refocus the Editor window so the WebSocket re-registers.
3. Re-check `/health`, then `mcpforunity://instances` for exactly **one** entry.
4. Delete `/tmp/mcp_sid` and re-handshake.

If more than one instance is ever connected, pin one before any tool call:
`set_active_instance {"instance_id":"MySky2@bf7c3a5df91033d7"}` (or pass `unity_instance=` per call).

---

## 9. Note on this file

`Assets/Docs/*.meta` is generated by Unity on the next import; there is nothing to author for it.
The project is not a git repository — this file exists only on disk.
