/**
 * Keyboard/mouse → InputState (T-F2). F0: stub only; does not drive simulation.
 */

/** @param {ReturnType<import('./host.js').createMockHost>} _host */
export function createInputCollector(_host) {
  return {
    /** Call once per fixed tick boundary (F3). */
    sampleForTick() {
      return {
        move: { x: 0, y: 0 },
        look: { x: 0, y: 0 },
        jumpPressed: false,
        jumpHeld: false,
        crouch: false,
        sprint: false,
      };
    },
    bind(_canvas) {},
    unbind() {},
  };
}