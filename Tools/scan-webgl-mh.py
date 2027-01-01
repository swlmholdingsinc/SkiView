#!/usr/bin/env python3
"""Scan a WebGL build output and Addressables groups for MetaHuman head assets.
PASS only if no MH token and no listed GUID appears.
Compression is sniffed by magic bytes (gzip 1f 8b before brotli, any extension). UnityWebData1.0 containers
(.data) are unpacked: code-path name tokens are exempt ONLY inside Il2CppData/Metadata/global-metadata.dat
(reported as INFO). GUIDs, texture hashes and MetaHuman / Epic strings are 0-tolerance everywhere, metadata
included. data.unity3d, resources.resource, .wasm, .framework.js and Addressables stay 0-tolerance for all tokens. Box tool; the real proof is Diego's WebGL output.

OSPREY211 is MetaHuman data (Spencer ruling). Besides the OSPREY211 folder token, the scan fails on:
  - OSPREY asset names (T_OSPREY*, M_OSPREY*, SkiView_HeadMH_OSPREY*, SkiView_HeadHair_OSPREY*, OSPREY6d2n, OSPREYcrop),
  - OSPREY211 GUIDs (every .meta under each --meta-root, and the built-in OSPREY-GUIDS.txt next to this script,
    collected from the box copies of Resources/OSPREY211),
  - OSPREY211 texture hashes (built-in OSPREY-TEXHASHES.txt: md5 of source files and sha256 of decoded RGBA pixels;
    plus any image under --meta-root). Source-file bytes only survive if Unity kept them verbatim; the pixel hash
    catches an uncompressed copy. A recompressed / resized copy is caught by name or GUID, not by hash.
"""
import argparse, gzip, hashlib, os, struct, sys
try:
    import brotli
except ImportError:
    brotli = None

TOKENS = [b"MHHeads12", b"OSPREY211", b"MH_LINNET", b"MH_KESTREL", b"M_MHLook_",
          b"T_OSPREY", b"M_OSPREY", b"SkiView_HeadMH_OSPREY", b"SkiView_HeadHair_OSPREY", b"OSPREY6d2n", b"OSPREYcrop", b"OSPREY_MH211"]
HERE = os.path.dirname(os.path.abspath(__file__))
IMG_EXT = (".png", ".jpg", ".jpeg", ".tga", ".tif", ".tiff", ".exr", ".psd")

def load_builtin(name):
    out = []
    p = os.path.join(HERE, name)
    if os.path.isfile(p):
        for line in open(p, errors="ignore"):
            line = line.split("#", 1)[0].strip()
            if line:
                out.append(line)
    return out

def pixel_sha256(path):
    try:
        from PIL import Image
        im = Image.open(path).convert("RGBA")
        return hashlib.sha256(im.tobytes()).hexdigest()
    except Exception:
        return None

def load_texhashes(meta_roots):
    """[(kind, hex)] of OSPREY source-file md5 and decoded-pixel sha256."""
    hs = []
    for line in load_builtin("OSPREY-TEXHASHES.txt"):
        parts = line.split()
        if len(parts) >= 2:
            hs.append((parts[0], parts[1].lower()))
    for p in meta_roots:
        if not p or not os.path.isdir(p):
            continue
        for root, _, files in os.walk(p):
            for fn in files:
                if fn.lower().endswith(IMG_EXT):
                    fp = os.path.join(root, fn)
                    hs.append(("file-md5", hashlib.md5(open(fp, "rb").read()).hexdigest()))
                    px = pixel_sha256(fp)
                    if px:
                        hs.append(("pixel-sha256", px))
    seen = set(); out = []
    for h in hs:
        if h not in seen:
            seen.add(h); out.append(h)
    return out

def load_guids(paths):
    guids = []
    for p in paths:
        if not p or not os.path.isdir(p):
            continue
        for root, _, files in os.walk(p):
            for fn in files:
                if not fn.endswith(".meta"):
                    continue
                try:
                    txt = open(os.path.join(root, fn), "r", errors="ignore").read()
                except OSError:
                    continue
                for line in txt.splitlines():
                    if line.startswith("guid:"):
                        g = line.split(":", 1)[1].strip()
                        if len(g) == 32:
                            guids.append((g, os.path.join(root, fn)))
    return guids

def variants(path):
    """raw bytes plus decompressed bytes. Compression is detected by magic bytes, not by extension:
    gzip 1f 8b (Unity writes gzip-compressed .unityweb when the compression format is Gzip), brotli only for
    .br / .unityweb files that are NOT gzip. A compressed file that cannot be decoded is reported, never skipped."""
    try:
        data = open(path, "rb").read()
    except OSError:
        return []
    out = [("raw", data)]
    if data[:2] == b"\x1f\x8b":
        try:
            out.append(("gzip", gzip.decompress(data)))
        except Exception:
            out.append(("gzip-UNDECODED", b""))
        return out   # gzip: never try brotli on it
    if path.endswith(".br") or path.endswith(".unityweb"):
        dec = None
        if brotli is not None:
            try:
                dec = brotli.decompress(data)
            except Exception:
                dec = None
        if dec is None:
            import subprocess, shutil
            exe = shutil.which("brotli")
            if exe:
                try:
                    dec = subprocess.run([exe, "-d", "-c", path], capture_output=True, check=True).stdout
                except Exception:
                    dec = None
        if dec is not None:
            out.append(("brotli", dec))
        else:
            out.append(("brotli-UNDECODED", b""))
    return out

