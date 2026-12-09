import pathlib
import subprocess


def forbidden_path(name):
    path = pathlib.PurePosixPath(name)
    extensions = {".dll", ".exe", ".apk", ".aab", ".so", ".jar", ".jks", ".keystore", ".xnb", ".bank", ".zip", ".pdb", ".user", ".suo", ".pyc"}
    directories = {"bin", "obj", ".vs", "__pycache__", "referans_kodlar", "gamestate", "savebackups", "native", "artifacts"}
    return path.suffix.lower() in extensions or any(part.lower() in directories for part in path.parts)


def main():
    root = pathlib.Path(__file__).resolve().parents[1]
    paths = subprocess.check_output(["git", "ls-files", "-z"], cwd=root).decode().split("\0")
    failures = [name for name in paths if name and forbidden_path(name)]
    if failures:
        raise SystemExit("Forbidden files are tracked: " + ", ".join(failures))
    print("Source boundary passed.")


if __name__ == "__main__":
    main()
