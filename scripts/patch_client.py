import ctypes, os, struct, zlib

client_exe = r'C:\Users\ERSIN\AppData\Roaming\horizon-launcher\versions\nightly-2026-11-15-280c0ed\horizon-client.exe'
client_bak = client_exe + '.bak'
assert os.path.exists(client_bak), "Missing horizon-client.exe.bak"

with open(client_bak, 'rb') as f:
    cdata = bytearray(f.read())

# 1. PE Subsystem = 2 (Windows GUI, no terminal window)
e_lfanew = struct.unpack_from('<I', cdata, 0x3C)[0]
subsys_off = e_lfanew + 4 + 20 + 68
cdata[subsys_off:subsys_off+2] = (2).to_bytes(2, 'little')

# 2. Neutralize PowerShell calls (no PowerShell popup windows!)
for idx in [0x43dcc00, 0x4a754f2]:
    pos = cdata.find(b'powershell', idx - 64, idx + 64)
    assert pos != -1
    cdata[pos:pos+10] = b'__nopwrsh_'

# 3. Fix music.rs:266:41 Mineberry custom biome out-of-bounds crash
assert cdata[0xa73c33:0xa73c43] == bytes.fromhex('0f b7 c8 48 8b 53 20 48 39 ca 0f 86 92 00 00 00')
assert cdata[0xa73cd5:0xa73ce5] == bytes.fromhex('4c 8d 05 1c 12 9d 03 e8 62 a1 7a 03 0f 0b cc cc')
cdata[0xa73cd5:0xa73cd5+21] = bytes.fromhex('48 85 d2 74 07 31 c9 e9 62 ff ff ff 31 c0 31 d2 e9 6e ff ff ff')

# 4. Exact ChunkBatchReceived network optimization: chunks_per_tick 64.0f -> 8.0f
# Verified at 0xfb9b7e: mov dword [rbp+0x668], 0x42800000; mov rax, 0x8000000000000012 (tag 18 = ChunkBatchReceived); mov [rbp+0x660], rax
assert cdata[0xfb9b7e:0xfb9b99] == bytes.fromhex('c785680600000000804248b8120000000000008048898560060000')
cdata[0xfb9b84:0xfb9b88] = struct.pack('<f', 8.0)  # 0x41000000
print("Patched ChunkBatchReceived chunks_per_tick: 64.0f -> 8.0f at 0xfb9b84!")

# 5. Build spec-compliant 797-byte 64x64 AAE icon PNG (with valid tEXt padding before IEND)
def png_chunk(ctype, data):
    return struct.pack('>I', len(data)) + ctype + data + struct.pack('>I', zlib.crc32(ctype + data))

compact_path = r'C:\Users\ERSIN\AppData\Local\Temp\AAE_64_compact.png'
if os.path.exists(compact_path):
    compact = open(compact_path, 'rb').read()
    iend_pos = compact.rfind(b'\x00\x00\x00\x00IEND')
    assert iend_pos != -1
    prefix = compact[:iend_pos]
    iend = compact[iend_pos:]
    pad_needed = 797 - len(compact) - 12
    assert pad_needed >= 10, f"Unexpected pad_needed={pad_needed}"
    text_payload = b'AAE\x00' + (b' ' * (pad_needed - 4))
    exact_797_png = prefix + png_chunk(b'tEXt', text_payload) + iend
    assert len(exact_797_png) == 797, f"Expected 797, got {len(exact_797_png)}"
    for icon_off in [0x485b7bb, 0x49ead6a, 0x5823680]:
        assert cdata[icon_off:icon_off+8] == b'\x89PNG\r\n\x1a\n'
        cdata[icon_off:icon_off+797] = exact_797_png
    print("Injected AAE 64x64 logo into horizon-client.exe window/taskbar icons!")

# 6. Complete Horizon -> AAE Launcher Edition rebrand (ZERO "Horizon", ZERO "AAE Pro")
def pad_utf8(s, target_len):
    b = s.encode('utf-8')
    assert len(b) <= target_len, f"Too long: {s} ({len(b)} > {target_len})"
    return b + b' ' * (target_len - len(b))

# 6a. Win32 Window Title inlined String::from("Horizon") in .text!
# LLVM inlined 7-byte memcpy as: mov dword [rax+3], "izon" (c7 40 03 69 7a 6f 6e); mov dword [rax], "Hori" (c7 00 48 6f 72 69)
old_inline_title = b'\xc7\x40\x03izon\xc7\x00Hori'
new_inline_title = b'\xc7\x40\x03    \xc7\x00AAE '  # "AAE    " (displays cleanly as "AAE" in Win32 title bar)
inline_cnt = 0
pos = 0x400
while True:
    pos = cdata.find(old_inline_title, pos, 0x4350200)
    if pos == -1:
        break
    cdata[pos:pos+len(old_inline_title)] = new_inline_title
    inline_cnt += 1
    pos += len(old_inline_title)