WEBDATA_SIG = b"UnityWebData1.0\0"
# The ONLY place where C# code-path name tokens (TOKENS) are exempt: IL2CPP string literals of the game code.
# Everything else stays 0-tolerance there: GUIDs, texture hashes, MetaHuman / Epic strings.
METADATA_ENTRY = "il2cppdata/metadata/global-metadata.dat"
import re
EPIC_RE = re.compile(rb"(?i:(?<![a-z])epic(?-i:(?![a-z])|(?=[A-Z])))")

def unpack_webdata(data):
    """Entries of a UnityWebData1.0 container as [(name, bytes)], or None if not a container / malformed."""
    if not data.startswith(WEBDATA_SIG) or len(data) < 20:
        return None
    try:
        head = struct.unpack_from("<I", data, 16)[0]
        if head < 20 or head > len(data):
            return None
        p = 20; ents = []
        while p < head:
            if p + 12 > head:
                return None
            o, sz, nl = struct.unpack_from("<III", data, p); p += 12
            if p + nl > head or o + sz > len(data) or o < head:
                return None
            name = data[p:p + nl].decode("utf-8", "replace").replace("\\", "/")
            p += nl
            ents.append((name, data[o:o + sz]))
        return ents if p == head else None
    except struct.error:
        return None

def norm_entry(name):
    return name.replace("\\", "/").lstrip("/").lower()

SIGS = [(b"\x89PNG\r\n\x1a\n", "png"), (b"\xff\xd8\xff", "jpg"), (b"DDS ", "dds")]

def embedded_image_hashes(data):
    """Hash images embedded verbatim (PNG / JPEG / TGA-by-hash / DDS) inside a blob: (kind, hex)."""
    out = []
    try:
        from PIL import Image
        import io
    except ImportError:
        Image = None
    for sig, kind in SIGS[:2]:
        i = data.find(sig)
        n = 0
        while i >= 0 and n < 2000:
            n += 1
            blob = None
            if kind == "png":
                e = data.find(b"IEND", i)
                if e > 0:
                    blob = data[i:e + 8]
            else:
                e = data.find(b"\xff\xd9", i + 3)
                if e > 0:
                    blob = data[i:e + 2]
            if blob:
                out.append(("file-md5", hashlib.md5(blob).hexdigest()))
                if Image is not None:
                    try:
                        out.append(("pixel-sha256", hashlib.sha256(Image.open(io.BytesIO(blob)).convert("RGBA").tobytes()).hexdigest()))
                    except Exception:
                        pass
            i = data.find(sig, i + 1)
    return out

def scan_bytes(data, guids, texhashes=()):
    hits = []
    low = data.lower()
    for t in TOKENS:
        if t.lower() in low:
            hits.append("%s:%s" % ("osprey-name" if b"OSPREY" in t and t != b"OSPREY211" else "token", t.decode()))
    for g, src in guids:
        gl = g.lower()
        if gl.encode() in low:
            hits.append("guid:%s from %s" % (g, src))
        else:
            try:   # Unity serializes a GUID as 16 bytes in .NET Guid byte order (first 3 groups little-endian)
                raw = bytes.fromhex(gl)
                le = raw[0:4][::-1] + raw[4:6][::-1] + raw[6:8][::-1] + raw[8:]
                if le in data:
                    hits.append("guid-bytes:%s from %s" % (g, src))
            except ValueError:
                pass
    if texhashes:
        whole = {("file-md5", hashlib.md5(data).hexdigest())}
        try:
            from PIL import Image
            import io
            whole.add(("pixel-sha256", hashlib.sha256(Image.open(io.BytesIO(data)).convert("RGBA").tobytes()).hexdigest()))
        except Exception:
            pass
        found = whole | set(embedded_image_hashes(data))
        for kind, h in texhashes:
            if (kind, h) in found:
                hits.append("osprey-texture-hash:%s:%s" % (kind, h))
            elif h.encode() in low:
                hits.append("osprey-texture-hash-text:%s:%s" % (kind, h))
    return hits

def strict_strings(data):
    """MetaHuman / Epic strings, 0-tolerance everywhere. MetaHuman: substring, case-insensitive.
    Epic: case-insensitive, but only when not directly preceded by a letter and followed by an upper-case letter,
    a non-letter, or the end (Epic, EpicGames, EPIC, Epic_Online...). Plain substring matching would hit ordinary
    IL2CPP literals such as 'm_WorldSpacePicker' and 'modepicking', which every Unity build carries."""
    out = []
    if b"metahuman" in data.lower():
        out.append("strict-string:MetaHuman")
    if EPIC_RE.search(data):
        out.append("strict-string:Epic")
    return out

