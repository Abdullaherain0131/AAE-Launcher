import hashlib, json, os, shutil, struct, subprocess, zipfile

csc = r'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
manifest = r'C:\Users\ERSIN\AppData\Local\Temp\aae_app.manifest'
launcher_dir = r'C:\Users\ERSIN\AppData\Local\Programs\HorizonOfflineLauncher'
ico = os.path.join(launcher_dir, 'AAE.ico')
logo = os.path.join(launcher_dir, 'AAE-Logo.png')
stub_exe = r'C:\Users\ERSIN\AppData\Local\Temp\AAESetupWizard_stub.exe'

cmd = [
    csc, '/nologo', '/optimize+', '/platform:anycpu', '/target:winexe',
    f'/win32icon:{ico}',
    f'/win32manifest:{manifest}',
    f'/resource:{ico},AAE.ico',
    f'/resource:{logo},AAE-Logo.png',
    '/r:System.Windows.Forms.dll',
    '/r:System.Drawing.dll',
    '/r:System.IO.Compression.dll',
    '/r:System.IO.Compression.FileSystem.dll',
    f'/out:{stub_exe}',
    r'C:\Users\ERSIN\AppData\Local\Temp\AAESetupWizard.cs'
]
res = subprocess.run(cmd, capture_output=True, text=True)
print('Compile WinForms stub v2 rc:', res.returncode)
if res.returncode != 0:
    print(res.stdout)
    print(res.stderr)
    raise SystemExit(1)

zip_path = r'C:\Users\ERSIN\AppData\Local\Temp\AAE_Payload_v51.zip'
out_setup = r'C:\Users\ERSIN\Desktop\AAE-Launcher-Setup.exe'
oyunlar_setup = r'C:\Users\ERSIN\Desktop\Oyunlar\AAE-Launcher-Setup.exe'
dl_setup = r'C:\Users\ERSIN\Downloads\AAE-Launcher-Setup.exe'

horizon_roaming = r'C:\Users\ERSIN\AppData\Roaming\horizon'
version_dir = r'C:\Users\ERSIN\AppData\Roaming\horizon-launcher\versions\nightly-2026-11-15-280c0ed'

portable_accounts = {"accounts": [], "selected": None, "offline": ["PROAAE"], "offline_selected": "PROAAE"}
portable_settings = {
    "selected": "nightly-2026-11-15-280c0ed",
    "game_architecture": "auto",
    "minecraft_dir": None,
    "server_dir": None,
    "appearance": "dark",
    "partner_seen_secs": 9999,
    "partner_hidden": True,
    "performance": True
}

print("Packing AAE Launcher v5.1.0 Complete Payload (NO Horizon Launcher)...")
file_count = 0
with zipfile.ZipFile(zip_path, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=3) as zf:
    for fn in ['AAE-Launcher.exe', 'AAE-Direct-Game.exe', 'aae-mouse-lock.exe', 'AAE-Uninstall.exe',
               'AAE.ico', 'AAE-Logo.png', 'LICENSE.txt']:
        fp = os.path.join(launcher_dir, fn)
        assert os.path.exists(fp), f"Missing launcher file: {fp}"
        zf.write(fp, f'launcher/{fn}')
        file_count += 1

    zf.writestr('launcher-data/accounts.json', json.dumps(portable_accounts, indent=2))
    zf.writestr('launcher-data/settings.json', json.dumps(portable_settings, indent=2))
    file_count += 2

    for fn in ['horizon-graphics.txt', 'horizon-extras.txt', 'options.txt', 'servers.dat']:
        fp = os.path.join(horizon_roaming, fn)
        if os.path.exists(fp):
            zf.write(fp, f'config/{fn}')
            file_count += 1
    for sub in ['skins', 'capes']:
        sdir = os.path.join(horizon_roaming, sub)
        if os.path.exists(sdir):
            for f in os.listdir(sdir):
                fp = os.path.join(sdir, f)
                if os.path.isfile(fp):
                    zf.write(fp, f'config/{sub}/{f}')
                    file_count += 1

    for fn in ['horizon-client.exe', 'horizon-prepare.exe', 'horizon-ctl.exe', 'dxcompiler.dll',
               '.installed', '.auto-installed', '.horizon-game-architecture.json', 'research-lock.json',
               'LICENSE', 'DXC-LICENSE-LLVM.txt', 'DXC-LICENSE-MS.txt', 'DXC-NOTICE.txt']:
        fp = os.path.join(version_dir, fn)
        if os.path.exists(fp):
            zf.write(fp, f'game/{fn}')
            file_count += 1

    local_dir = os.path.join(version_dir, '.local')
    for root, dirs, files in os.walk(local_dir):
        for f in files:
            fp = os.path.join(root, f)
            rel = os.path.relpath(fp, version_dir).replace('\\', '/')
            zf.write(fp, f'game/{rel}')
            file_count += 1

print(f"Packed {file_count} files ({os.path.getsize(zip_path)/(1024*1024):.1f} MB)")

sha = hashlib.sha256()
with open(zip_path, 'rb') as f:
    while True:
        b = f.read(1024 * 1024)
        if not b: break
        sha.update(b)
sha_digest = sha.digest()
zip_size = os.path.getsize(zip_path)
stub_size = os.path.getsize(stub_exe)

with open(out_setup, 'wb') as out_f:
    with open(stub_exe, 'rb') as s_f:
        shutil.copyfileobj(s_f, out_f, 1024 * 1024)
    with open(zip_path, 'rb') as z_f:
        shutil.copyfileobj(z_f, out_f, 1024 * 1024)
    out_f.write(sha_digest)
    out_f.write(struct.pack('<QQ', stub_size, zip_size))
    out_f.write(b'AAEZIP01')

shutil.copy2(out_setup, dl_setup)
if os.path.exists(os.path.dirname(oyunlar_setup)):
    shutil.copy2(out_setup, oyunlar_setup)

# Verify embedded SHA-256 + run quick --test-extract verification
test_dir = r'C:\Users\ERSIN\AppData\Local\Temp\AAE_Verify_v51'
if os.path.exists(test_dir):
    shutil.rmtree(r'\\?\\' + test_dir, ignore_errors=True)
t_res = subprocess.run([out_setup, '--test-extract', test_dir], capture_output=True, text=True)
print('End-to-end --test-extract rc:', t_res.returncode)
assert t_res.returncode == 0, "Setup --test-extract failed!"

# Clean up temp artifacts
shutil.rmtree(r'\\?\\' + test_dir, ignore_errors=True)
for tf in [zip_path, stub_exe]:
    if os.path.exists(tf): os.remove(tf)

print(f"ALL VERIFIED! Final AAE-Launcher-Setup.exe v5.1.0 ({os.path.getsize(out_setup)/(1024*1024):.1f} MB), SHA256={sha.hexdigest()}")
