/**
 * Thin JS facade over WebGameHost WASM exports (T-W2).
 * F0: mock implementation + stable call surface for webcore to wire later.
 *
 * Host API (all authoritative gameplay stays in WASM; no movement/collision here):
 *   loadProject(source)  — JSON text or descriptor; returns { ok }
 *   injectInput(input)   — InputState-shaped plain object
 *   fixedTick(steps?)    — advance 128 Hz simulation (default 1 step)
 *   getRenderPlan()      — SceneRenderPlan DTO (JSON-serializable)
 *   getCamera()          — CameraState subset for the active view
 *   getHud()             — screen texts/sprites from plan (F3 expands)
 *   reset()              — unload session
 */

export const FIXED_HZ = 128;
export const FIXED_DT = 1 / FIXED_HZ;

/**
 * @typedef {Object} InputStateDto
 * @property {{ x: number, y: number }} move
 * @property {{ x: number, y: number }} look
 * @property {boolean} jumpPressed
 * @property {boolean} jumpHeld
 * @property {boolean} crouch
 * @property {boolean} [sprint]
 */

/**
 * Mock host for F0–F2 development before browser-wasm is linked.
 * @param {{ fixtureUrl?: string, initialRenderPlan?: object }} [options]
 */
export function createMockHost(options = {}) {
  let projectLoaded = false;
  let tickCount = 0;
  /** @type {InputStateDto | null} */
  let lastInput = null;
  /** @type {object | null} */
  let renderPlan = options.initialRenderPlan ?? null;

  return {
    mode: 'mock',
    fixedHz: FIXED_HZ,
    fixedDt: FIXED_DT,

    async loadProject(source) {
      projectLoaded = true;
      tickCount = 0;
      if (!renderPlan && options.fixtureUrl) {
        const res = await fetch(options.fixtureUrl);
        renderPlan = await res.json();
      }
      const label = typeof source === 'string' ? source : '<object>';
      return { ok: true, project: label };
    },

    /** @param {InputStateDto} input */
    injectInput(input) {
      lastInput = { ...input };
    },

    fixedTick(steps = 1) {
      if (!projectLoaded) {
        return { ok: false, reason: 'no-project' };
      }
      tickCount += steps;
      return { ok: true, tickCount };
    },

    getRenderPlan() {
      return renderPlan;
    },

    getCamera() {
      if (!renderPlan) return null;
      const views = renderPlan.views ?? [];
      const main = views.find((v) => v.isMain) ?? views[0];
      return main?.camera ?? renderPlan.camera ?? null;
    },

    getHud() {
      return renderPlan?.hud ?? { screenTexts: [], screenSprites: [] };
    },

    reset() {
      projectLoaded = false;
      tickCount = 0;
      lastInput = null;
    },

    dispose() {},

    _debug: () => ({ tickCount, lastInput }),
  };
}

function mkdirp(fs, dir) {
  const parts = dir.split('/').filter(Boolean);
  let cur = '';
  for (const p of parts) {
    cur += '/' + p;
    try { fs.mkdir(cur); } catch { /* exists */ }
  }
}

async function fetchBytes(url) {
  const res = await fetch(url);
  if (!res.ok) throw new Error('fetch failed ' + url + ' ' + res.status);
  return new Uint8Array(await res.arrayBuffer());
}

async function fetchText(url) {
  const res = await fetch(url);
  if (!res.ok) throw new Error('fetch failed ' + url + ' ' + res.status);
  return res.text();
}

async function writeUrl(fs, url, dest) {
  mkdirp(fs, dest.slice(0, dest.lastIndexOf('/')));
  fs.writeFile(dest, await fetchBytes(url));
}

/**
 * @param {{ wasmBase?: string, projectUrl?: string, projectRootUrl?: string, level?: string }} [options]
 */
async function createWasmHost(options) {
  const wasmBase = options.wasmBase ?? new URL('../../wasm/', import.meta.url).href;
  const { dotnet } = await import(new URL('dotnet.js', wasmBase).href);
  const runtime = await dotnet
    .withConfigSrc(new URL('blazor.boot.json', wasmBase).href)
    .withApplicationArguments()
    .create();
  const exports = await runtime.getAssemblyExports('Luo.WebHost.dll');
  const api = exports.Luo.WebHost.WebExports;
  const fs = runtime.Module.FS;
  const projectUrl = options.projectUrl ?? new URL('../Games/LUO/PortalLab.luoproject', import.meta.url).href;
  const projectRootUrl = options.projectRootUrl ?? new URL('../Games/LUO/', import.meta.url).href;
  const projectJson = await fetchText(projectUrl);
  const project = JSON.parse(projectJson);
  const vfsRoot = '/Games/LUO';
  mkdirp(fs, vfsRoot);
  fs.writeFile(vfsRoot + '/project.json', projectJson);
  const levels = project.levels ?? {};
  for (const rel of Object.values(levels)) {
    await writeUrl(fs, new URL(rel, projectRootUrl).href, vfsRoot + '/' + rel.replace(/\\/g, '/'));
  }
  const contentFiles = [
    'Content/Meshes/portal.obj',
    'Content/Meshes/portal-fringe.obj',
    'Content/Meshes/PortalNoise4.png',
  ];
  for (const rel of contentFiles) {
    try { await writeUrl(fs, new URL(rel, projectRootUrl).href, vfsRoot + '/' + rel); }
    catch (err) { console.warn('[Luo Web] missing content', rel, err); }
  }

  let lastPlan = null;
  return {
    mode: 'wasm',
    fixedHz: FIXED_HZ,
    fixedDt: FIXED_DT,
    async loadProject() {
      const result = JSON.parse(api.LoadProject(projectJson, vfsRoot, options.level ?? project.entryLevel ?? null));
      if (result.ok === false) throw new Error(result.error ?? 'LoadProject failed');
      lastPlan = JSON.parse(api.GetRenderPlan());
      return { ok: true };
    },
    injectInput(input) {
      api.InjectInput(JSON.stringify(input ?? {}));
    },
    fixedTick(steps = 1) {
      const result = JSON.parse(api.FixedTick(steps));
      if (result.ok === false) throw new Error(result.error ?? 'FixedTick failed');
      lastPlan = JSON.parse(api.GetRenderPlan());
      return result;
    },
    getRenderPlan() { return lastPlan; },
    getCamera() {
      const views = lastPlan?.views ?? [];
      const main = views.find((v) => v.isMain) ?? views[0];
      return main?.camera ?? lastPlan?.camera ?? null;
    },
    getHud() { return lastPlan?.hud ?? { screenTexts: [], screenSprites: [] }; },
    reset() { api.Reset(); lastPlan = null; },
    dispose() { api.Reset(); },
  };
}

/**
 * @param {{ wasmModule?: unknown, fixtureUrl?: string, projectUrl?: string, projectRootUrl?: string, wasmBase?: string, level?: string, mock?: boolean }} [options]
 */
export async function createHost(options = {}) {
  if (options.mock) return createMockHost(options);
  try {
    return await createWasmHost(options);
  } catch (err) {
    console.warn('[Luo Web] WASM host failed, mock fallback:', err);
    return createMockHost(options);
  }
}