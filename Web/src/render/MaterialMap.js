/**
 * Maps engine LitMaterial / material ids → Three.js materials (T-F1).
 */

import * as THREE from '../../vendor/three.module.js';

/**
 * @param {object | null | undefined} lit
 * @returns {import('three').MeshStandardMaterialParameters}
 */
export function litMaterialToStandardParams(lit) {
  if (!lit) {
    return { color: 0x888888, metalness: 0, roughness: 0.6 };
  }
  const base = lit.baseColor ?? lit.color ?? [0.53, 0.53, 0.53, 1];
  const r = base[0] ?? 0.5;
  const g = base[1] ?? 0.5;
  const b = base[2] ?? 0.5;
  const metallic = lit.metallic ?? 0;
  const smoothness = lit.smoothness ?? 0.4;
  return {
    color: { r, g, b },
    metalness: metallic,
    roughness: 1 - smoothness,
  };
}

/** @param {object} dto LitMaterialDto */
export function litMaterialFromDto(dto) {
  const p = litMaterialToStandardParams(dto);
  return new THREE.MeshStandardMaterial({
    color: new THREE.Color(p.color.r, p.color.g, p.color.b),
    metalness: p.metalness,
    roughness: p.roughness,
    side: dto.doubleSided ? THREE.DoubleSide : THREE.FrontSide,
  });
}

/**
 * @param {import('three').MeshStandardMaterial} _material
 * @param {object} _lit
 */
export function applyLitMaterial(_material, _lit) {
  // Texture paths wired when W4 assets are present
}