import re, struct, ctypes, sys, os, shutil

def replace_in_json_values_exact(data: bytearray, start_off: int, end_off: int) -> int:
    chunk = bytes(data[start_off:end_off])
    pat = re.compile(rb'("horizon\.[^"]+"\s*:\s*")([^"]*)(")')
    count = 0

    str_replacements = [
        ("playhorizon.dev", "aae-launcher   "),
        ("horizon-prepare", "aae-prepare    "),
        ("horizon-server", "aae-server    "),
        ("horizon-mods", "mods        "),
        ("horizon-ctl", "aae-ctl    "),
        ("Horizon's", "AAE      "),
        ("Horizon'ın", "AAE       "),
        ("Horizon'un", "AAE       "),
        ("Horizon'da", "AAE'de    "),
        ("Horizon'a", "AAE'ye   "),
        ("Horizon'u", "AAE'yi   "),
        ("Horizon", "AAE    "),
    ]
    replacements = []
    for o, n in str_replacements:
        ob, nb = o.encode('utf-8'), n.encode('utf-8').rstrip(b' ')
        assert len(nb) <= len(ob), f'Replacement too long: {ob!r} -> {nb!r}'
        replacements.append((ob, nb + b' ' * (len(ob) - len(nb))))

    for m in pat.finditer(chunk):
        val = m.group(2)
        if b'Horizon' not in val and b'horizon-' not in val and b'playhorizon.dev' not in val:
            continue
        new_val = val
        for old, new in replacements:
            if old in new_val:
                new_val = new_val.replace(old, new)
        if new_val != val:
            compact = re.sub(rb'  +', b' ', new_val).strip()
            pad_len = len(val) - len(compact)
            if pad_len >= 0:
                new_val = compact + (b' ' * pad_len)
            assert len(new_val) == len(val)
            abs_start = start_off + m.start(2)
            data[abs_start:abs_start + len(val)] = new_val
            count += 1
    return count

def patch_exe_in_place(dst_path: str):
    data = bytearray(open(dst_path, 'rb').read())
    stats = []

    n1 = b'horizon.txtHorizonRust based minecraft client'
    r1 = b'horizon.txt  AAE  AAE Launcher Edition (Rust)'
    idx = data.find(n1)
    if idx != -1:
        data[idx:idx+len(n1)] = r1
        stats.append(f'Boot wordmark & tagline @ {hex(idx+11)}')

    orig_colors = struct.pack('<10I',
        0x545454, 0x999999, 0x5F6191, 0x80B252, 0x303572,
        0x21C600, 0xCCCCCC, 0xFFE0A0, 0xF26060, 0xFFFFFF
    )
    aae_colors = struct.pack('<10I',
        0x0E1326, 0x242B4D, 0x4C36A8, 0x6D28D9, 0x8B5CF6,
        0x0EA5E9, 0x38BDF8, 0x00E5FF, 0xF5C451, 0xF4F7FF
    )
    c_idx = data.find(orig_colors)
    if c_idx != -1:
        data[c_idx:c_idx+len(orig_colors)] = aae_colors
        stats.append(f'World-gen chunk animation AAE palette @ {hex(c_idx)}')

    a_old = b'Ludovic Marie and the Horizon contributors'
    a_new = b'Abdullah Asim Ersin (AAE / MIT Horizon)   '
    a_idx = data.find(a_old)
    if a_idx != -1:
        data[a_idx:a_idx+len(a_old)] = a_new
        stats.append(f'Mods screen author @ {hex(a_idx)}')

    lang_count = replace_in_json_values_exact(data, 0xa800000, min(len(data), 0xb050000))
    stats.append(f'In-game UI lang entries rebranded: {lang_count}')

    u16_old = 'horizon-official'.encode('utf-16le')
    u16_new = 'AAE Client 26.4 '.encode('utf-16le')
    pos, fw_cnt = 0, 0
    while True:
        f = data.find(u16_old, pos)
        if f == -1: break
        data[f:f+len(u16_old)] = u16_new
        fw_cnt += 1
        pos = f + len(u16_old)
    stats.append(f'Windows Firewall PE VersionInfo fields patched: {fw_cnt}')

    pe_off = struct.unpack_from('<I', data, 0x3C)[0]
    opt_off = pe_off + 24
    struct.pack_into('<H', data, opt_off + 68, 2)

    open(dst_path, 'wb').write(data)

    ih = ctypes.windll.imagehlp
    h1, h2 = ctypes.c_uint32(), ctypes.c_uint32()
    if ih.MapFileAndCheckSumW(dst_path, ctypes.byref(h1), ctypes.byref(h2)) == 0:
        struct.pack_into('<I', data, opt_off + 64, h2.value)
        open(dst_path, 'wb').write(data)
        stats.append(f'PE Checksum updated: {hex(h2.value)}')

    for s in stats:
        print('  [OK]', s)

if __name__ == '__main__':
    for dst in sys.argv[1:]:
        if os.path.exists(dst):
            patch_exe_in_place(dst)
