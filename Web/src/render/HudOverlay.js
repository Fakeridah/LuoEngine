/**
 * DOM HUD for screen texts/sprites from render plan (T-F3/F4).
 * F0: mounts root only.
 */

export class HudOverlay {
  /**
   * @param {HTMLElement} [root]
   */
  constructor(root = document.getElementById('hud-root')) {
    this.root = root;
    if (this.root) {
      this.root.dataset.luoHud = 'stub';
    }
  }

  /**
   * @param {object | null | undefined} hud
   */
  apply(hud) {
    if (!this.root || !hud) return;
    const n = (hud.screenTexts?.length ?? 0) + (hud.screenSprites?.length ?? 0);
    this.root.dataset.luoHudCount = String(n);
  }

  clear() {
    if (this.root) {
      delete this.root.dataset.luoHudCount;
    }
  }
}