assert inline_cnt == 5, f"Expected 5 inlined Horizon window titles, found {inline_cnt}"
print(f"Patched all {inline_cnt} inlined Win32 window title String::from('Horizon') -> 'AAE    '!")

# 6b. Startup Splash Screen (both GDI boot_paint.rs AND wgpu/Vulkan main renderer splash)
# Exact centered "AAE" (len 3) + "   AAE Launcher Edition    " (27 bytes)
splash_sub = b'   AAE Launcher Edition    '
assert len(splash_sub) == len(b'Rust based minecraft client') == 27

# GDI boot_paint.rs string data + exact end pointer (-4 bytes for "AAE" len 3)
assert cdata[0x4a7661e:0x4a76625] == b'Horizon'
cdata[0x4a7661e:0x4a76625] = b'AAE    '
assert cdata[0x3356a43:0x3356a4a] == bytes.fromhex('488d05dbfd7101')
cdata[0x3356a43:0x3356a4a] = bytes.fromhex('488d05d7fd7101')  # end_ptr = 0x4a7661e + 3
assert cdata[0x4a7662f:0x4a7662f+27] == b'Rust based minecraft client'
cdata[0x4a7662f:0x4a7662f+27] = splash_sub

# wgpu/Vulkan main renderer splash string data + exact len (7 -> 3 for centered "AAE")
assert cdata[0x492408b:0x4924092] == b'Horizon'
cdata[0x492408b:0x4924092] = b'AAE    '
assert cdata[0x2178b75:0x2178b7e] == bytes.fromhex('48c744242007000000')
cdata[0x2178b75:0x2178b7e] = bytes.fromhex('48c744242003000000')  # measure len = 3
assert cdata[0x2178bc5:0x2178bce] == bytes.fromhex('48c744244007000000')
cdata[0x2178bc5:0x2178bce] = bytes.fromhex('48c744244003000000')  # draw len = 3
assert cdata[0x49270c8:0x49270c8+27] == b'Rust based minecraft client'
cdata[0x49270c8:0x49270c8+27] = splash_sub
print("Patched both GDI boot_paint and wgpu/Vulkan startup splash screens to centered 'AAE' / 'AAE Launcher Edition'!")

# 6c. .rsrc VersionInfo UTF-16LE FileDescription & ProductName ("horizon-client" -> "AAE Launcher  ")
old_u16 = 'horizon-client'.encode('utf-16le')
new_u16 = 'AAE Launcher  '.encode('utf-16le')
assert len(old_u16) == len(new_u16)
u16_cnt = 0
pos = 0x5822c00
while True:
    pos = cdata.find(old_u16, pos)
    if pos == -1:
        break
    cdata[pos:pos+len(old_u16)] = new_u16
    u16_cnt += 1
    pos += len(old_u16)
print(f"Patched {u16_cnt} UTF-16LE VersionInfo resource strings to 'AAE Launcher'!")

# 6d. Exact Window Titles at 0x446ed8c..0x446eee6 & build label at 0x4a11433
assert cdata[0x446ed8c:0x446ed9b] == b'Horizon\x08Horizon'
cdata[0x446ed8c:0x446ed9b] = b'AAE    \x08AAE    '
assert cdata[0x446eed6:0x446eeed] == b'Horizon\xc0\x04 \xc2\xb7 \xc0\x00\x07Horizon'
cdata[0x446eed6:0x446eeed] = b'AAE    \xc0\x04 \xc2\xb7 \xc0\x00\x07AAE    '
assert cdata[0x4a11433:0x4a11446] == b'Nightly \xc0\x00\x08Nightly '
cdata[0x4a11433:0x4a11446] = b'AAE 5.1 \xc0\x00\x08AAE 5.1 '

