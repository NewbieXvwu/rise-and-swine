#!/usr/bin/env python3
"""Compile this checkout's C# the way Unity does, without opening Unity.

Usage:
    python3 -I tools/ci/compile-check.py [--project PATH] [--warnings] [--no-player] [--define SYMBOL ...]

Sub-agents may not open Unity, so their C# changes used to meet the compiler
only in the local queue or in CI. This script reuses what the resident
integration Editor already worked out: every Unity compile writes the exact
compiler command line of each assembly as a response file under
Library/Bee/artifacts/<dag>/<Assembly>.rsp (references, defines, language
version, analyzers and source generators, source list). For every first-party
assembly (one with sources under Assets/) it takes that file, swaps the source
list for the files this checkout puts in that assembly, points references to
other first-party assemblies at this run's own outputs, and runs Unity's
bundled Roslyn compiler on it, in dependency order.

Two configurations are compiled:
  editor  the integration Editor's own configuration (UNITY_EDITOR, tests);
  player  a macOS IL2CPP player. Unity writes a player response file only when
          it builds a player, and the integration Library's one goes stale, so
          the player configuration is derived from the fresh Editor files: the
          difference between the game assembly's Editor and player response
          files (defines, engine references, analyzers; Assembly-CSharp's
          until the H4d split, RiseAndSwine.Game's after it) is applied to
          every runtime assembly, then Mono is swapped for IL2CPP. Skipped,
          with a note, when the Library holds no player response file.

The player is compiled once more for every other set of scripting defines a
build script adds (BuildPlayerOptions.extraScriptingDefines, and
DEVELOPMENT_BUILD for BuildOptions.Development), as
player+RS_PLAYER_REPLAY and so on: code that only such a build compiles, such
as the replay player's (MacReplayBuild), is checked with the rest. The sets
are read from tools/namecheck/expected/player-defines.txt, which the name
checker (tools/check.py) keeps equal to what the build scripts under Assets
pass. --define SYMBOL compiles one more player configuration with those
defines.

The Editor's command lines come from the compile-input snapshot of this
checkout's history (tools/format/snapshot_inputs.py: the first commit on
HEAD's first-parent history whose Assets, Packages and ProjectSettings trees
have one, normally origin/main's, which ~/rs-logs/snapshot-main.sh keeps), so
the result does not depend on which commit the integration Editor has open
(a session holding the editor lock may have an older branch there, without
assemblies main has since added). The live integration worktree is used
instead when there is no snapshot, when the snapshot lacks a first-party
assembly this checkout has, or with --project; the first line printed says
which. The player configuration needs a full player response file, which a
snapshot does not keep (only its defines): its template is the live
worktree's player response file in either case, and that file only adds the
engine-level difference (player defines, engine and package references,
analyzers), not first-party assemblies.

The integration worktree and the snapshot are only read: outputs go to a
scratch directory under /private/tmp that is deleted at the end.

Prints only errors, as `path:line:col: error CSxxxx: message (assembly, config)`
with paths relative to this checkout; --warnings adds warnings.

Exit status: 0 no errors, 1 compile errors, 2 the check could not run (no
integration worktree, no response files, no compiler).

What it cannot see: it reuses the integration worktree's packages,
ProjectSettings defines and csc.rsp, and an .asmdef's references to package or
precompiled assemblies and its constraints, so a change to those, to Packages/
or to ProjectSettings is compiled with the old ones (references between
first-party assemblies are read from this checkout's .asmdef files); a new
assembly is reported as not checked until Unity has compiled it once; iOS-only
code (UNITY_IOS) and IL post-processing are not covered, and a player built
with Mono or for Linux is compiled as the macOS IL2CPP one (no first-party code
tests UNITY_STANDALONE_LINUX).
"""

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import time
from concurrent.futures import FIRST_COMPLETED, ThreadPoolExecutor, wait
from pathlib import Path

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
from game_assembly import game_rsp as game_rsp_path  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
INTEGRATION_WORKTREE = "rise-and-swine-int"

PREDEFINED = ("Assembly-CSharp", "Assembly-CSharp-firstpass", "Assembly-CSharp-Editor", "Assembly-CSharp-Editor-firstpass")
PLAYER_PREDEFINED = ("Assembly-CSharp", "Assembly-CSharp-firstpass")
FIRSTPASS_FOLDERS = ("Plugins", "Standard Assets", "Pro Standard Assets")
# The player platform whose asmdef include/exclude lists decide which
# assemblies a release build compiles.
PLAYER_PLATFORM = "macOSStandalone"

