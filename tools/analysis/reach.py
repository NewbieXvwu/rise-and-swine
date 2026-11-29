"""Asset + script reachability for a Unity project.

Roots: enabled build scenes, everything under any Resources/ folder, every
asset with an assetBundleName, ProjectSettings assets, Editor scripts.
Edges: guid references inside YAML text assets / meta files.
Then scripts: a script is "asset-live" if a reachable asset references its guid.
Code reachability: from asset-live scripts + scripts with
RuntimeInitializeOnLoadMethod / editor scripts, follow identifier references
(type names declared in other files). Conservative (name collisions keep
things alive).
"""
import os, re, sys, json, collections

root = sys.argv[1]
assets = os.path.join(root, "Assets")
guid_re = re.compile(rb"guid: ([0-9a-f]{32})")

guid_to_path = {}
path_to_guid = {}
bundle_assets = set()
for dp, dn, fn in os.walk(assets):
    for f in fn:
        if not f.endswith(".meta"):
            continue
        p = os.path.join(dp, f)
        target = p[:-5]
        with open(p, "rb") as fh:
            data = fh.read()
        m = re.search(rb"^guid: ([0-9a-f]{32})", data, re.M)
        if not m:
            continue
        g = m.group(1).decode()
        guid_to_path[g] = target
        path_to_guid[target] = g
        if re.search(rb"assetBundleName: \S", data):
            bundle_assets.add(target)

# bundle folder => all files under it belong to bundle
expanded = set()
for b in bundle_assets:
    if os.path.isdir(b):
        for dp, dn, fn in os.walk(b):
            for f in fn:
                if not f.endswith(".meta"):
                    expanded.add(os.path.join(dp, f))
    else:
        expanded.add(b)
bundle_assets = expanded

TEXT_EXT = {".prefab", ".unity", ".asset", ".mat", ".anim", ".controller",
            ".overrideController", ".physicMaterial", ".guiskin", ".fontsettings",
            ".mask", ".playable", ".lighting", ".spriteatlas", ".flare", ".renderTexture",
            ".cubemap", ".signal", ".shadergraph", ".uss", ".uxml", ".tss"}

def refs_of(path):
    out = set()
    ext = os.path.splitext(path)[1]
    cands = []
    if ext in TEXT_EXT and os.path.isfile(path):
        cands.append(path)
    if os.path.isfile(path + ".meta"):
        cands.append(path + ".meta")  # e.g. importer references (fonts, textures)
    for c in cands:
        try:
            with open(c, "rb") as fh:
                data = fh.read()
        except OSError:
            continue
        if not data.startswith(b"%YAML") and not c.endswith(".meta"):
            continue
        for m in guid_re.finditer(data):
            out.add(m.group(1).decode())
    return out

roots = set()
with open(os.path.join(root, "ProjectSettings/EditorBuildSettings.asset"), "rb") as fh:
    for m in re.finditer(rb"enabled: 1\s+path: (\S+)", fh.read()):
        roots.add(os.path.join(root, m.group(1).decode()))
for dp, dn, fn in os.walk(assets):
    if os.sep + "Resources" in dp or dp.endswith("Resources"):
        for f in fn:
            if not f.endswith(".meta"):
                roots.add(os.path.join(dp, f))
roots |= bundle_assets
psdir = os.path.join(root, "ProjectSettings")
ps_refs = set()
for f in os.listdir(psdir):
    with open(os.path.join(psdir, f), "rb") as fh:
        for m in guid_re.finditer(fh.read()):
            ps_refs.add(m.group(1).decode())
for g in ps_refs:
    if g in guid_to_path:
        roots.add(guid_to_path[g])

seen = set()
stack = [r for r in roots]
while stack:
    p = stack.pop()
    if p in seen:
        continue
    seen.add(p)
    for g in refs_of(p):
        t = guid_to_path.get(g)
        if t and t not in seen:
            stack.append(t)

all_assets = [p for p in path_to_guid if os.path.isfile(p)]
unreached = sorted(p for p in all_assets if p not in seen and not p.endswith(".cs"))
asset_live_scripts = sorted(p for p in seen if p.endswith(".cs"))

# ---- code graph
decl_re = re.compile(r"\b(?:class|struct|enum|interface|delegate\s+[\w<>\[\],\s]+?)\s+([A-Za-z_]\w*)")
cs_files = [p for p in all_assets if p.endswith(".cs")]
src = {}
for p in cs_files:
    with open(p, encoding="utf-8-sig", errors="replace") as fh:
        s = fh.read()
    # strip comments and strings roughly
    s2 = re.sub(r"//[^\n]*", "", s)
    s2 = re.sub(r"/\*.*?\*/", "", s2, flags=re.S)
    s2 = re.sub(r'@"(?:[^"]|"")*"', '""', s2)
    s2 = re.sub(r'"(?:\\.|[^"\\\n])*"', '""', s2)
    src[p] = s2
declared = collections.defaultdict(set)  # name -> files
file_decls = {}
for p, s in src.items():
    names = set(decl_re.findall(s))
    file_decls[p] = names
    for n in names:
        declared[n].add(p)
ident_re = re.compile(r"[A-Za-z_]\w*")
uses = {}
for p, s in src.items():
    ids = set(ident_re.findall(s))
    tgt = set()
    for i in ids:
        for f in declared.get(i, ()):
            if f != p:
                tgt.add(f)
    uses[p] = tgt

code_roots = set(asset_live_scripts)
for p, s in src.items():
    if "/Editor/" in p or "RuntimeInitializeOnLoadMethod" in s:
        code_roots.add(p)
live = set()
stack = list(code_roots)
while stack:
    p = stack.pop()
    if p in live:
        continue
    live.add(p)
    stack.extend(uses.get(p, ()))
dead = sorted(p for p in cs_files if p not in live)

rel = lambda p: os.path.relpath(p, root)
out = {
    "unreached_assets": [rel(p) for p in unreached],
    "dead_scripts": [rel(p) for p in dead],
    "asset_live_scripts": [rel(p) for p in asset_live_scripts],
    "code_roots": len(code_roots),
}
json.dump(out, open(sys.argv[2], "w"), indent=1)
print("assets total", len(all_assets), "reached", len(seen), "unreached non-cs", len(unreached))
print("scripts", len(cs_files), "asset-live", len(asset_live_scripts), "live", len(live), "dead", len(dead))
