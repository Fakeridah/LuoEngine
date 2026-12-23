/**
 * Web audio facade (T-W2 injects real IAudioSystem via WASM).
 * F0: no-op / mute.
 */

export const silentAudio = {
  play(_id, _opts) {},
  stop(_id) {},
  setMasterVolume(_v) {},
};