# The scripting defines of each player build script, kept by the name checker
# (tools/namecheck/PlayerBuildDefines.cs).
PLAYER_DEFINES = ROOT / "tools" / "namecheck" / "expected" / "player-defines.txt"

# A Bee output: relative in a Unity project's response files, absolute (a
# copy under files/project/) in a compile-input snapshot's.
BEE_OUTPUT = re.compile(r"^(?:.*/)?Library/Bee/artifacts/[^/]+\.dag/(?P<name>[^/]+?)(?:\.ref)?\.dll$")
DIAGNOSTIC = re.compile(r"^(?P<file>.+?)\((?P<line>\d+),(?P<col>\d+)(?:,\d+,\d+)?\): (?P<sev>error|warning) (?P<code>\w+): (?P<msg>.*)$")
GLOBAL_DIAGNOSTIC = re.compile(r"^(?:(?P<origin>[^:]*): )?(?P<sev>error|warning) (?P<code>\w+): (?P<msg>.*)$")


def fail(message):
	print(f"compile-check: {message}", file=sys.stderr)
	sys.exit(2)


def note(message):
	print(f"compile-check: {message}", file=sys.stderr)


def unquote(value):
	return value[1:-1] if len(value) >= 2 and value[0] == value[-1] == '"' else value


class Rsp:
	"""One assembly's response file, split into the parts the check rewrites."""

	def __init__(self, path):
		self.path = path
		self.name = None
		self.options = []
		self.defines = []
		self.analyzers = []
		self.refs = []
		self.sources = []
		self.additional_files = []
		for line in path.read_text(encoding="utf-8-sig").splitlines():
			line = line.strip()
			if not line:
				continue
			if line.startswith('"'):
				self.sources.append(unquote(line))
			elif line.startswith("-r:"):
				self.refs.append(unquote(line[3:]))
			elif line.startswith("-define:"):
				self.defines.append(line[len("-define:"):])
			elif line.startswith("-analyzer:"):
				self.analyzers.append(unquote(line[len("-analyzer:"):]))
			elif line.startswith("/additionalfile:"):
				self.additional_files.append(unquote(line[len("/additionalfile:"):]))
			elif line.startswith("-out:"):
				self.name = Path(unquote(line[len("-out:"):])).stem
			elif line.startswith("-refout:"):
				pass
			else:
				self.options.append(line)
		if self.name is None:
			self.name = path.stem

	def first_party(self):
		return any(source.startswith("Assets/") for source in self.sources)


def find_project(explicit):
	if explicit:
		project = Path(explicit).expanduser().resolve()
		if not (project / "Library").is_dir():
			fail(f"{project} has no Library folder; Unity has not opened it")
		return project
	try:
		listing = subprocess.run(["git", "-C", str(ROOT), "worktree", "list", "--porcelain"], capture_output=True, text=True, check=True).stdout
	except (OSError, subprocess.CalledProcessError) as error:
		fail(f"cannot list git worktrees to find the integration worktree: {error}")
	for line in listing.splitlines():
		if line.startswith("worktree ") and Path(line[len("worktree "):]).name == INTEGRATION_WORKTREE:
			return Path(line[len("worktree "):])
	fail(f"no git worktree named {INTEGRATION_WORKTREE}; pass --project with a folder Unity has compiled")


def game_rsp(dag):
	"""The game's response file in a DAG folder, or None (game_assembly.py)."""
	try:
		path = game_rsp_path(dag)
	except ValueError as error:
		fail(str(error))
	return path and Path(path)


def game_template(rsps):
	"""The game's assembly among one DAG's response files (game_assembly.py)."""
	path = game_rsp(next(iter(rsps.values())).path.parent)
	return next(rsp for rsp in rsps.values() if rsp.path == path)


def find_dags(project):
	"""The newest Editor and player response-file folders, by the game's response file."""
	editor = player = None
	for dag in (project / "Library" / "Bee" / "artifacts").glob("*.dag"):
		rsp = game_rsp(dag)
		if rsp is None:
			continue
		is_editor = "-define:UNITY_EDITOR\n" in rsp.read_text(encoding="utf-8-sig")
		mtime = rsp.stat().st_mtime
		if is_editor and (editor is None or mtime > editor[0]):
			editor = (mtime, dag)
		elif not is_editor and (player is None or mtime > player[0]):
			player = (mtime, dag)
	return editor and editor[1], player and player[1]


