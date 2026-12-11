"""The header of a guide program, read with the ast module, never executed.

A guide is tools/physics-replay/guides/<episode>/<level>/<name>.py:

    \"\"\"What the player does and why.\"\"\"
    BLUEPRINT = "one-star"       # one-star, three-star, three-star-2, ...
    TARGET = "goal"              # or challenge numbers, e.g. [1, 2]
    MIN_PASS = (8, 10)           # optional: passes needed of acceptance seeds
    MAX_FRAMES = 3000            # optional: frame budget of one attempt
    OPEN_LOOP = True             # optional: the guide never observes (rs_sim.py)
    TURN = 1.5                   # optional: a factor tuned for this level
    TUNED = {"TURN": "the turn column sits half a span past the goal"}

    def play(sim):
        ...

Guides may import only the modules in ALLOWED_IMPORTS: a controller decides
from the simulation's state alone, never from the wall clock or an unseeded
random generator.

A delivered guide never prints: the trial and acceptance reports already hold
its output, and `rs_sim.py guides` marks a guide that prints `PRNT` and not
deliverable. Docstrings, comments and formatting-only print calls are not
guide logic (logic_sha256), so a revision that changes only those needs no
new acceptance.

A numeric factor tuned for one level, such as 1.5 * (goal.x - start.x), is a
named module constant declared in TUNED with a one-line reason. The checker
enforces that shape; whether a use is level-tuned is a review rule.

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
import copy
import hashlib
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
NAMES = {"BLUEPRINT", "TARGET", "MIN_PASS", "MAX_FRAMES", "OPEN_LOOP", "TUNED"}
TUNED_NAME = re.compile(r"[A-Z][A-Z0-9_]*")


class GuideHeader:
    def __init__(self, path, level, name, blueprint, target, min_pass, max_frames, open_loop=False,
                 sha256=None, logic_sha256=None, print_lines=()):
        self.path = path
        self.level = level
        self.name = name
        self.blueprint = blueprint
        self.target = target
        self.min_pass = min_pass
        self.max_frames = max_frames
        self.open_loop = open_loop
        self.sha256 = sha256
        self.logic_sha256 = logic_sha256
        self.print_lines = tuple(print_lines)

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


def numbers_in(node, documentation=()):
    """The numbers below an AST node: numeric constants (not True and False)
    and the digit runs of string and bytes literals other than documentation
    (docstrings and TUNED reasons)."""
    count = 0
    for item in ast.walk(node):
        if not isinstance(item, ast.Constant) or item in documentation:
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


def tuned_reason_nodes(tree):
    """The one-line reasons of a TUNED header: they are notes, not behaviour."""
    found = set()
    for node in tree.body:
        if (isinstance(node, ast.Assign) and len(node.targets) == 1 and isinstance(node.targets[0], ast.Name)
                and node.targets[0].id == "TUNED" and isinstance(node.value, ast.Dict)):
            for value in node.value.values:
                if isinstance(value, ast.Constant) and isinstance(value.value, str):
                    found.add(value)
    return found


def documentation_nodes(tree):
    """Docstrings and the one-line reasons of TUNED: they are notes, not geometry."""
    return docstring_nodes(tree) | tuned_reason_nodes(tree)


def module_constants(tree):
    """The module-level names assigned a literal value, by name."""
    found = {}
    for node in tree.body:
        if isinstance(node, ast.Assign) and len(node.targets) == 1 and isinstance(node.targets[0], ast.Name):
            try:
                found[node.targets[0].id] = ast.literal_eval(node.value)
            except (ValueError, TypeError):
                pass
    return found


def print_calls(tree):
    """The lines that use print: a delivered guide sends its evidence in the report.

    Any reference counts, not only a call, so `p = print` does not slip past
    the deliverable check."""
    return sorted({node.lineno for node in ast.walk(tree) if isinstance(node, ast.Name) and node.id == "print"})


def logic_sha256(tree):
    """The SHA-256 of the guide logic: the AST without docstrings, comments or prints.

    Comments are not in the AST. Formatting-only print calls are replaced by
    None, so adding, removing or rewording debugging output leaves the digest
    alone and `rs_sim.py guides` can tell that a revision needs no acceptance.
    A print whose arguments call something is work (for example an action
    hidden in a print), so it stays in the digest. A TUNED reason is
    documentation too: its wording does not change the digest, only the named
    constants do."""
    tree = copy.deepcopy(tree)
    documentation = documentation_nodes(tree)
    tuned_reasons = tuned_reason_nodes(tree)

    def formatting_print(node):
        """A print that only formats values: no call inside its arguments."""
        if not (isinstance(node, ast.Call) and isinstance(node.func, ast.Name) and node.func.id == "print"):
            return False
        arguments = list(node.args) + [keyword.value for keyword in node.keywords]
        return not any(isinstance(item, ast.Call) for argument in arguments for item in ast.walk(argument))

    class Strip(ast.NodeTransformer):
        def visit_Expr(self, node):
            if isinstance(node.value, ast.Constant) and node.value in documentation:
                return None
            if formatting_print(node.value):
                return None
            return self.generic_visit(node)

        def visit_Constant(self, node):
            if node in tuned_reasons:
                return ast.copy_location(ast.Constant(value=""), node)
            return node

        def visit_Call(self, node):
            self.generic_visit(node)
            if formatting_print(node):
                return ast.copy_location(ast.Constant(value=None), node)
            return node

    tree = Strip().visit(tree)
    dump = ast.dump(tree, annotate_fields=True, include_attributes=False)
    return hashlib.sha256(dump.encode("utf-8")).hexdigest()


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
    extra_headers = []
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
                # TUNED names its constants; anything else upper-case is a
                # header that does not exist.
                extra_headers.append((name_, node))
            elif name_ in values:
                problems.append(f"{rel}:{node.lineno}: {name_} is set twice")
            else:
                try:
                    values[name_] = ast.literal_eval(node.value)
                except (ValueError, TypeError):
                    problems.append(f"{rel}:{node.lineno}: {name_} must be a literal")
        elif isinstance(node, ast.FunctionDef) and node.name == "play":
            play = node
    tuned = values.get("TUNED", {})
    tuned_names = set(tuned) if isinstance(tuned, dict) else set()
    for name_, node in extra_headers:
        if name_ not in tuned_names:
            problems.append(f"{rel}:{node.lineno}: unknown header {name_}; headers are {', '.join(sorted(NAMES))}")
    documentation = documentation_nodes(tree)
    module_numbers = sum(numbers_in(node.value, documentation) for node in tree.body
                         if isinstance(node, (ast.Assign, ast.AnnAssign, ast.AugAssign)) and node.value is not None)
    file_numbers = numbers_in(tree, documentation)
    if file_numbers > MAX_FILE_NUMBERS:
        problems.append(f"{rel}: the guide holds {file_numbers} numbers (at most {MAX_FILE_NUMBERS}); "
                        "tables built up piece by piece are tables too")
    if module_numbers > MAX_MODULE_NUMBERS:
        problems.append(f"{rel}: module-level constants hold {module_numbers} numbers (at most {MAX_MODULE_NUMBERS}); "
                        "read the level from sim.state instead of copying it")
    for node in ast.walk(tree):
        literal = isinstance(node, (ast.List, ast.Tuple, ast.Set, ast.Dict)) or (
            isinstance(node, ast.Constant) and isinstance(node.value, (str, bytes)) and node not in documentation)
        if literal and numbers_in(node, documentation) > MAX_LITERAL_NUMBERS:
            problems.append(f"{rel}:{node.lineno}: a literal with {numbers_in(node, documentation)} numbers (at most {MAX_LITERAL_NUMBERS}); "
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
    if "TUNED" in values:
        tuned = values["TUNED"]
        if not isinstance(tuned, dict):
            problems.append(f"{rel}: TUNED must be a dict of constant names to one-line reasons")
        else:
            constants = module_constants(tree)
            for constant, reason in tuned.items():
                if not isinstance(constant, str) or not TUNED_NAME.fullmatch(constant):
                    problems.append(f"{rel}: TUNED names {constant!r}; a tuned constant is an upper-case module constant")
                    continue
                if not isinstance(reason, str) or not reason.strip() or "\n" in reason or "\r" in reason:
                    problems.append(f"{rel}: TUNED[{constant!r}] needs a one-line reason")
                if type(constants.get(constant)) not in (int, float):
                    problems.append(f"{rel}: TUNED names {constant}, but {constant} is not a module-level number")
    if play is None:
        problems.append(f"{rel}: define play(sim)")
    elif len(play.args.args) != 1 or play.args.vararg or play.args.kwarg or play.args.kwonlyargs:
        problems.append(f"{rel}:{play.lineno}: play takes exactly one argument, the Sim")
    if problems:
        return None, problems
    return GuideHeader(rel, level, name, blueprint, target, min_pass, max_frames, open_loop,
                       sha256=hashlib.sha256(source.encode("utf-8")).hexdigest(),
                       logic_sha256=logic_sha256(tree), print_lines=print_calls(tree)), []


def check_all(root):
    """Problems in every guide header, for tools/check.py."""
    problems = []
    for path in find_guides(root):
        _, found = read_header(path, root)
        problems += found
    return problems
