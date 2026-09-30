"""Packs a macOS build folder into a .tar.gz that keeps the executable permissions.

    python package.py <build folder> <output .tar.gz>

Files built on Windows carry no Unix permissions, and a zip made on Windows loses them, so macOS would refuse to run
the launcher, the server and the .command files. A tar archive stores each file's mode; Finder's Archive Utility
restores it when the file is double-clicked. Text files for macOS are written with Unix line endings.
"""

import pathlib
import sys
import tarfile

EXECUTABLE = {"AIWealthSimulator", "server/AIWealthSimulator", "Start AIWealthSimulator.command",
              "Setup AIWealthSimulator.command", "Stop AIWealthSimulator.command", "prepare-mac.sh"}
UNIX_TEXT = (".command", ".sh", ".txt")


def main() -> int:
    source, target = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    top = source.name

    def mode(info: tarfile.TarInfo) -> tarfile.TarInfo:
        relative = info.name[len(top) + 1:]
        info.uid = info.gid = 0
        info.uname = info.gname = ""
        if info.isdir():
            info.mode = 0o755
        else:
            info.mode = 0o755 if relative in EXECUTABLE or relative.endswith(".dylib") else 0o644
        return info

    for path in source.rglob("*"):
        if path.is_file() and path.suffix in UNIX_TEXT:
            path.write_bytes(path.read_bytes().replace(b"\r\n", b"\n"))

    with tarfile.open(target, "w:gz", compresslevel=9) as tar:
        tar.add(source, arcname=top, filter=mode)
    missing = [e for e in EXECUTABLE if not (source / e).exists()]
    if missing:
        print(f"missing from the package: {missing}")
        return 1
    print(f"{target}  ({target.stat().st_size / 1_000_000:.0f} MB)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
