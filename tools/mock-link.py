"""Drive tools/MockLink (a stand-in for Astra's Link socket) against a running Valheim.

Astra starts Link only for an integration installed from its signed catalogue, so a build loaded from
a folder gets presentation only. This script stands in for Astra's side: it writes a link file into the
game's profile, serves the protocol, and calls this integration's tools on a schedule you append to a
command file.

  python tools/mock-link.py --profile <the game's Astra profile> [--commands tools/mock-cmds.txt]
                            [--log tools/mock-link.log]

Then start Valheim from Astra (Play). The script copies its link file into <profile>/link/ as well,
because a launcher may clear the profile's own copy on Play; the foundation looks there first.

Commands (same words MockLink takes on its own console):
  call <tool> [key=value ...]      turn [human|talk|speaks]      grants all|none|tools|events
  end [reason]                     wait <seconds>                quit

Everything MockLink prints, and everything it receives from the game, goes to the log file.
"""

import argparse
import pathlib
import shutil
import subprocess
import sys
import threading
import time

ROOT = pathlib.Path(__file__).resolve().parent.parent


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--profile", required=True)
    ap.add_argument("--commands", default=str(ROOT / "tools" / "mock-cmds.txt"))
    ap.add_argument("--log", default=str(ROOT / "tools" / "mock-link.log"))
    args = ap.parse_args()

    profile = pathlib.Path(args.profile)
    link_file = profile / "astra-link.json"
    link_dir = profile / "link"
    cmds = pathlib.Path(args.commands)
    log = open(args.log, "w", encoding="utf-8", buffering=1)

    def say(text: str) -> None:
        stamp = time.strftime("%H:%M:%S")
        line = f"[{stamp}] {text}"
        print(line, flush=True)
        log.write(line + "\n")

    for stale in (link_file, link_dir / "astra-link.json"):
        if stale.exists():
            stale.unlink()

    proc = subprocess.Popen(
        ["dotnet", "run", "--project", str(ROOT / "tools" / "MockLink"), "--",
         "--profile", str(profile), "--force"],
        cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
        text=True, encoding="utf-8", errors="replace", bufsize=1,
    )

    stop_replant = threading.Event()
    connected = threading.Event()
    in_world = threading.Event()

    def pump() -> None:
        for line in proc.stdout:
            log.write(line.rstrip("\n") + "\n")
            if '"t":"hello"' in line:
                stop_replant.set()
                connected.set()
                log.write(f"[{time.strftime('%H:%M:%S')}] -- the game connected: stop replanting\n")
            if '"t":"world"' in line and '"alone":true' in line:
                if not in_world.is_set():
                    log.write(f"[{time.strftime('%H:%M:%S')}] -- the player is in a world they host alone\n")
                in_world.set()
            elif '"t":"world"' in line and '"alone":false' in line:
                in_world.clear()

    threading.Thread(target=pump, daemon=True).start()

    # MockLink writes the file before it listens; wait for it, then plant a copy the launcher keeps.
    for _ in range(100):
        if link_file.exists():
            break
        time.sleep(0.1)
    if not link_file.exists():
        say("! MockLink wrote no link file")
        proc.kill()
        return 1
    link_dir.mkdir(exist_ok=True)
    shutil.copyfile(link_file, link_dir / "astra-link.json")
    payload = link_file.read_text(encoding="utf-8")
    say(f"link file planted: {link_dir / 'astra-link.json'} (and {link_file})")

    def replant() -> None:
        """Astra's launcher clears a link file it did not write on Play; the game reads it once, at its
        first frame, so it has to be there at that moment: put it back until the game says hello."""
        for _ in range(1200):  # up to two minutes of starting up
            if stop_replant.is_set():
                return
            for path in (link_file, link_dir / "astra-link.json"):
                try:
                    if not path.exists():
                        path.write_text(payload, encoding="utf-8")
                except OSError:
                    pass
            time.sleep(0.3)

    threading.Thread(target=replant, daemon=True).start()

    say(f"watches {cmds} for commands; start Valheim from Astra (Play) now")
    seen = 0
    beat = time.time()
    try:
        while True:
            if time.time() - beat > 30:
                beat = time.time()
                say(f"-- alive; mock {'running' if proc.poll() is None else 'gone'}; "
                    f"{pathlib.Path(args.log).stat().st_size // 1024} KiB logged")
            if proc.poll() is not None:
                say("-- MockLink exited")
                break
            if not connected.is_set() or not in_world.is_set():
                time.sleep(0.5)  # nothing can be called before the game says hello, nor outside a world
                continue
            try:
                text = cmds.read_text(encoding="utf-8", errors="replace") if cmds.exists() else ""
                lines = text.splitlines()
            except OSError:
                lines = []
            while seen < len(lines):
                line = lines[seen].strip()
                seen += 1
                if not line or line.startswith("#"):
                    continue
                if line == "quit":
                    say("-- quitting")
                    proc.stdin.write("quit\n")
                    proc.stdin.flush()
                    time.sleep(1)
                    return 0
                if line.startswith("wait "):
                    seconds = float(line.split()[1])
                    say(f"-- waiting {seconds:g} s")
                    time.sleep(seconds)
                    continue
                say(f"-> {line}")
                try:
                    proc.stdin.write(line + "\n")
                    proc.stdin.flush()
                except OSError as error:
                    say("-- the mock stopped taking commands: " + repr(error))
                    seen = len(lines)
            time.sleep(0.5)
    except KeyboardInterrupt:
        say("-- interrupted")
    except Exception as error:
        import traceback
        say("-- driver failed: " + repr(error))
        log.write(traceback.format_exc())
    finally:
        try:
            proc.stdin.write("quit\n")
            proc.stdin.flush()
        except Exception:
            pass
        time.sleep(0.5)
        if proc.poll() is None:
            proc.kill()
        log.close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
