"""Install the pinned Graphify distribution and run only local commands."""

import os
from pathlib import Path
import subprocess
import sys
import tempfile
import venv

from graph_workspace import GraphError, PACKAGE, VERSION, VENV, safe_path


def local_env(home):
    """Do not propagate model keys or user provider configuration to Graphify."""
    env = {key: os.environ[key] for key in ("PATH", "SystemRoot", "WINDIR", "COMSPEC", "PATHEXT", "LANG") if key in os.environ}
    env.update({key: str(home) for key in ("HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "TMP", "TEMP", "TMPDIR")})
    env.update(PYTHONUTF8="1", PYTHONNOUSERSITE="1", GRAPHIFY_QUERY_LOG_DISABLE="1")
    return env


def executable(root, name):
    directory = safe_path(root, Path(VENV))
    return directory / ("Scripts" if os.name == "nt" else "bin") / (name + (".exe" if os.name == "nt" else ""))


def installed(root):
    python = executable(root, "python")
    if not python.is_file():
        return False
    try:
        with tempfile.TemporaryDirectory(prefix="lce-graphify-home-") as home:
            result = subprocess.run([str(python), "-I", "-c", "import importlib.metadata as m; print(m.version('graphifyy'))"],
                                    env=local_env(home), capture_output=True, text=True, check=True, timeout=30)
        return result.stdout.strip() == VERSION and executable(root, "graphify").is_file()
    except (OSError, subprocess.SubprocessError):
        return False


def install(root):
    if installed(root):
        print(f"Graphify {VERSION} уже установлен.")
        return
    if not (sys.version_info >= (3, 11, 5) and sys.version_info < (3, 15)):
        raise GraphError("Требуется Python 3.11.5–3.14.")
    directory = safe_path(root, Path(VENV))
    if not executable(root, "python").is_file():
        venv.EnvBuilder(with_pip=True).create(directory)
    subprocess.run([str(executable(root, "python")), "-m", "pip", "install", "--disable-pip-version-check", "-r", str(PACKAGE)],
                   cwd=root, check=True, timeout=600)
    if not installed(root):
        raise GraphError("Не удалось подтвердить закреплённую версию Graphify.")
    print(f"Graphify {VERSION} установлен локально.")


def graphify(root, args, cwd, home, capture=False):
    return subprocess.run([str(executable(root, "graphify")), *args], cwd=cwd,
                          env=local_env(home), timeout=300, capture_output=capture,
                          encoding="utf-8" if capture else None, errors="replace" if capture else None)


def require_installed(root):
    if not installed(root):
        raise GraphError("Graphify отсутствует или версия не совпадает. Запусти lce_graph.py install.")