def load_rsps(dag):
	rsps = {}
	for path in dag.glob("*.rsp"):
		if path.name.endswith(".mvfrm.rsp"):
			continue
		rsp = Rsp(path)
		rsps[rsp.name] = rsp
	return rsps


def find_compiler(rsp):
	"""Unity's bundled dotnet and Roslyn csc.dll, from the Editor the response file names."""
	for path in rsp.refs + rsp.analyzers:
		marker = path.find("/Unity.app/Contents/")
		if marker >= 0:
			scripting = Path(path[:marker]) / "Unity.app" / "Contents" / "Resources" / "Scripting" / "DotNetSdk"
			break
	else:
		fail(f"{rsp.path} names no Unity.app, cannot find Unity's compiler")
	dotnet = scripting / "dotnet"
	compilers = sorted(scripting.glob("sdk/*/Roslyn/bincore/csc.dll"), key=lambda p: [int(part) if part.isdigit() else part for part in re.split(r"[.-]", p.parts[-4])])
	if not dotnet.is_file() or not compilers:
		fail(f"no dotnet and Roslyn csc.dll under {scripting}; is that Unity version still installed?")
	return dotnet, compilers[-1]


def compiler_of_snapshot(manifest):
	"""Unity's dotnet and Roslyn csc.dll for a snapshot: the Unity install it records."""
	dotnets = manifest.get("unity") or []
	if len(dotnets) != 1:
		fail(f"the compile-input snapshot names {len(dotnets)} compilers ({dotnets}); expected one")
	scripting = Path(dotnets[0]).parent
	dotnet = scripting / "dotnet"
	compilers = sorted(scripting.glob("sdk/*/Roslyn/bincore/csc.dll"), key=lambda p: [int(part) if part.isdigit() else part for part in re.split(r"[.-]", p.parts[-4])])
	if not dotnet.is_file() or not compilers:
		fail(f"no dotnet and Roslyn csc.dll under {scripting}; is the snapshot's Unity version still installed?")
	return dotnet, compilers[-1]


def find_snapshot():
	"""(path, manifest) of the compile-input snapshot for this checkout's history, or None."""
	sys.path.insert(0, str(ROOT / "tools" / "format"))
	try:
		import snapshot_inputs
	except ImportError as error:
		note(f"cannot read compile-input snapshots: {error}")
		return None
	finally:
		sys.path.pop(0)
	try:
		path = snapshot_inputs.find((), "HEAD")
	except (OSError, subprocess.CalledProcessError) as error:
		note(f"cannot look for a compile-input snapshot: {error}")
		return None
	return path and (Path(path), read_json(Path(path) / "manifest.json"))


def live_player_dag():
	"""(project, player DAG) of the live integration worktree, the player
	template when the Editor command lines come from a snapshot. Without
	that worktree the player configuration cannot be checked: that fails
	rather than passing on the Editor alone."""
	try:
		project = find_project(None)
	except SystemExit:
		fail(f"the player configuration needs the player response file of the {INTEGRATION_WORKTREE} worktree "
			 "(its engine references and defines), and there is none; pass --no-player to check the Editor configuration only")
	return project, find_dags(project)[1]


def choose_editor_inputs(explicit, sources):
	"""(project, label, snapshot manifest or None) the Editor command lines come from; see the module docstring."""
	if explicit:
		project = find_project(explicit)
		return project, f"the Unity project {project} (--project)", None
	found = find_snapshot()
	if found:
		path, manifest = found
		missing = sorted(name for name in sources if name not in set(manifest.get("assemblies") or []))
		label = f"the compile-input snapshot {path.name[:12]} of {manifest.get('rev', '?')[:9]} ({path})"
		if not missing:
			return path, label, manifest
		note(f"{label} lacks {', '.join(missing)}, which this checkout has")
	else:
		note("no compile-input snapshot for this checkout's history (python3 -I tools/format/snapshot_inputs.py list)")
	project = find_project(None)
	return project, f"the live integration worktree {project}, at whatever commit it has open", None


def ignored(name):
	# Unity skips hidden files and folders, names ending in ~, and cvs folders.
	return name.startswith(".") or name.endswith("~") or name.lower() == "cvs"


def read_json(path):
	try:
		return json.loads(path.read_text(encoding="utf-8-sig"))
	except (OSError, ValueError) as error:
		fail(f"cannot read {path}: {error}")


