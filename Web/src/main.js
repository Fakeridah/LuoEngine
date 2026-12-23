import { createHost } from './host.js';
import { createInputCollector } from './input.js';
import { ThreeRenderer } from './render/ThreeRenderer.js';
import { HudOverlay } from './render/HudOverlay.js';
import { WebSaveStore } from './storage/WebSaveStore.js';
import { silentAudio } from './audio/WebAudioPlaceholder.js';

const canvas = /** @type {HTMLCanvasElement} */ (document.getElementById('canvas'));

async function bootstrap() {
  const host = await createHost({
    fixtureUrl: new URL('../fixtures/render-plan.sample.json', import.meta.url).href,
  });
  const renderer = new ThreeRenderer(canvas);
  const hud = new HudOverlay();
  const input = createInputCollector(host);
  const saves = new WebSaveStore();

  input.bind(canvas);
  await host.loadProject({ mock: true });

  function frame() {
    renderer.applyRenderPlan(host.getRenderPlan());
    hud.apply(host.getHud());
    renderer.render();
    requestAnimationFrame(frame);
  }
  requestAnimationFrame(frame);

  console.info('[Luo Web] F0 skeleton; sim authority = WASM (W2). Audio stub:', !!silentAudio);
  void saves;
}

bootstrap().catch((err) => {
  console.error('[Luo Web] bootstrap failed:', err);
  document.body.insertAdjacentHTML(
    'beforeend',
    '<pre id="boot-error" style="color:#f88;padding:1rem"></pre>',
  );
  const el = document.getElementById('boot-error');
  if (el) el.textContent = String(err);
});