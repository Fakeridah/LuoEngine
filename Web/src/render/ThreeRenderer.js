/**
 * SceneRenderPlan DTO → Three.js (T-F1/F5). Engine +Z forward → Three camera -Z.
 */

import * as THREE from '../../vendor/three.module.js';
import { litMaterialFromDto } from './MaterialMap.js';

function bufferGeometryFromProc(mesh) {
  const geom = new THREE.BufferGeometry();
  const pos = new Float32Array(mesh.positions);
  geom.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  if (mesh.normals?.length) {
    geom.setAttribute('normal', new THREE.BufferAttribute(new Float32Array(mesh.normals), 3));
  } else geom.computeVertexNormals();
  if (mesh.uvs?.length) {
    geom.setAttribute('uv', new THREE.BufferAttribute(new Float32Array(mesh.uvs), 2));
  }
  if (mesh.indices?.length) {
    geom.setIndex(mesh.indices);
  }
  return geom;
}

function matrixFromDto(m16) {
  const m = new THREE.Matrix4();
  if (m16?.length === 16) m.fromArray(m16);
  return m;
}

function applyEngineCameraToThree(camera, dto) {
  if (!dto) return;
  const [px, py, pz] = dto.position ?? [0, 1.6, 0];
  const [qx, qy, qz, qw] = dto.rotation ?? [0, 0, 0, 1];
  camera.position.set(px, py, pz);
  const qEngine = new THREE.Quaternion(qx, qy, qz, qw);
  const yawFix = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 1, 0), Math.PI);
  camera.quaternion.copy(qEngine).multiply(yawFix);
  camera.fov = dto.verticalFov ?? 74;
  camera.near = dto.near ?? 0.01;
  camera.far = dto.far ?? 1000;
  camera.updateProjectionMatrix();
}

export class ThreeRenderer {
  constructor(canvas) {
    this.canvas = canvas;
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true });
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    this.scene = new THREE.Scene();
    this.scene.background = new THREE.Color(0x111820);
    this.camera = new THREE.PerspectiveCamera(74, 1, 0.01, 1000);
    this.camera.position.set(0, 1.6, 4);

    this.scene.add(new THREE.HemisphereLight(0xb1c4ff, 0x303040, 0.35));
    const dir = new THREE.DirectionalLight(0xffffff, 0.85);
    dir.position.set(2, 5, 3);
    this.scene.add(dir);

    this._root = new THREE.Group();
    this.scene.add(this._root);
    this._meshCache = new Map();
    this._matCache = new Map();
    this._portalTarget = null;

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

  applyRenderPlan(plan) {
    if (!plan) return;
    while (this._root.children.length) this._root.remove(this._root.children[0]);
    const meshes = plan.meshes ?? {};
    const materials = plan.materials ?? {};
    const cam = plan.camera ?? plan.views?.find((v) => v.isMain)?.camera;
    applyEngineCameraToThree(this.camera, cam);

    for (const d of plan.drawables ?? []) {
      const meshKey = d.meshKey;
      let geom = this._meshCache.get(meshKey);
      if (!geom && meshes[meshKey]) {
        geom = bufferGeometryFromProc(meshes[meshKey]);
        this._meshCache.set(meshKey, geom);
      }
      if (!geom) continue;
      const matKey = d.materialKey ?? 'default';
      let mat = this._matCache.get(matKey);
      if (!mat) {
        mat = litMaterialFromDto(materials[matKey] ?? {});
        this._matCache.set(matKey, mat);
      }
      const mesh = new THREE.Mesh(geom, mat);
      mesh.matrixAutoUpdate = false;
      mesh.matrix.copy(matrixFromDto(d.worldMatrix));
      this._root.add(mesh);
    }

    const clip = plan.views?.find((v) => v.isMain)?.clipPlane;
    if (clip?.length === 4 && (clip[0] || clip[1] || clip[2])) {
      const plane = new THREE.Plane(new THREE.Vector3(clip[0], clip[1], clip[2]), clip[3]);
      this.renderer.clippingPlanes = [plane];
      this.renderer.localClippingEnabled = true;
    } else {
      this.renderer.clippingPlanes = [];
      this.renderer.localClippingEnabled = false;
    }
  }

  render() {
    this.renderer.render(this.scene, this.camera);
  }

  dispose() {
    window.removeEventListener('resize', this._onResize);
    this.renderer.dispose();
  }
}