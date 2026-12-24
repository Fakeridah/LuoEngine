# LuoEngine Web (Three.js shell)

Native **ESM** front-end: no bundler. Authoritative gameplay, physics, and proc-mesh generation live in **C# / WASM** (`Luo.WebHost`, T-W2). JavaScript only loads the host, forwards input, and translates `SceneRenderPlan` into Three.js.

## Vendor: `three.module.js`

Pinned in `package.json` (`three@0.171.0`). The runtime imports from `vendor/three.module.js` (committed), not from `node_modules`.

From repo root:

```powershell
cd Web
npm install
copy node_modules\three\build\three.module.js vendor\three.module.js
copy node_modules\three\build\three.core.js vendor\three.core.js
```

On Unix:

```bash
cd Web && npm install && cp node_modules/three/build/three.module.js vendor/three.module.js
```

After upgrading the `three` version in `package.json`, repeat the copy step.

## Local preview

Serve the `Web/` folder (ESM + fetch for fixtures need HTTP, not `file://`):

```powershell
cd Web
npx --yes serve -l 3000
```

Open `http://localhost:3000/`. You should see a dark viewport and a wireframe placeholder box until F1 consumes real drawables.

## Coordinates

| Space | Up | Forward (camera / player facing) |
| --- | --- | --- |
| Engine / `CameraState` | +Y | local **+Z** |
| Three.js (default camera) | +Y | looks toward local **-Z** |

**Do not** change `SourcePlayer` or brush math for Three. Apply engine → Three rotation/position mapping only in `src/render/ThreeRenderer.js` (T-F1).

## Mock host API (matches T-W2 call surface)

Implemented in `src/host.js`. WASM will replace `createHost({ wasmModule })` later.

| Method | Role |
| --- | --- |
| `loadProject(source)` | Load `.luoproject` / level JSON (mock loads `fixtures/render-plan.sample.json`) |
| `injectInput(input)` | `InputState`-shaped object (`move`, `look`, `jumpPressed`, …) |
| `fixedTick(steps?)` | Advance simulation at **128 Hz** (1/128 s per step) |
| `getRenderPlan()` | JSON render plan for Three.js |
| `getCamera()` / `getHud()` | Convenience views into the plan |
| `reset()` | Tear down session |

F0 uses `createMockHost()` only. No movement, collision, or mesh generation in JS.

## Layout

```text
Web/
  index.html          # module entry
  package.json        # pins three (dev/vendor copy only)
  vendor/three.module.js
  fixtures/render-plan.sample.json
  src/
    main.js host.js input.js
    render/ThreeRenderer.js MaterialMap.js HudOverlay.js
    storage/WebSaveStore.js
    audio/WebAudioPlaceholder.js
```

## Publish (T-F6)

Run `Tools/PublishWeb.ps1` from repo root (does not run automatically). Output: `Out/web/LuoEngine/` with `wasm/`, `Web` assets, and referenced `Games/LUO` levels.

## Web manual acceptance (T-F7)

1. **Independent open**: Serve `Web/` or publish output over HTTP; page loads without desktop `LuoPlayer.exe`.
2. **No desktop player**: Confirm no WinForms window; only browser tab active.
3. **128 Hz fixed step**: Console/log shows `fixedTick` once per 1/128 s accumulated (see `main.js` accumulator).
4. **Landing alignment**: Compare spawn Y/Z in level JSON vs in-game HUD after WASM host loads the same level.
5. **Input focus**: Click canvas → pointer lock; WASD only affects sim when focused; blur clears keys.
6. **Menu/pause**: Esc injects pause command to host; overlay visible when WASM sets paused HUD.
7. **Missing files**: Broken fixture/project URL shows boot error banner with message (not blank WebGL).
8. **`proc:box` alignment**: Drawable uses `procmesh:` buffer; feet ray matches box collider half-extents × scale in ProcLab.
9. **Refresh**: Reload page → `loadProject` runs again; session state resets via host `reset()`.

## Next milestones

- Link live WASM exports in `host.js` (`createHost({ wasmModule })`).
- Portal offscreen targets (F5) when `SceneRenderPlan` views carry non-empty `target`.