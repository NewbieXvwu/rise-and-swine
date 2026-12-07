"""The header of a guide program, read with the ast module, never executed.

A guide is tools/physics-replay/guides/<episode>/<level>/<name>.py:

    \"\"\"What the player does and why.\"\"\"
    BLUEPRINT = "one-star"       # one-star, three-star, three-star-2, ...
    TARGET = "goal"              # or challenge numbers, e.g. [1, 2]
    MIN_PASS = (8, 10)           # optional: passes needed of acceptance seeds
    MAX_FRAMES = 3000            # optional: frame budget of one attempt
    OPEN_LOOP = True             # optional: the guide never observes (rs_sim.py)

    def play(sim):
        ...

Guides may import only the modules in ALLOWED_IMPORTS: a controller decides
from the simulation's state alone, never from the wall clock or an unseeded
random generator.

A guide is a controller, not a recording. The acceptance run moves every
attempt (rs_sim.Perturbation), and these structural limits keep out what
only replays one trajectory: a file of at most MAX_BYTES, at most
MAX_MODULE_NUMBERS numbers in module-level constants and at most
MAX_LITERAL_NUMBERS in any one list, tuple, set, dict, string or bytes
literal (digits in strings count; no level geometry or frame tables copied
from describe), none of the Sim's observation or debug calls in
FORBIDDEN_CALLS, no dynamic lookup (FORBIDDEN_NAMES, dunder names and
attributes): the level is read through sim.state while the guide runs.
MIN_PASS asks for at least MIN_PASS_FLOOR of at least ten acceptance seeds.

These checks are a second line: acceptance runs each guide in its own
process that can only observe, act and step (guide_api.py).
"""
import ast
import os
import re

import level_index

ALLOWED_IMPORTS = {"math"}
BLUEPRINT_PATTERN = re.compile(r"one-star|three-star(-[2-9][0-9]*)?")
DEFAULT_MIN_PASS = (8, 10)
MIN_PASS_FLOOR = (8, 10)
MAX_BYTES = 20 * 1024
MAX_MODULE_NUMBERS = 16
MAX_LITERAL_NUMBERS = 16
MAX_FILE_NUMBERS = 64
FORBIDDEN_CALLS = {"describe", "screenshot", "rewind", "request", "connection", "trace", "hashes", "load", "close"}
DEFAULT_MAX_FRAMES = 3000
NAMES = {"BLUEPRINT", "TARGET", "MIN_PASS", "MAX_FRAMES", "OPEN_LOOP"}


class GuideHeader:
    def __init__(self, path, level, name, blueprint, target, min_pass, max_frames, open_loop=False):
        self.path = path
        self.level = level
        self.name = name
        self.blueprint = blueprint
        self.target = target
        self.min_pass = min_pass
        self.max_frames = max_frames
        self.open_loop = open_loop

    @property
    def key(self):
        return f"{self.level}/{self.blueprint}/{self.name}"


def guides_root(root):
    return os.path.join(root, "tools", "physics-replay", "guides")


def find_levels(root):
    """Every level in the package index, or from loader prefabs in a checkout."""
    try:
        return sorted(level_index.entries(root))
    except (OSError, ValueError, KeyError):
        base = os.path.join(root, "Assets", "Resources", "levels")
        found = []
        for directory, _, files in os.walk(base):
            for name in files:
                if name.endswith("_loader.prefab"):
                    rel = os.path.relpath(os.path.join(directory, name), base).replace(os.sep, "/")
                    found.append(rel[:-len("_loader.prefab")])
        return sorted(found)


def find_guides(root):
    """Every guide file below the guides folder, sorted."""
    base = guides_root(root)
    found = []
    for directory, _, files in os.walk(base):
        for name in files:
            if name.endswith(".py"):
                found.append(os.path.join(directory, name))
    return sorted(found)


FORBIDDEN_NAMES = {"__import__", "eval", "exec", "open", "compile", "globals", "locals", "vars", "getattr", "setattr",
                   "delattr", "breakpoint", "input", "memoryview"}


def digit_runs(text):
    """How many numbers a string or bytes literal spells out (runs of digits)."""
    if isinstance(text, bytes):
        text = text.decode("latin-1")
    runs, inside = 0, False
    for character in text:
        if character.isdigit() and not inside:
            runs += 1
        inside = character.isdigit()
    return runs


