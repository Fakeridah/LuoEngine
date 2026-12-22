import importlib.util
import json
from pathlib import Path
import sys


def main():
    if len(sys.argv) != 2:
        raise SystemExit("Usage: RunRegistered.py <registration directory>")
    root = Path(__file__).resolve().parents[2]
    task = Path(sys.argv[1]).resolve()
    registration = json.loads((task / "registration.json").read_text(encoding="utf-8-sig"))
    scanner_path = Path(__file__).with_name("Scan.py")
    spec = importlib.util.spec_from_file_location("luo_portability_scan", scanner_path)
    scanner = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(scanner)
    if scanner.sha(scanner_path.read_bytes()) != registration["scannerSha256"]:
        raise ValueError("Scanner changed since registration")
    scanner.TASK = task
    scanner.PACKAGE = (root / registration["package"]).resolve()
    return scanner.main()


if __name__ == "__main__":
    sys.exit(main())
