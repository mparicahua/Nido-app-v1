#!/usr/bin/env python3
"""Descarga a una carpeta local los paquetes (packs) de un workload de .NET.

Por qué existe: `dotnet workload install` consulta el endpoint de metadatos
(`registration`) de nuget.org, que para algunos packs de Android responde 500
de forma persistente. La descarga directa desde `v3-flatcontainer` sí funciona,
así que bajamos los .nupkg desde ahí y luego instalamos con
`dotnet workload install <workload> --source <carpeta>`.

Uso: download-workload-packs.py <workload> <carpeta-destino> [rid]
"""

import json
import os
import re
import shutil
import subprocess
import sys
import time
import urllib.request
from pathlib import Path

FLAT_CONTAINER = "https://api.nuget.org/v3-flatcontainer"


def dotnet_root() -> Path:
    if os.environ.get("DOTNET_ROOT"):
        return Path(os.environ["DOTNET_ROOT"])
    return Path(shutil.which("dotnet")).resolve().parent


def sdk_band() -> str:
    version = subprocess.check_output(["dotnet", "--version"], text=True).strip()
    major, minor, patch = version.split("-")[0].split(".")
    return f"{major}.{minor}.{patch[0]}00"


def load_json(path: Path) -> dict:
    text = path.read_text(encoding="utf-8-sig")
    text = re.sub(r"^\s*//.*$", "", text, flags=re.M)  # los manifiestos admiten comentarios
    text = re.sub(r",(\s*[}\]])", r"\1", text)          # y comas finales
    return json.loads(text)


def version_key(name: str):
    return [int(p) if p.isdigit() else p for p in re.split(r"[.\-]", name)]


def newest_workload_set(band_root: Path) -> dict | None:
    """Versiones de manifiestos fijadas por el workload set instalado (SDK oficiales de .NET 9+)."""
    sets_root = band_root / "workloadsets"
    if not sets_root.is_dir():
        return None
    versions = [p for p in sets_root.iterdir() if p.is_dir()]
    if not versions:
        return None
    newest = max(versions, key=lambda p: version_key(p.name))
    mapping = {}
    for file in newest.glob("*.workloadset.json"):
        mapping.update({k.lower(): v for k, v in load_json(file).items()})
    return mapping


def manifest_files(band: str) -> list[Path]:
    manifests_root = dotnet_root() / "sdk-manifests"
    band_root = manifests_root / band
    workload_set = newest_workload_set(band_root) if band_root.is_dir() else None

    if workload_set:
        # Formato: "<id>": "<versión>/<banda>", p. ej. "36.1.135/10.0.100".
        files = []
        for manifest_id, value in workload_set.items():
            version, _, manifest_band = value.partition("/")
            path = manifests_root / (manifest_band or band) / manifest_id / version / "WorkloadManifest.json"
            if path.exists():
                files.append(path)
        return files

    if not band_root.is_dir():
        return []

    # SDK sin workload sets (p. ej. compilados por la distribución): el manifiesto más nuevo de cada carpeta.
    files = []
    for manifest_dir in sorted(p for p in band_root.iterdir() if p.is_dir() and p.name != "workloadsets"):
        candidates = list(manifest_dir.glob("*/WorkloadManifest.json")) or list(manifest_dir.glob("WorkloadManifest.json"))
        if candidates:
            files.append(max(candidates, key=lambda p: version_key(p.parent.name)))
    return files


def load_manifests(band: str) -> tuple[dict, dict]:
    files = manifest_files(band)
    if not files:
        # Los SDK oficiales no traen manifiestos: `workload update` instala el workload set
        # y sus manifiestos (no descarga packs, así que no toca el endpoint que falla).
        print("No hay manifiestos instalados; ejecutando `dotnet workload update`…", flush=True)
        subprocess.run(["dotnet", "workload", "update"], check=True)
        files = manifest_files(band)
    if not files:
        raise RuntimeError(f"No se encontraron manifiestos de workloads para la banda {band}.")

    workloads, packs = {}, {}
    for file in files:
        print(f"Manifiesto: {file}", flush=True)
        data = load_json(file)
        workloads.update(data.get("workloads", {}))
        packs.update(data.get("packs", {}))
    return workloads, packs


def resolve_packs(workload: str, workloads: dict, seen: set | None = None) -> set:
    seen = seen if seen is not None else set()
    if workload in seen:
        return set()
    seen.add(workload)
    definition = workloads[workload]
    result = set(definition.get("packs", []))
    for parent in definition.get("extends", []):
        result |= resolve_packs(parent, workloads, seen)
    return result


def download(url: str, target: Path) -> None:
    for attempt in range(1, 6):
        try:
            with urllib.request.urlopen(url, timeout=300) as response, open(target, "wb") as out:
                shutil.copyfileobj(response, out)
            return
        except Exception as error:  # noqa: BLE001 - reintentamos cualquier fallo de red
            print(f"  intento {attempt} falló: {error}", flush=True)
            time.sleep(attempt * 5)
    raise RuntimeError(f"No se pudo descargar {url}")


def main() -> None:
    workload, destination = sys.argv[1], Path(sys.argv[2])
    rid = sys.argv[3] if len(sys.argv) > 3 else "linux-x64"
    destination.mkdir(parents=True, exist_ok=True)

    workloads, packs = load_manifests(sdk_band())
    for name in sorted(resolve_packs(workload, workloads)):
        info = packs[name]
        package_id = name
        alias = info.get("alias-to")
        if alias:
            package_id = alias.get(rid) or alias.get("any")
            if package_id is None:
                print(f"- {name}: no aplica a {rid}")
                continue
        version = info["version"]
        lower_id, lower_version = package_id.lower(), version.lower()
        target = destination / f"{lower_id}.{lower_version}.nupkg"
        if target.exists():
            continue
        print(f"- {package_id} {version}", flush=True)
        download(f"{FLAT_CONTAINER}/{lower_id}/{lower_version}/{lower_id}.{lower_version}.nupkg", target)


if __name__ == "__main__":
    main()
