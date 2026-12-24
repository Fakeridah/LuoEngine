import { createHost, FIXED_DT, FIXED_HZ } from './host.js';
import { createInputCollector } from './input.js';
import { ThreeRenderer } from './render/ThreeRenderer.js';
import { HudOverlay } from './render/HudOverlay.js';
import { WebSaveStore } from './storage/WebSaveStore.js';
import { silentAudio } from './audio/WebAudioPlaceholder.js';

const canvas = /** @type {HTMLCanvasElement} */ (document.getElementById('canvas'));
const MAX_CATCHUP_STEPS = 8;

async function bootstrap() {
  const host = await createHost({
    fixtureUrl: new URL('../fixtures/render-plan.sample.json', import.meta.url).href,
    wasmBase: new URL('../wasm/', import.meta.url).href,
    projectUrl: new URL('../Games/LUO/PortalLab.luoproject', import.meta.url).href,
    projectRootUrl: new URL('../Games/LUO/', import.meta.url).href,
    level: 'luo.portal-lab',
  });
  const renderer = new ThreeRenderer(canvas);
  const hud = new HudOverlay();
  const input = createInputCollector(host);
  const saves = new WebSaveStore();

  input.bind(canvas);
  await host.loadProject({ mock: host.mode === 'mock' });

  let accumulator = 0;
  let last = performance.now();

  function frame(now) {
    const dt = Math.min(0.1, (now - last) / 1000);
    last = now;
    accumulator += dt;
    let steps = 0;
    while (accumulator >= FIXED_DT && steps < MAX_CATCHUP_STEPS) {
      input.sampleForTick();
      host.fixedTick(1);
      accumulator -= FIXED_DT;
      steps += 1;
    }

    renderer.applyRenderPlan(host.getRenderPlan());
    hud.apply(host.getHud());
    renderer.render();
    requestAnimationFrame(frame);
  }
  requestAnimationFrame(frame);

  window.addEventListener('beforeunload', () => saves.flush?.());
  console.info('[Luo Web] F3 loop @', FIXED_HZ, 'Hz; audio stub:', !!silentAudio);
}

bootstrap().catch((err) => {
  console.error('[Luo Web] bootstrap failed:', err);
  document.body.insertAdjacentHTML(
    'beforeend',
    '<pre id="boot-error" style="color:#f88;padding:1rem"></pre>',
  );
  const el = document.getElementById('boot-error');
  if (el) el.textContent = String(err?.message ?? err);
});