"""Fetch hash-pinned course dependencies at build time (not at runtime)."""
from base64 import b64decode
from hashlib import sha256, sha512
from io import BytesIO
from pathlib import Path, PurePosixPath
import sys
import tarfile
from tempfile import TemporaryDirectory
import urllib.request
from zipfile import ZipFile

NPM = "https://registry.npmjs.org/@antonz/python-wasi/-/python-wasi-3.12.0.tgz"
NPM_SHA512 = "HPAJPGMGRU2eBcXbOfyCnqiTUBrXNGJv0hkXaFXk6TQSRYEP2OVrdHE/JKbR2aTXe+A7uI1n42gVFOVHLGJolw=="
PYTHON = "https://raw.githubusercontent.com/python/cpython/v3.12.0/LICENSE"
PYTHON_SHA256 = "3b2f81fe21d181c499c59a256c8e1968455d6689d269aa85373bfb6af41da3bf"
WHEELS = {
    "windows-x64": (
        "https://files.pythonhosted.org/packages/8c/77/4ab35eab43a4c333c19b41c6150335444b95cb45069959e3ea73b3b6ad7b/wasmtime-51.0.0-py3-none-win_amd64.whl",
        "ee0f1c5da515e1b8caaeb755102421a610704777830771d06290fb1e37a9cc49",
    ),
    "linux-x64": (
        "https://files.pythonhosted.org/packages/37/86/b15ec450e98047a9a468f6c883ebe3fba259ea6ddd2503f20aa450c3e957/wasmtime-51.0.0-py3-none-manylinux1_x86_64.whl",
        "cb4a48bae3de3c0ca99a67e05debbe4bfe48bea7f25ac71ee42fb3fd681ef93c",
    ),
    "linux-arm64": (
        "https://files.pythonhosted.org/packages/71/a3/44a3ece3508bd475c20932bb5a7574126c9b68b1a2c41055c53f38b5c1e5/wasmtime-51.0.0-py3-none-manylinux2014_aarch64.whl",
        "4c1ea115c98b1b0fe6dca5f7feb72691ec570fd153a6f9402920233118cacadb",
    ),
}


def get(url, digest, expected):
    with urllib.request.urlopen(url, timeout=60) as response:
        payload = response.read(64 * 1024 * 1024 + 1)
    if len(payload) > 64 * 1024 * 1024 or digest(payload).digest() != expected:
        raise ValueError(f"Контрольная сумма не совпала: {url}")
    return payload


def main(destination, arch):
    wheel, hash_hex = WHEELS[arch]
    if destination.exists():
        raise FileExistsError(destination)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix="course-build-", dir=destination.parent) as temp:
        stage = Path(temp) / "runtime"
        stage.mkdir()
        python_tar = get(NPM, sha512, b64decode(NPM_SHA512))
        with tarfile.open(fileobj=BytesIO(python_tar), mode="r:gz") as archive:
            for name, file_name in (("package/dist/python.wasm", "python.wasm"), ("package/LICENSE", "LICENSE-VMWARE.txt")):
                stream = archive.extractfile(name)
                (stage / file_name).write_bytes(stream.read())
        (stage / "LICENSE-CPYTHON.txt").write_bytes(get(PYTHON, sha256, bytes.fromhex(PYTHON_SHA256)))
        wheel_bytes = get(wheel, sha256, bytes.fromhex(hash_hex))
        with ZipFile(BytesIO(wheel_bytes)) as archive:
            for name in archive.namelist():
                key = PurePosixPath(name)
                if key.is_absolute() or ".." in key.parts or "\\" in name:
                    raise ValueError(f"Неподдерживаемый путь в wheel: {name}")
                if name.endswith("/"):
                    continue
                if name == "wasmtime/py.typed":
                    # The empty PEP 561 marker is only for type checkers.
                    continue
                target = stage / "pywasmtime" / key
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(archive.read(name))
        (stage / "SOURCES.txt").write_text(
            "CPython 3.12.0 for WASI (VMware Labs WebAssembly Language Runtimes, "
            "python/3.12.0+20231211-040d5a6; NPM repackaged the original module):\n"
            f"{NPM}\n{PYTHON}\n\n"
            f"Wasmtime Python 51.0.0 ({arch}):\n{wheel}\n"
            "Wasmtime licensing information is in pywasmtime/*.dist-info/licenses.\n",
            encoding="utf-8",
        )
        stage.rename(destination)


if __name__ == "__main__":
    if len(sys.argv) not in {2, 3}:
        raise SystemExit("Использование: prepare_course_runtime.py НОВАЯ_ПАПКА [linux-x64|linux-arm64|windows-x64]")
    main(Path(sys.argv[1]).absolute(), sys.argv[2] if len(sys.argv) == 3 else "linux-x64")