def is_name_hit(h):
    return h.startswith("token:") or h.startswith("osprey-name:")

def scan_blob(data, guids, texhashes, metadata_exempt):
    """Hits in one blob. metadata_exempt: this blob is Il2CppData/Metadata/global-metadata.dat, so code-path
    name tokens are reported as INFO only; GUIDs, texture hashes and MetaHuman/Epic strings still fail."""
    hits = scan_bytes(data, guids, texhashes) + strict_strings(data)
    if not metadata_exempt:
        return hits, []
    return [h for h in hits if not is_name_hit(h)], [h for h in hits if is_name_hit(h)]

def scan_file(path, guids, texhashes=(), info=None, allow_metadata_exempt=True):
    hits = []
    if info is None:
        info = []
    file_is_metadata = allow_metadata_exempt and (norm_entry(path).endswith("/" + METADATA_ENTRY) or norm_entry(path) == METADATA_ENTRY)
    for kind, data in variants(path):
        if kind.endswith("-UNDECODED"):
            hits.append("undecoded:%s (cannot prove absence)" % kind.split("-")[0])
            continue
        tag = "" if kind == "raw" else kind
        ents = unpack_webdata(data)
        if data.startswith(WEBDATA_SIG) and ents is None:
            hits.append("undecoded:UnityWebData1.0 container malformed (cannot prove absence)")
        if ents is None:
            h, ex = scan_blob(data, guids, texhashes, file_is_metadata)
            hits += [x if not tag else "%s[%s]" % (x, tag) for x in h]
            info += ["%s %s" % (path, x if not tag else "%s[%s]" % (x, tag)) for x in ex]
            continue
        # container: scan the header (entry table) strictly, then each entry on its own
        head = struct.unpack_from("<I", data, 16)[0]
        h, _ = scan_blob(data[:head], guids, texhashes, False)
        hits += [x if not tag else "%s[%s]" % (x, tag) for x in h]
        for name, blob in ents:
            meta = allow_metadata_exempt and norm_entry(name) == METADATA_ENTRY
            h, ex = scan_blob(blob, guids, texhashes, meta)
            def lab(x):
                t = (tag + ":" if tag else "") + name
                return "%s[%s]" % (x, t)
            hits += [lab(x) for x in h]
            info += ["%s %s" % (path, lab(x)) for x in ex]
    return hits

def guid_refs(path, guids):
    """Addressables group entries store m_GUID, so a GUID match here is an MH asset in a group."""
    hits = []
    try:
        low = open(path, "rb").read().lower()
    except OSError:
        return hits
    for g, src in guids:
        if (b"m_guid: " + g.encode()) in low or (b"guid: " + g.encode()) in low:
            hits.append("guid-ref:%s from %s" % (g, src))
    return hits

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--build", required=True, help="WebGL output dir (Build/*.data) or a file")
    ap.add_argument("--addressables", default="", help="AddressableAssetsData dir")
    ap.add_argument("--meta-root", action="append", default=[], help="folder of MH .meta files whose GUIDs must not appear")
    ap.add_argument("--report", default="")
    args = ap.parse_args()
    guids = load_guids(args.meta_root)
    known = set(g for g, _ in guids)
    for g in load_builtin("OSPREY-GUIDS.txt"):
        g0 = g.split()[0].lower()
        if len(g0) == 32 and g0 not in known:
            guids.append((g0, "OSPREY-GUIDS.txt")); known.add(g0)
    texhashes = load_texhashes(args.meta_root)
    files = []
    if os.path.isfile(args.build):
        files.append(args.build)
    elif os.path.isdir(args.build):
        for root, _, fns in os.walk(args.build):
            for fn in fns:
                files.append(os.path.join(root, fn))
    rows = []
    info = []
    fail = False
    for f in files:
        hits = scan_file(f, guids, texhashes, info)
        if hits:
            fail = True
            for h in hits:
                rows.append("HIT %s %s" % (f, h))
    if args.addressables and os.path.isdir(args.addressables):
        for root, _, fns in os.walk(args.addressables):
            for fn in fns:
                f = os.path.join(root, fn)
                hits = scan_file(f, guids, texhashes, allow_metadata_exempt=False)   # Addressables: no metadata exemption (strict)
                hits += guid_refs(f, guids)
                if hits:
                    fail = True
                    for h in hits:
                        rows.append("ADDRESSABLES %s %s" % (f, h))
    if len(files) == 0:
        fail = True
        rows.append("NO BUILD OUTPUT: 0 files scanned under %s; a PASS needs a real build output" % args.build)
    verdict = "FAIL" if fail else "PASS"
    out = [verdict, "files_scanned=%d" % len(files), "guids_watched=%d" % len(guids), "osprey_texture_hashes_watched=%d" % len(texhashes)] + rows + ["INFO exempt code-path name in global-metadata.dat: " + r for r in info]
    text = "\n".join(out) + "\n"
    sys.stdout.write(text)
    if args.report:
        open(args.report, "w").write(text)
    return 1 if fail else 0

if __name__ == "__main__":
    sys.exit(main())
