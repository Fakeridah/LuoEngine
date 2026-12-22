"""Audit the r20 publication against the archived static material samples."""
import Audit

Audit.PACKAGE = Audit.ROOT / 'Out/release/LuoEngine-preview-20261221-r20'
Audit.PACKAGE_SHA = '1BC2D07A45F029E0DD4548AEC981C80AB2709477E09FE7414190375A1E10CD9E'

if __name__ == '__main__':
    raise SystemExit(Audit.main())
