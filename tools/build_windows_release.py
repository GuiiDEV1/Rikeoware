#!/usr/bin/env python3
"""Publica o executável standalone Rikeoware.exe e gera o instalador Inno Setup."""

from __future__ import annotations

import os
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CSPROJ = ROOT / "src" / "Rikeoware" / "Rikeoware.csproj"
RELEASE_DIR = ROOT / "release" / "Rikeoware"
ISS_PATH = ROOT / "installer" / "Rikeoware.iss"
ISCC_CANDIDATES = [
    Path(os.environ.get("LOCALAPPDATA", "")) / "Programs" / "Inno Setup 6" / "ISCC.exe",
    Path(r"C:\Program Files (x86)\Inno Setup 6\ISCC.exe"),
    Path(r"C:\Program Files\Inno Setup 6\ISCC.exe"),
]


def find_iscc() -> Path | None:
    on_path = shutil.which("iscc")
    if on_path:
        return Path(on_path)
    for candidate in ISCC_CANDIDATES:
        if candidate.is_file():
            return candidate
    return None


def main() -> int:
    if RELEASE_DIR.exists():
        shutil.rmtree(RELEASE_DIR)
    RELEASE_DIR.mkdir(parents=True, exist_ok=True)

    publish_cmd = [
        "dotnet",
        "publish",
        str(CSPROJ),
        "-c",
        "Release",
        "-r",
        "win-x64",
        "--self-contained",
        "true",
        "-p:PublishSingleFile=true",
        "-p:IncludeAllContentForSelfExtract=true",
        "-o",
        str(RELEASE_DIR),
    ]
    print("[BUILD] Publicando executável standalone...")
    subprocess.run(publish_cmd, cwd=ROOT, check=True)

    built_exe = RELEASE_DIR / "Rikeoware.exe"
    exe_path = RELEASE_DIR / "Rikeoware.exe"
    if built_exe.is_file():
        built_exe.replace(exe_path)
    if not exe_path.is_file():
        print("[ERRO] Rikeoware.exe não foi gerado.", file=sys.stderr)
        return 1
    print(f"[OK] Executável gerado: {exe_path}")

    iscc = find_iscc()
    if iscc is None:
        print("[AVISO] ISCC.exe (Inno Setup 6) não encontrado; pulando instalador.", file=sys.stderr)
        return 0

    print(f"[INNO] Compilando instalador com {iscc}...")
    subprocess.run([str(iscc), str(ISS_PATH)], cwd=ROOT, check=True)
    print(f"[OK] Instalador gerado em: {ROOT / 'dist-installer'}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
