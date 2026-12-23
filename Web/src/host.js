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

/**
 * @param {{ wasmModule?: unknown, fixtureUrl?: string }} [options]
 */
export async function createHost(options = {}) {
  if (options.wasmModule) {
    throw new Error('WASM WebGameHost not linked yet (T-W2); use mock host.');
  }
  return createMockHost(options);
}