def asmdef_references(data, guids):
	"""The assemblies an .asmdef references, GUID: ones resolved through their .meta.

	An unresolved GUID names an assembly outside this checkout, such as a
	package one; the integration worktree's response file already covers it.
	"""
	names = []
	for reference in data.get("references") or []:
		if reference.startswith("GUID:"):
			name = guids.get(reference[len("GUID:"):])
			if name is not None:
				names.append(name)
		else:
			names.append(reference)
	return names


def assign_sources(root):
	"""Which assembly each .cs file under Assets/ belongs to, by Unity's rules.

	The nearest folder with an .asmdef or .asmref decides; otherwise the
	predefined assemblies: Plugins, Standard Assets and Pro Standard Assets at
	the top of Assets/ make firstpass, any folder named Editor makes -Editor.
	Returns the sources per assembly name, the asmdef JSON per name, and the
	first-party assemblies each asmdef references.
	"""
	assets = root / "Assets"
	owner = {}
	asmdefs = {}
	guids = {}
	asmrefs = {}
	files = []
	for folder, dirs, names in os.walk(assets):
		dirs[:] = sorted(d for d in dirs if not ignored(d))
		folder = Path(folder)
		for name in sorted(names):
			if ignored(name):
				continue
			path = folder / name
			lower = name.lower()
			if lower.endswith(".asmdef"):
				data = read_json(path)
				owner[folder] = data["name"]
				asmdefs[data["name"]] = data
				meta = path.with_name(name + ".meta")
				if meta.is_file():
					match = re.search(r"^guid: *([0-9a-f]+)", meta.read_text(encoding="utf-8-sig"), re.M)
					if match:
						guids[match.group(1)] = data["name"]
			elif lower.endswith(".asmref"):
				asmrefs[folder] = read_json(path).get("reference", "")
			elif lower.endswith(".cs"):
				files.append(path)
	for folder, reference in asmrefs.items():
		owner[folder] = guids.get(reference[len("GUID:"):], reference) if reference.startswith("GUID:") else reference

	sources = {}
	for path in files:
		relative = path.relative_to(root)
		assembly = None
		for folder in path.parents:
			if folder in owner:
				assembly = owner[folder]
				break
			if folder == assets:
				break
		if assembly is None:
			parts = relative.parts[1:-1]
			firstpass = bool(parts) and parts[0] in FIRSTPASS_FOLDERS
			editor = any(part.lower() == "editor" for part in parts)
			assembly = "Assembly-CSharp" + ("-Editor" if editor else "") + ("-firstpass" if firstpass else "")
		sources.setdefault(assembly, []).append(relative.as_posix())
	references = {name: asmdef_references(data, guids) for name, data in asmdefs.items()}
	return sources, asmdefs, references


def constraint_holds(constraint, defines):
	# An asmdef define constraint is a symbol, !symbol, or alternatives joined by ||.
	for alternative in constraint.split("||"):
		alternative = alternative.strip()
		if alternative.startswith("!") and alternative[1:] not in defines:
			return True
		if not alternative.startswith("!") and alternative in defines:
			return True
	return False


def in_player(name, asmdef, defines):
	if asmdef is None:
		return name in PLAYER_PREDEFINED
	include = asmdef.get("includePlatforms") or []
	exclude = asmdef.get("excludePlatforms") or []
	if include and PLAYER_PLATFORM not in include:
		return False
	if PLAYER_PLATFORM in exclude:
		return False
	if "TestAssemblies" in (asmdef.get("optionalUnityReferences") or []):
		return False
	return all(constraint_holds(constraint, defines) for constraint in asmdef.get("defineConstraints") or [])


class Job:
	def __init__(self, config, name, lines, deps):
		self.config = config
		self.name = name
		self.lines = lines
		self.deps = deps


def absolute(project, path):
	"""Paths in a response file are relative to the project that wrote it.

	Assets/ paths stay relative and so name this checkout's files; everything
	else (Library/PackageCache, Library/Bee) is read from the integration
	worktree.
	"""
	if os.path.isabs(path) or path.startswith("Assets/"):
		return path
	return str(project / path)