def numbers_in(node, docstrings=()):
    """The numbers below an AST node: numeric constants (not True and False)
    and the digit runs of string and bytes literals other than docstrings."""
    count = 0
    for item in ast.walk(node):
        if not isinstance(item, ast.Constant) or item in docstrings:
            continue
        if type(item.value) in (int, float, complex):
            count += 1
        elif isinstance(item.value, (str, bytes)):
            count += digit_runs(item.value)
    return count


def docstring_nodes(tree):
    """The docstring constants of the module and of its functions and classes."""
    found = set()
    for node in ast.walk(tree):
        if isinstance(node, (ast.Module, ast.FunctionDef, ast.AsyncFunctionDef, ast.ClassDef)) and node.body:
            first = node.body[0]
            if isinstance(first, ast.Expr) and isinstance(first.value, ast.Constant) and isinstance(first.value.value, str):
                found.add(first.value)
    return found


def read_header(path, root, source=None):
    """Returns (header, problems). The header is None when there are problems.

    `source` is the guide's text when the caller has already read it (the
    acceptance grader checks and then runs that same text)."""
    rel = os.path.relpath(path, root).replace(os.sep, "/")
    problems = []
    parts = os.path.relpath(path, guides_root(root)).replace(os.sep, "/").split("/")
    if len(parts) != 3 or not parts[0].startswith("episode_") or not parts[2].endswith(".py"):
        return None, [f"{rel}: a guide lives at guides/<episode>/<level>/<name>.py"]
    level = f"{parts[0]}/{parts[1]}"
    name = parts[2][:-3]
    if not re.fullmatch(r"[a-z0-9][a-z0-9_-]*", name):
        problems.append(f"{rel}: the guide name must be lower-case letters, digits, '-' and '_'")
    index = level_index.entries(root)
    if level not in index and not os.path.exists(os.path.join(root, "Assets", "Resources", "levels", parts[0], parts[1] + "_loader.prefab")):
        problems.append(f"{rel}: there is no level {level} in the level index")
    try:
        if source is None:
            with open(path, encoding="utf-8") as handle:
                source = handle.read()
        if len(source.encode("utf-8")) > MAX_BYTES:
            problems.append(f"{rel}: a guide is at most {MAX_BYTES // 1024} KB; it is a controller, not a recording")
        tree = ast.parse(source, filename=rel)
    except (SyntaxError, UnicodeDecodeError, ValueError) as error:
        return None, [f"{rel}: {error}"]

    if not ast.get_docstring(tree):
        problems.append(f"{rel}: start the guide with a docstring that says what the player does")
    values = {}
    play = None
    for node in tree.body:
        if isinstance(node, (ast.Import, ast.ImportFrom)):
            modules = [alias.name for alias in node.names] if isinstance(node, ast.Import) else [node.module or ""]
            for module in modules:
                if module.split(".")[0] not in ALLOWED_IMPORTS:
                    problems.append(f"{rel}:{node.lineno}: guides may import only {', '.join(sorted(ALLOWED_IMPORTS))}, not {module}")
        elif isinstance(node, ast.Assign) and len(node.targets) == 1 and isinstance(node.targets[0], ast.Name) and node.targets[0].id.isupper():
            name_ = node.targets[0].id
            if name_ not in NAMES:
                problems.append(f"{rel}:{node.lineno}: unknown header {name_}; headers are {', '.join(sorted(NAMES))}")
            elif name_ in values:
                problems.append(f"{rel}:{node.lineno}: {name_} is set twice")
            else:
                try:
                    values[name_] = ast.literal_eval(node.value)
                except ValueError:
                    problems.append(f"{rel}:{node.lineno}: {name_} must be a literal")
        elif isinstance(node, ast.FunctionDef) and node.name == "play":
            play = node
    docstrings = docstring_nodes(tree)
    module_numbers = sum(numbers_in(node.value, docstrings) for node in tree.body
                         if isinstance(node, (ast.Assign, ast.AnnAssign, ast.AugAssign)) and node.value is not None)
    file_numbers = numbers_in(tree, docstrings)
    if file_numbers > MAX_FILE_NUMBERS:
        problems.append(f"{rel}: the guide holds {file_numbers} numbers (at most {MAX_FILE_NUMBERS}); "
                        "tables built up piece by piece are tables too")
    if module_numbers > MAX_MODULE_NUMBERS:
        problems.append(f"{rel}: module-level constants hold {module_numbers} numbers (at most {MAX_MODULE_NUMBERS}); "
                        "read the level from sim.state instead of copying it")
    for node in ast.walk(tree):
        literal = isinstance(node, (ast.List, ast.Tuple, ast.Set, ast.Dict)) or (
            isinstance(node, ast.Constant) and isinstance(node.value, (str, bytes)) and node not in docstrings)
        if literal and numbers_in(node, docstrings) > MAX_LITERAL_NUMBERS:
            problems.append(f"{rel}:{node.lineno}: a literal with {numbers_in(node, docstrings)} numbers (at most {MAX_LITERAL_NUMBERS}); "
                            "no tables of positions or frames")
        if isinstance(node, ast.Attribute) and (node.attr in FORBIDDEN_CALLS or node.attr.startswith("_")):
            problems.append(f"{rel}:{node.lineno}: a guide may not use .{node.attr}; it reads the level through sim.state")
        if isinstance(node, (ast.Import, ast.ImportFrom)) and node not in tree.body:
            problems.append(f"{rel}:{node.lineno}: import at the top of the guide only")
        if isinstance(node, ast.Name) and (node.id in FORBIDDEN_NAMES or node.id.startswith("__")):
            problems.append(f"{rel}:{node.lineno}: {node.id} is not allowed in a guide")

    blueprint = values.get("BLUEPRINT")
    if not isinstance(blueprint, str) or not BLUEPRINT_PATTERN.fullmatch(blueprint):
        problems.append(f"{rel}: BLUEPRINT must be \"one-star\", \"three-star\" or \"three-star-<n>\"")
    elif level in index and blueprint not in index[level].get("blueprints", []):
        problems.append(f"{rel}: level {level} has no blueprint {blueprint}")
    target = values.get("TARGET")
    if target != "goal" and not (
        isinstance(target, list) and target and all(type(n) is int and n > 0 for n in target) and len(set(target)) == len(target)
    ):
        problems.append(f"{rel}: TARGET must be \"goal\" or a list of distinct challenge numbers")
    elif isinstance(target, list) and level in index:
        known = set(index[level].get("challenges", []))
        if known:
            missing = [number for number in target if number not in known]
            if missing:
                problems.append(f"{rel}: level {level} has no challenge {missing}")
    min_pass = values.get("MIN_PASS", DEFAULT_MIN_PASS)
    if not (isinstance(min_pass, tuple) and len(min_pass) == 2 and all(type(n) is int for n in min_pass) and 1 <= min_pass[0] <= min_pass[1]):
        problems.append(f"{rel}: MIN_PASS must be (passes, seeds) with 1 <= passes <= seeds")
    elif min_pass[1] < MIN_PASS_FLOOR[1] or min_pass[0] * MIN_PASS_FLOOR[1] < MIN_PASS_FLOOR[0] * min_pass[1]:
        problems.append(f"{rel}: MIN_PASS must ask for at least {MIN_PASS_FLOOR[0]} of {MIN_PASS_FLOOR[1]} acceptance seeds "
                        f"(and at least {MIN_PASS_FLOOR[1]} seeds); a guide that cannot is not accepted")
    max_frames = values.get("MAX_FRAMES", DEFAULT_MAX_FRAMES)
    if not (type(max_frames) is int and 1 <= max_frames <= 60000):
        problems.append(f"{rel}: MAX_FRAMES must be an integer from 1 to 60000")
    open_loop = values.get("OPEN_LOOP", False)
    if type(open_loop) is not bool:
        problems.append(f"{rel}: OPEN_LOOP must be True or False")
    if play is None:
        problems.append(f"{rel}: define play(sim)")
    elif len(play.args.args) != 1 or play.args.vararg or play.args.kwarg or play.args.kwonlyargs:
        problems.append(f"{rel}:{play.lineno}: play takes exactly one argument, the Sim")
    if problems:
        return None, problems
    return GuideHeader(rel, level, name, blueprint, target, min_pass, max_frames, open_loop), []


def check_all(root):
    """Problems in every guide header, for tools/check.py."""
    problems = []
    for path in find_guides(root):
        _, found = read_header(path, root)
        problems += found
    return problems
