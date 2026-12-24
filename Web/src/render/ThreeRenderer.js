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

function applyClipPlane(renderer, clip) {
  if (clip?.length === 4 && (clip[0] || clip[1] || clip[2])) {
    const plane = new THREE.Plane(new THREE.Vector3(clip[0], clip[1], clip[2]), clip[3]);
    renderer.clippingPlanes = [plane];
    renderer.localClippingEnabled = true;
  } else {
    renderer.clippingPlanes = [];
    renderer.localClippingEnabled = false;
  }
}

function applyObliqueNearPlane(camera, clip) {
  if (!clip || clip.length !== 4 || !(clip[0] || clip[1] || clip[2])) return;
  camera.updateMatrixWorld(true);
  camera.matrixWorldInverse.copy(camera.matrixWorld).invert();
  const planeWorld = new THREE.Plane(new THREE.Vector3(clip[0], clip[1], clip[2]), clip[3]);
  const planeCamera = planeWorld.clone().applyMatrix4(camera.matrixWorldInverse);
  const clipPlane = new THREE.Vector4(planeCamera.normal.x, planeCamera.normal.y, planeCamera.normal.z, planeCamera.constant);
  const q = new THREE.Vector4(
    (Math.sign(clipPlane.x) + camera.projectionMatrix.elements[8]) / camera.projectionMatrix.elements[0],
    (Math.sign(clipPlane.y) + camera.projectionMatrix.elements[9]) / camera.projectionMatrix.elements[5],
    -1,
    (1 + camera.projectionMatrix.elements[10]) / camera.projectionMatrix.elements[14],
  );
  const denom = clipPlane.dot(q);
  if (Math.abs(denom) < 1e-8) return;
  const c = clipPlane.clone().multiplyScalar(2 / denom);
  camera.projectionMatrix.elements[2] = c.x;
  camera.projectionMatrix.elements[6] = c.y;
  camera.projectionMatrix.elements[10] = c.z;
  camera.projectionMatrix.elements[14] = c.w;
  camera.projectionMatrixInverse.copy(camera.projectionMatrix).invert();
}

function portalFringeMaterial(noise, white) {
  return new THREE.ShaderMaterial({
    uniforms: {
      noiseMap: { value: noise },
      fringeTime: { value: 0 },
      fringeScale: { value: 1 },
      alphaCutoff: { value: 0.01 },
      intensity: { value: white ? 6.31 : 0 },
      blackAlphaPower: { value: 1.6 },
    },
    vertexShader: `
      varying vec2 vUv;
      void main() {
        vUv = uv;
        gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
      }`,
    fragmentShader: `
      uniform sampler2D noiseMap;
      uniform float fringeTime;
      uniform float fringeScale;
      uniform float alphaCutoff;
      uniform float intensity;
      uniform float blackAlphaPower;
      varying vec2 vUv;
      float sampleNoise(vec2 p) { return texture2D(noiseMap, p * 0.05).x; }
      float fbm(vec2 p) {
        return sampleNoise(p) + 0.5 * sampleNoise(p * 2.0) + 0.25 * sampleNoise(p * 4.0) + 0.1 * sampleNoise(p * 8.0);
      }
      vec4 circleGlow(vec2 uv, float scale, float time) {
        uv -= 0.5;
        uv *= scale;
        vec2 st = vec2(atan(uv.y, uv.x), length(uv) + time * 0.1);
        st.x += st.y * 1.1;
        st.x = mod(st.x, 6.28318530718);
        float n = max(fbm(st) * 1.5 - 1.0, 0.1);
        float ring = max(1.0 - (1.0 - pow(length(uv) - 0.4, 2.0) * 150.0), 0.0);
        float edge = n / ring;
        edge *= smoothstep(0.48, 0.4, length(uv));
        float3 rez = vec3(1.0, 0.5, 0.25) * edge;
        return vec4(rez, 1.0);
      }
      void main() {
        vec4 cg = circleGlow(vec2(vUv.x, 1.0 - vUv.y), fringeScale, fringeTime);
        float alpha;
        vec3 rgb;
        if (intensity > 1e-4) {
          float p2 = pow(cg.x, 2.0);
          alpha = p2;
          rgb = vec3(min(p2, intensity));
        } else {
          alpha = pow(cg.x, blackAlphaPower);
          rgb = vec3(0.0);
        }
        if (alpha < alphaCutoff) discard;
        gl_FragColor = vec4(rgb, alpha);
      }`,
    transparent: true,
    depthWrite: false,
    side: THREE.DoubleSide,
    blending: THREE.NormalBlending,
  });
}

