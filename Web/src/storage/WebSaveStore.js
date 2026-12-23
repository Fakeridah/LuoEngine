/**
 * Browser persistence adapter for ISaveStore (T-F4).
 * F0: in-memory placeholder; no localStorage yet.
 */

export class WebSaveStore {
  constructor() {
    /** @type {Map<string, unknown>} */
    this._data = new Map();
  }

  /**
   * @template T
   * @param {string} key
   * @returns {T | null}
   */
  read(key) {
    return /** @type {T | null} */ (this._data.get(key) ?? null);
  }

  /**
   * @template T
   * @param {string} key
   * @param {T} value
   */
  write(key, value) {
    this._data.set(key, value);
  }

  clear() {
    this._data.clear();
  }
}