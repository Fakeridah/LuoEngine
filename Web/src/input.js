/**
 * Input → InputState + Pointer Lock (T-F2).
 */

/** @param {{ injectInput: (o: object) => void }} host */
export function createInputCollector(host) {
  const keys = new Set();
  let lookDX = 0;
  let lookDY = 0;
  let jumpPressed = false;
  let jumpHeld = false;
  let crouch = false;
  let primaryFirePressed = false;
  let secondaryFirePressed = false;
  let primaryFireHeld = false;
  let secondaryFireHeld = false;
  let bound = false;

  const onKeyDown = (e) => {
    keys.add(e.code);
    if (e.code === 'Space') jumpPressed = true;
    if (e.code === 'ControlLeft' || e.code === 'ControlRight') crouch = true;
    if (e.code === 'Escape') host.injectInput({ menuCommand: 'pause' });
  };
  const onKeyUp = (e) => {
    keys.delete(e.code);
    if (e.code === 'ControlLeft' || e.code === 'ControlRight') crouch = false;
  };
  const onMouseMove = (e) => {
    if (document.pointerLockElement) {
      lookDX += e.movementX;
      lookDY += e.movementY;
    }
  };
  const onMouseDown = (e) => {
    if (e.button === 0) { primaryFirePressed = true; primaryFireHeld = true; }
    if (e.button === 2) { secondaryFirePressed = true; secondaryFireHeld = true; }
  };
  const onMouseUp = (e) => {
    if (e.button === 0) primaryFireHeld = false;
    if (e.button === 2) secondaryFireHeld = false;
  };
  const onContextMenu = (e) => e.preventDefault();
  const onBlur = () => keys.clear();

  return {
    bind(canvas) {
      if (bound) return;
      bound = true;
      window.addEventListener('keydown', onKeyDown);
      window.addEventListener('keyup', onKeyUp);
      window.addEventListener('mousemove', onMouseMove);
      window.addEventListener('mousedown', onMouseDown);
      window.addEventListener('mouseup', onMouseUp);
      window.addEventListener('contextmenu', onContextMenu);
      window.addEventListener('blur', onBlur);
      canvas.addEventListener('click', () => canvas.requestPointerLock?.());
    },
    unbind() {
      if (!bound) return;
      bound = false;
      window.removeEventListener('keydown', onKeyDown);
      window.removeEventListener('keyup', onKeyUp);
      window.removeEventListener('mousemove', onMouseMove);
      window.removeEventListener('mousedown', onMouseDown);
      window.removeEventListener('mouseup', onMouseUp);
      window.removeEventListener('contextmenu', onContextMenu);
      window.removeEventListener('blur', onBlur);
    },
    sampleForTick(mouseRadiansPerPixel = 0.00087) {
      const moveX = (keys.has('KeyD') || keys.has('ArrowRight') ? 1 : 0) - (keys.has('KeyA') || keys.has('ArrowLeft') ? 1 : 0);
      const moveY = (keys.has('KeyW') || keys.has('ArrowUp') ? 1 : 0) - (keys.has('KeyS') || keys.has('ArrowDown') ? 1 : 0);
      const look = { x: lookDX * mouseRadiansPerPixel, y: lookDY * mouseRadiansPerPixel };
      lookDX = lookDY = 0;
      jumpHeld = keys.has('Space');
      const out = {
        move: { x: moveX, y: moveY },
        look,
        jumpPressed,
        jumpHeld,
        crouch,
        sprint: keys.has('ShiftLeft') || keys.has('ShiftRight'),
        primaryFirePressed,
        secondaryFirePressed,
        primaryFireHeld,
        secondaryFireHeld,
        pressed: [
          ...(keys.has('Tab') ? ['Tab'] : []),
          ...(primaryFirePressed ? ['MouseLeft'] : []),
          ...(secondaryFirePressed ? ['MouseRight'] : []),
        ],
      };
      jumpPressed = false;
      primaryFirePressed = false;
      secondaryFirePressed = false;
      host.injectInput(out);
      return out;
    },
  };
}