def add_first_party_references(name, references, compiled, present, deps, refs, out_dir):
	"""Add a first-party reference this checkout's asmdef declares but the old command line may not.

	The integration Editor wrote the response file before the asmdef gained the
	reference, so compile against this run's output of the referenced assembly
	instead of reporting the types it holds as missing.
	"""
	for dep in references.get(name, []):
		if dep in compiled and dep not in present:
			present.add(dep)
			deps.append(dep)
			refs.append(str(out_dir / f"{dep}.ref.dll"))


def plan_editor(project, rsps, sources, references, scratch, origins=()):
	built = {name for name, rsp in rsps.items() if rsp.first_party() and sources.get(name)}
	jobs = []
	for name in sorted(built):
		rsp = rsps[name]
		refs, deps = [], []
		present = set()
		for ref in rsp.refs:
			match = BEE_OUTPUT.match(ref)
			if match and match.group("name") in rsps and rsps[match.group("name")].first_party():
				dep = match.group("name")
				present.add(dep)
				if dep in built:
					deps.append(dep)
					refs.append(str(scratch / "editor" / f"{dep}.ref.dll"))
				continue
			refs.append(absolute(project, ref))
		add_first_party_references(name, references, built, present, deps, refs, scratch / "editor")
		jobs.append(Job("editor", name, render(rsp, scratch / "editor", rsp.defines, rsp.analyzers, refs, sources[name], project, origins), deps))
	return jobs


def ref_key(path):
	"""A reference with the dag folder taken out, so Editor and player ones compare."""
	match = BEE_OUTPUT.match(path)
	return ("bee", match.group("name")) if match else ("file", path)


def player_define_sets(path=PLAYER_DEFINES):
	"""The distinct sets of extra defines the player build scripts pass, the empty one first.

	Each line of the snapshot is a build script's type and then its defines.
	"""
	try:
		text = path.read_text(encoding="utf-8-sig")
	except OSError as error:
		fail(f"cannot read {path.relative_to(ROOT) if path.is_relative_to(ROOT) else path}: {error.strerror}")
	sets = {()}
	for line in text.splitlines():
		words = line.split()
		if words and not words[0].startswith("#"):
			sets.add(tuple(sorted(set(words[1:]))))
	return sorted(sets, key=lambda defines: (len(defines), defines))


def player_config(defines):
	return "+".join(("player", *defines))


def plan_player(project, editor_rsps, player_dag, sources, asmdefs, references, scratch, extra_defines=(), origins=()):
	"""Player response files derived from the Editor ones, see the module docstring.

	project is the Unity project of player_dag, against which its relative
	paths resolve; the Editor response files may come from a snapshot, whose
	paths are absolute.
	"""
	config = player_config(extra_defines)
	editor_template = game_template(editor_rsps)
	# The same assembly's player response file, so the difference is only the
	# configuration's; a player DAG from before the split has only the old one.
	player_path = player_dag / f"{editor_template.name}.rsp"
	player_template = Rsp(player_path if player_path.is_file() else game_rsp(player_dag))

	editor_defines, player_defines = set(editor_template.defines), set(player_template.defines)
	editor_analyzers, player_analyzers = set(editor_template.analyzers), set(player_template.analyzers)
	editor_keys = {ref_key(ref) for ref in editor_template.refs}
	player_keys = {ref_key(ref) for ref in player_template.refs}
	first_party = {name for name, rsp in editor_rsps.items() if rsp.first_party()}
	editor_only_keys = {key for key in editor_keys - player_keys if not (key[0] == "bee" and key[1] in first_party)}
	player_only = [ref for ref in player_template.refs if ref_key(ref) not in editor_keys]

	def il2cpp(defines):
		# The release builds use IL2CPP; the integration Library's player was Mono.
		defines = [define for define in defines if define != "ENABLE_MONO"]
		return defines + ["ENABLE_IL2CPP"] if "ENABLE_IL2CPP" not in defines else defines

	def player_ref(path):
		if "/Variations/mono/Managed/" in path:
			candidate = path.replace("/Variations/mono/Managed/", "/Variations/il2cpp/Managed/")
			if os.path.isfile(candidate):
				return candidate
		return path

	candidates = {}
	for name in sorted(first_party):
		if not sources.get(name):
			continue
		rsp = editor_rsps[name]
		defines = [d for d in rsp.defines if d not in editor_defines] + sorted(player_defines - (editor_defines - set(rsp.defines)))
		defines = il2cpp(sorted(set(defines) | set(extra_defines)))
		if in_player(name, asmdefs.get(name), set(defines)):
			candidates[name] = (rsp, defines)

	jobs = []
	for name, (rsp, defines) in candidates.items():
		analyzers = [a for a in rsp.analyzers if a not in editor_analyzers - player_analyzers] + sorted(player_analyzers - editor_analyzers)
		refs, deps = [], []
		present = set()
		for ref in rsp.refs + player_only:
			kind, key = ref_key(ref)
			if (kind, key) in editor_only_keys:
				continue
			if kind == "bee" and key in first_party:
				present.add(key)
				if key in candidates:
					deps.append(key)
					refs.append(str(scratch / config / f"{key}.ref.dll"))
				continue
			if kind == "bee":
				# A package assembly: the player-compiled one, if the player has it.
				player_file = player_dag / f"{key}.ref.dll"
				if player_file.is_file():
					refs.append(str(player_file))
				continue
			refs.append(player_ref(absolute(project, ref)))
		add_first_party_references(name, references, candidates, present, deps, refs, scratch / config)
		jobs.append(Job(config, name, render(rsp, scratch / config, defines, analyzers, refs, sources[name], project, origins), deps))
	return jobs


