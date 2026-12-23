/**
 * Consumes SceneRenderPlan DTO and drives Three.js (T-F1).
 *
 * Coordinate convention (applied only here, not in C# SourcePlayer):
 *   Engine: +Y up, forward +Z (CameraState local +Z).
 *   Three.js camera looks down local -Z with +Y up.
 *   F1 will map engine quaternion/position → Three without changing gameplay axes.
 */

import * as THREE from '../../vendor/three.module.js';

export class ThreeRenderer {
  /**
   * @param {HTMLCanvasElement} canvas
   */
  constructor(canvas) {
    this.canvas = canvas;
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true });
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    this.scene = new THREE.Scene();
    this.scene.background = new THREE.Color(0x1a1a22);
    this.camera = new THREE.PerspectiveCamera(74, 1, 0.01, 1000);
    this.camera.position.set(0, 1.6, 4);
    // Placeholder: engine forward +Z → Three -Z (full mapping in F1).
    this.camera.lookAt(0, 1.6, 0);

    const hemi = new THREE.HemisphereLight(0xb1c4ff, 0x303040, 0.35);
    this.scene.add(hemi);
    const dir = new THREE.DirectionalLight(0xffffff, 0.85);
    dir.position.set(2, 5, 3);
    this.scene.add(dir);

    this._placeholder = new THREE.Mesh(
      new THREE.BoxGeometry(0.5, 0.5, 0.5),
      new THREE.MeshStandardMaterial({ color: 0x4488cc, wireframe: true }),
    );
    this.scene.add(this._placeholder);

    this._onResize = () => this.resize();
    window.addEventListener('resize', this._onResize);
    this.resize();
  }

  resize() {
    const w = this.canvas.clientWidth || window.innerWidth;
    const h = this.canvas.clientHeight || window.innerHeight;
    this.renderer.setSize(w, h, false);
    this.camera.aspect = w / Math.max(h, 1);
    this.camera.updateProjectionMatrix();
  }

  /**
   * @param {object | null} plan — SceneRenderPlan DTO (W4); F0 ignores mesh payloads.
   */
  applyRenderPlan(plan) {
    if (!plan) return;
    this._placeholder.visible = (plan.drawables?.length ?? 0) === 0;
  }

  render() {
    this.renderer.render(this.scene, this.camera);
  }

  dispose() {
    window.removeEventListener('resize', this._onResize);
    this.renderer.dispose();
  }
}