client_replacements = [
    (b'Horizon \xc0\x07 (Rust)', b'AAE     \xc0\x07 (Rust)'),
    (b'Horizon GPU', b'AAE GPU    '),
    (b'---- Horizon Crash Report ----', b'---- AAE Client Crash Report -'),
    (b'Horizon Nightly', b'AAE Client 5.1 '),
    (b'Horizon \xe2\x80\x94 Minecraft Java Edition', b'AAE     \xe2\x80\x94 Minecraft Java Edition'),
    (b'Horizon (play with friends)', b'AAE     (play with friends)'),
    (b'Horizon crashed: ', b'AAE     crashed: '),
    (b'Horizon: crash report', b'AAE    : crash report'),
    (b'Horizon renderer:', b'AAE     renderer:'),
    (b'Horizon: ', b'AAE    : '),
    ('"Horizon Ekstraları"'.encode('utf-8'), pad_utf8('"AAE Ekstraları"', len('"Horizon Ekstraları"'.encode('utf-8')))),
    ('"Horizon Ayarları"'.encode('utf-8'), pad_utf8('"AAE Ayarları"', len('"Horizon Ayarları"'.encode('utf-8')))),
    ('"Horizon Ayarları..."'.encode('utf-8'), pad_utf8('"AAE Ayarları..."', len('"Horizon Ayarları..."'.encode('utf-8')))),
    ('"Horizon Grafikleri..."'.encode('utf-8'), pad_utf8('"AAE Grafikleri..."', len('"Horizon Grafikleri..."'.encode('utf-8')))),
    ('"Horizon\'a özel'.encode('utf-8'), pad_utf8('"AAE\'ye özel', len('"Horizon\'a özel'.encode('utf-8')))),
    ("Horizon'da mevcut değil".encode('utf-8'), pad_utf8("AAE'de mevcut değil", len("Horizon'da mevcut değil".encode('utf-8')))),
    ("Horizon modları".encode('utf-8'), pad_utf8("AAE modları", len("Horizon modları".encode('utf-8')))),
    ("Bir Horizon gölgelendirici paketi.".encode('utf-8'), pad_utf8("Bir AAE gölgelendirici paketi.", len("Bir Horizon gölgelendirici paketi.".encode('utf-8')))),
    ('"horizon.options.keyboard.horizon": "Horizon"'.encode('utf-8'), '"horizon.options.keyboard.horizon": "AAE    "'.encode('utf-8')),
    (b'"Horizon Extras"', b'"AAE Extras    "'),
    (b'"Horizon Settings"', b'"AAE Settings    "'),
    (b'"Horizon Settings..."', b'"AAE Settings...    "'),
    (b'"Horizon Graphics..."', b'"AAE Graphics...    "'),
    (b'available in Horizon.', b'available in AAE.    '),
    (b'A Horizon shader pack.', b'An AAE shader pack.   '),
    (b'Horizon mods', b'AAE mods    '),
    (b'Not affiliated with Mojang or Microsoft', b'AAE Client - Abdullah Asim Ersin (2026)'),
]

for addr in [0x2360f13, 0x2b9efdb, 0x2c54af7]:
    pos = cdata.find(b'Horizon ', addr - 16, addr + 32)
    if pos != -1:
        cdata[pos:pos+8] = b'AAE     '

patch_cnt = 0
for old, new in client_replacements:
    assert len(old) == len(new), f"Len mismatch: {old} ({len(old)}) vs {new} ({len(new)})"
    idx = 0
    while True:
        idx = cdata.find(old, idx)
        if idx == -1: break
        cdata[idx:idx+len(old)] = new
        patch_cnt += 1
        idx += len(old)

with open(client_exe, 'wb') as f:
    f.write(cdata)

# Recalculate valid PE CheckSum
imagehlp = ctypes.windll.imagehlp
hs, cs = ctypes.c_ulong(0), ctypes.c_ulong(0)
if imagehlp.MapFileAndCheckSumW(ctypes.c_wchar_p(client_exe), ctypes.byref(hs), ctypes.byref(cs)) == 0:
    with open(client_exe, 'r+b') as f:
        f.seek(e_lfanew + 24 + 64)
        f.write(struct.pack('<I', cs.value))
print(f"Patched horizon-client.exe ({patch_cnt} text + {inline_cnt} Win32 titles + splash + ChunkBatchReceived 8.0f + PE CheckSum {hex(cs.value)})!")

# 7. Clean Horizon server files & servers.dat (remove Horizon Official)
horizon_dir = r'C:\Users\ERSIN\AppData\Roaming\horizon'
for fn in ['horizon_official_server.txt', 'horizon_partner_servers.txt']:
    p = os.path.join(horizon_dir, fn)
    with open(p, 'w', encoding='utf-8') as f:
        f.write('')

def nbt_string(name, value):
    b = bytearray([8])
    nb = name.encode('utf-8'); vb = value.encode('utf-8')
    b.extend(struct.pack('>H', len(nb))); b.extend(nb)
    b.extend(struct.pack('>H', len(vb))); b.extend(vb)
    return bytes(b)

servers = [
    {'name': '§b§lMineberry §7[PvP & BedWars]', 'ip': 'mc.mineberry.org'},
    {'name': '§e§lPikaNetwork §7[BedWars & SkyWars]', 'ip': 'play.pika-network.net'},
    {'name': '§6§lJartexNetwork §7[PvP & Practice]', 'ip': 'play.jartexnetwork.com'},
    {'name': '§a§lBlockDrop §7[Offline PvP]', 'ip': 'mc.blockdrop.org'},
    {'name': '§d§lHeraMC §7[BedWars & PvP]', 'ip': 'play.heramc.net'},
]
out = bytearray([10, 0, 0, 9, 0, 7]) + b'servers' + bytes([10]) + struct.pack('>I', len(servers))
for s in servers:
    out.extend(nbt_string('name', s['name']))
    out.extend(nbt_string('ip', s['ip']))
    out.append(0)
out.append(0)
with open(os.path.join(horizon_dir, 'servers.dat'), 'wb') as f:
    f.write(out)
print("Updated servers.dat.")