function screenPortalMaterial(texture, size) {
  const material = new THREE.MeshBasicMaterial({ map: texture, side: THREE.DoubleSide, depthWrite: true });
  material.onBeforeCompile = (shader) => {
    shader.uniforms.portalResolution = { value: size };
    shader.fragmentShader = shader.fragmentShader.replace(
      '#include <map_fragment>',
      `vec2 portalUv = gl_FragCoord.xy / portalResolution;
       vec4 sampledDiffuseColor = texture2D(map, portalUv);
       diffuseColor *= sampledDiffuseColor;`,
    );
    shader.fragmentShader = 'uniform vec2 portalResolution;\n' + shader.fragmentShader;
  };
  return material;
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
    this._targets = new Map();
    this._views = [];
    this._plan = null;
    this._textures = new Map();
    this._texLoader = new THREE.TextureLoader();
    this._fringeTime = 0;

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

  _target(name, width, height) {
    let target = this._targets.get(name);
    if (!target || target.width !== width || target.height !== height) {
      target?.dispose();
      target = new THREE.WebGLRenderTarget(width, height, { depthBuffer: true });
      target.texture.colorSpace = THREE.SRGBColorSpace;
      this._targets.set(name, target);
    }
    return target;
  }

  _texture(path) {
    if (!path) return null;
    let tex = this._textures.get(path);
    if (tex) return tex;
    const url = path.startsWith('http') || path.startsWith('./') || path.startsWith('/')
      ? path
      : './Games/LUO/' + path.replace(/\\/g, '/');
    tex = this._texLoader.load(url);
    tex.flipY = false;
    tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
    this._textures.set(path, tex);
    return tex;
  }

  _fillRoot(drawables, meshes, materials, targetTextures) {
    while (this._root.children.length) this._root.remove(this._root.children[0]);
    const size = new THREE.Vector2(this.canvas.width || 1, this.canvas.height || 1);
    for (const d of drawables ?? []) {
      const meshKey = d.meshKey;
      let geom = this._meshCache.get(meshKey);
      if (!geom && meshes[meshKey]) {
        geom = bufferGeometryFromProc(meshes[meshKey]);
        this._meshCache.set(meshKey, geom);
      }
      if (!geom) continue;
      const matKey = d.materialKey ?? 'default';
      const dto = materials[matKey] ?? {};
      let mat;
      if (dto.portalFringe) {
        const white = (dto.emission?.[0] ?? 0) > 1e-4;
        mat = portalFringeMaterial(this._texture(dto.baseTexture), white);
        mat.uniforms.fringeTime.value = this._fringeTime;
        mat.uniforms.alphaCutoff.value = dto.alphaCutoff ?? 0.01;
        mat.uniforms.intensity.value = white ? (dto.emission?.[0] ?? 6.31) : 0;
        mat.uniforms.blackAlphaPower.value = dto.metallic > 0 ? dto.metallic : 1.6;
        mat.uniforms.fringeScale.value = dto.smoothness ?? 1;
      } else if (dto.screenProjection && dto.baseTexture && targetTextures.get(dto.baseTexture)) {
        mat = screenPortalMaterial(targetTextures.get(dto.baseTexture), size);
      } else {
        mat = this._matCache.get(matKey);
        if (!mat) {
          mat = litMaterialFromDto(dto);
          this._matCache.set(matKey, mat);
        }
      }
      const mesh = new THREE.Mesh(geom, mat);
      mesh.matrixAutoUpdate = false;
      mesh.matrix.copy(matrixFromDto(d.worldMatrix));
      this._root.add(mesh);
    }
  }

  applyRenderPlan(plan) {
    if (!plan) return;
    this._plan = plan;
    const meshes = plan.meshes ?? {};
    const materials = plan.materials ?? {};
    const cam = plan.camera ?? plan.views?.find((v) => v.isMain)?.camera;
    applyEngineCameraToThree(this.camera, cam);
    this._views = plan.views ?? [];

    const targetTextures = new Map();
    for (const spec of plan.targets ?? []) {
      const rt = this._target(spec.name, spec.width, spec.height);
      targetTextures.set(spec.name, rt.texture);
    }

    for (const view of this._views) {
      if (view.isMain || view.enabled === false || !view.target) continue;
      const spec = (plan.targets ?? []).find((t) => t.name === view.target);
      if (!spec) continue;
      const rt = this._target(view.target, spec.width, spec.height);
      if (view.snapshotTarget) {
        const snap = this._target(view.snapshotTarget, spec.width, spec.height);
        this.renderer.setRenderTarget(snap);
        this.renderer.copyTextureToTexture?.(rt.texture, snap.texture);
        this.renderer.setRenderTarget(null);
      }
      const viewCam = new THREE.PerspectiveCamera(view.camera?.verticalFov ?? 74, spec.width / Math.max(spec.height, 1), view.camera?.near ?? 0.01, view.camera?.far ?? 1000);
      applyEngineCameraToThree(viewCam, view.camera);
      applyObliqueNearPlane(viewCam, view.clipPlane);
      this._fillRoot(view.drawables, meshes, materials, targetTextures);
      applyClipPlane(this.renderer, view.clipPlane);
      this.renderer.setRenderTarget(rt);
      this.renderer.render(this.scene, viewCam);
      this.renderer.setRenderTarget(null);
    }

    const main = this._views.find((v) => v.isMain) ?? { drawables: plan.drawables, clipPlane: plan.views?.find((v) => v.isMain)?.clipPlane };
    this._fillRoot(main.drawables ?? plan.drawables, meshes, materials, targetTextures);
    applyClipPlane(this.renderer, main.clipPlane);
  }

  render() {
    this._fringeTime += 1 / 128;
    this.renderer.setRenderTarget(null);
    this.renderer.render(this.scene, this.camera);
  }

  dispose() {
    window.removeEventListener('resize', this._onResize);
    for (const target of this._targets.values()) target.dispose();
    this.renderer.dispose();
  }
}
