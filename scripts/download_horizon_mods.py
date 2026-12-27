import concurrent.futures
import json
import os
import subprocess
import urllib.request

MODS_DIR = os.path.expandvars(r"%APPDATA%\horizon\mods")
os.makedirs(MODS_DIR, exist_ok=True)
GH = r"C:\Program Files\GitHub CLI\gh.exe"


def fetch_latest_hmod_assets():
    """Fetch latest .hmod release asset per mod from horizon-rust/horizon-mods via gh CLI."""
    # Try official index first (fast single JSON with all 573 mods!)
    for idx_url in [
        "https://raw.githubusercontent.com/horizon-rust/horizon-mods/index/index.json",
        "https://playhorizon.dev/mods/index.json",
    ]:
        try:
            req = urllib.request.Request(idx_url, headers={"User-Agent": "AAE-Launcher/9.0"})
            with urllib.request.urlopen(req, timeout=15) as r:
                data = json.loads(r.read().decode("utf-8"))
                mods = data if isinstance(data, list) else data.get("mods", data.get("projects", []))
                if mods:
                    print(f"Loaded index from {idx_url}: {len(mods)} entries")
                    assets = {}
                    for m in mods:
                        mid = m.get("id") or m.get("slug") or ""
                        vers = m.get("versions") or []
                        url = None
                        fname = None
                        if vers and isinstance(vers, list):
                            latest = vers[0]
                            url = latest.get("url") or latest.get("download_url")
                            fname = latest.get("file")
                        if not url:
                            url = m.get("download_url") or m.get("url")
                        if url and (url.endswith(".hmod") or (fname and fname.endswith(".hmod"))):
                            out_name = fname or os.path.basename(url.split("?")[0])
                            assets[mid or out_name] = (out_name, url)
                    if assets:
                        return list(assets.values())
        except Exception as e:
            print(f"Index {idx_url} skipped: {e}")

    # Fallback: paginate GitHub Releases directly via authenticated gh CLI (no rate-limit!)
    print("Fetching published .hmod releases from github.com/horizon-rust/horizon-mods ...")
    assets = {}
    for page in range(1, 35):
        res = subprocess.run(
            [
                GH, "api",
                f"repos/horizon-rust/horizon-mods/releases?per_page=100&page={page}",
                "--jq",
                '[.[] | select(.prerelease == false) | {tag: .tag_name, assets: [.assets[] | select(.name | endswith(".hmod")) | {name: .name, url: .browser_download_url}]}]'
            ],
            capture_output=True, text=True
        )
        if res.returncode != 0 or not res.stdout.strip():
            break
        batch = json.loads(res.stdout)
        if not batch:
            break
        for rel in batch:
            for a in rel.get("assets", []):
                name = a["name"]
                if name not in assets:  # newest release first -> keeps latest version of every mod!
                    assets[name] = (name, a["url"])
        if len(batch) < 100:
            break
    print(f"Discovered {len(assets)} unique latest .hmod packages!")
    return list(assets.values())


def download_one(item):
    name, url = item
    dst = os.path.join(MODS_DIR, name)
    if os.path.exists(dst) and os.path.getsize(dst) > 512:
        return ("skip", name)
    try:
        req = urllib.request.Request(url, headers={"User-Agent": "AAE-Launcher/9.0"})
        with urllib.request.urlopen(req, timeout=30) as r:
            data = r.read()
        with open(dst, "wb") as f:
            f.write(data)
        return ("ok", name)
    except Exception as e:
        return ("err", f"{name}: {e}")


def main():
    items = fetch_latest_hmod_assets()
    print(f"Downloading {len(items)} .hmod mods into {MODS_DIR} (10 parallel threads)...")
    ok = skip = err = 0
    with concurrent.futures.ThreadPoolExecutor(max_workers=10) as ex:
        for i, (st, info) in enumerate(ex.map(download_one, items), 1):
            if st == "ok":
                ok += 1
            elif st == "skip":
                skip += 1
            else:
                err += 1
            if i % 50 == 0 or i == len(items):
                print(f"Progress: {i}/{len(items)} (new={ok}, existing={skip}, err={err})", flush=True)
    total_mb = sum(
        os.path.getsize(os.path.join(MODS_DIR, f))
        for f in os.listdir(MODS_DIR)
        if f.endswith(".hmod")
    ) / (1024 * 1024)
    print(f"DONE! Downloaded {ok} new + {skip} existing .hmod files ({total_mb:.1f} MB total, {err} errors) in {MODS_DIR}")


if __name__ == "__main__":
    main()
