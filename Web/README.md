# LuoEngine Web (Three.js shell)

Native **ESM** front-end: no bundler. Authoritative gameplay, physics, and proc-mesh generation live in **C# / WASM** (`Luo.WebHost`, T-W2). JavaScript only loads the host, forwards input, and translates `SceneRenderPlan` into Three.js.

## Vendor: `three.module.js`

Pinned in `package.json` (`three@0.171.0`). The runtime imports from `vendor/three.module.js` (committed), not from `node_modules`.

From repo root:

```powershell
cd Web
npm install
copy node_modules\three\build\three.module.js vendor\three.module.js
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

## Next milestones

- **T-F1**: Apply full `SceneRenderPlan` (meshes from proc buffers, materials, camera mapping).
- **T-W2 / T-W4**: Wire WASM host and stabilize DTO vs `fixtures/render-plan.sample.json`.