def render(rsp, out_dir, defines, analyzers, refs, sources, project, origins=()):
	"""The command line; origins are the project folders Unity wrote the
	response files in, besides project (a snapshot's source worktree)."""
	lines = [f'-out:"{out_dir / rsp.name}.dll"', f'-refout:"{out_dir / rsp.name}.ref.dll"']
	lines += [f"-define:{define}" for define in defines]
	lines += [f'-r:"{ref}"' for ref in dict.fromkeys(refs)]
	lines += [f'-analyzer:"{absolute(project, analyzer)}"' for analyzer in analyzers]
	lines += rsp.options
	for additional in rsp.additional_files:
		# Unity's additional file holds the project root for its analyzers; give
		# them this checkout instead.
		source = Path(absolute(project, additional))
		copy = out_dir / source.name
		try:
			text = source.read_text(encoding="utf-8-sig")
			for origin in (str(project), *origins):
				text = text.replace(origin, str(ROOT))
			copy.write_text(text, encoding="utf-8")
		except OSError:
			continue
		lines.append(f'/additionalfile:"{copy}"')
	lines += [f'"{source}"' for source in sources]
	return lines


def compile_job(job, dotnet, csc, scratch):
	rsp_path = scratch / job.config / f"{job.name}.rsp"
	rsp_path.write_text("\n".join(job.lines) + "\n", encoding="utf-8")
	started = time.monotonic()
	result = subprocess.run([str(dotnet), "exec", str(csc), "/nostdlib", "/noconfig", f"@{rsp_path}"], cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
	return result.returncode, result.stdout + result.stderr, time.monotonic() - started


def run_jobs(jobs, dotnet, csc, scratch, verbose):
	"""Compile in dependency order, independent assemblies in parallel.

	An assembly whose dependency failed is skipped: compiling it against the
	integration worktree's old outputs would report errors that are not real.
	"""
	pending = {(job.config, job.name): job for job in jobs}
	status = {}
	outputs = []
	with ThreadPoolExecutor(max_workers=os.cpu_count() or 4) as pool:
		running = {}
		while pending or running:
			for key, job in list(pending.items()):
				dep_status = [status.get((job.config, dep)) for dep in job.deps]
				if any(state in ("failed", "skipped") for state in dep_status):
					status[key] = "skipped"
					failed = [dep for dep in job.deps if status.get((job.config, dep)) in ("failed", "skipped")]
					note(f"{job.name} ({job.config}) not compiled, it needs {', '.join(failed)}")
					del pending[key]
				elif all(state == "ok" for state in dep_status):
					running[pool.submit(compile_job, job, dotnet, csc, scratch)] = job
					del pending[key]
			if not running:
				if pending:
					fail("dependency cycle between " + ", ".join(f"{c}/{n}" for c, n in pending))
				break
			done, _ = wait(running, return_when=FIRST_COMPLETED)
			for future in done:
				job = running.pop(future)
				code, output, seconds = future.result()
				status[(job.config, job.name)] = "ok" if code == 0 else "failed"
				outputs.append((job, code, output))
				if verbose:
					note(f"{job.name} ({job.config}): {'ok' if code == 0 else 'failed'} in {seconds:.1f}s")
	return outputs


def relative_path(path):
	try:
		return Path(path).resolve().relative_to(ROOT).as_posix() if os.path.isabs(path) else path
	except ValueError:
		return path


def report(outputs, warnings):
	diagnostics = {}
	unparsed = []
	for job, code, output in outputs:
		found_error = False
		for line in output.splitlines():
			line = line.rstrip()
			match = DIAGNOSTIC.match(line)
			if match:
				key = (match["sev"], f"{relative_path(match['file'])}:{match['line']}:{match['col']}", match["code"], match["msg"])
			else:
				match = GLOBAL_DIAGNOSTIC.match(line)
				if not match:
					continue
				key = (match["sev"], match["origin"] or "csc", match["code"], match["msg"])
			found_error |= match["sev"] == "error"
			diagnostics.setdefault(key, []).append(f"{job.name}, {job.config}")
		if code != 0 and not found_error:
			unparsed.append((job, output))
	errors = 0
	for (severity, where, code, message), origins in sorted(diagnostics.items(), key=lambda item: (item[0][0] != "error", item[0][1])):
		if severity == "error":
			errors += 1
		elif not warnings:
			continue
		print(f"{where}: {severity} {code}: {message} ({'; '.join(origins)})")
	for job, output in unparsed:
		errors += 1
		print(f"{job.name} ({job.config}): the compiler failed without a diagnostic:\n{output.strip()}")
	return errors


def main():
	parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
	parser.add_argument("--project", help=f"a Unity project that has compiled this code (default: the git worktree named {INTEGRATION_WORKTREE})")
	parser.add_argument("--warnings", action="store_true", help="print warnings too")
	parser.add_argument("--no-player", action="store_true", help="compile the Editor configuration only")
	parser.add_argument("--verbose", action="store_true", help="print each assembly's result and time")
	parser.add_argument("--define", action="append", default=[], metavar="SYMBOL", help="compile one more player configuration with this scripting define (repeatable; the build scripts' own sets are always compiled)")
	args = parser.parse_args()

	started = time.monotonic()
	sources, asmdefs, references = assign_sources(ROOT)
	project, label, manifest = choose_editor_inputs(args.project, sources)
	note(f"Editor command lines from {label}")
	editor_dag, player_dag = find_dags(project)
	if editor_dag is None:
		fail(f"no Editor response files under {project}/Library/Bee/artifacts; let Unity compile the project once")
	editor_rsps = load_rsps(editor_dag)
	origins = ()
	player_project = project
	if manifest is not None:
		dotnet, csc = compiler_of_snapshot(manifest)
		origins = (manifest.get("source") or "",)
		# A snapshot keeps only the player's defines; the player template is the
		# live worktree's full response file (engine-level only).
		player_dag = None
		if not args.no_player:
			player_project, player_dag = live_player_dag()
			if player_dag is not None:
				note(f"player engine references and defines from {player_dag}")
	else:
		dotnet, csc = find_compiler(game_template(editor_rsps))

	known = {name for name, rsp in editor_rsps.items() if rsp.first_party()}
	for name in sorted(set(sources) - known):
		note(f"NOT CHECKED: {len(sources[name])} file(s) of {name}, which Unity has not compiled in {project.name} yet (a new assembly?)")

	scratch = Path(f"/private/tmp/rs-compile-check-{os.getpid()}")
	try:
		(scratch / "editor").mkdir(parents=True)
		jobs = plan_editor(project, editor_rsps, sources, references, scratch, origins)
		if args.no_player:
			pass
		elif player_dag is None:
			note("no player response files in the integration worktree's Library, so the player configuration is not checked")
		else:
			define_sets = player_define_sets()
			if args.define and tuple(sorted(set(args.define))) not in define_sets:
				define_sets.append(tuple(sorted(set(args.define))))
			for defines in define_sets:
				(scratch / player_config(defines)).mkdir()
				jobs += plan_player(player_project, editor_rsps, player_dag, sources, asmdefs, references, scratch, defines, origins)
		outputs = run_jobs(jobs, dotnet, csc, scratch, args.verbose)
	finally:
		shutil.rmtree(scratch, ignore_errors=True)

	errors = report(outputs, args.warnings)
	sys.stdout.flush()
	configs = list(dict.fromkeys(job.config for job in jobs))
	summary = f"{len(outputs)} of {len(jobs)} assembly compiles ({', '.join(configs)}) in {time.monotonic() - started:.0f}s"
	if errors:
		note(f"{errors} error(s); {summary}")
		return 1
	note(f"no errors; {summary}")
	return 0


if __name__ == "__main__":
	sys.exit(main())
