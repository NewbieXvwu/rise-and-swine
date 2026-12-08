"""The tools/ci tests look up only their own processes by command line.

`pgrep -f` and `pkill -f` match every process on the machine, and several
checkouts run tools/check.py at once: a fixed pattern such as "sleep 66.5"
finds the same test's stand-in in another checkout (12-09: 24 of 24 runs
failed with eight at once). So the pattern of every such call must carry
the test's own tag: an expression that names `self.tag` or "FAKE_TAG",
calls a function of the module that returns one, or is a parameter that
every caller in the module fills with one.

The calls are found in the tests' syntax trees: a list or tuple whose first
item is "pgrep" or "pkill" and that has an -f flag (alone or among others,
such as -fl). A command line built some other way (a string given to a
shell) is not seen.
"""

import ast
import glob
import os
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = ("pgrep", "pkill")


def _constant(node):
    return node.value if isinstance(node, ast.Constant) and isinstance(node.value, str) else None


def _matches_command_lines(flag):
    return flag.startswith("-") and not flag.startswith("--") and "f" in flag[1:]


def _lookups(tree):
    """(command, pattern) for each pgrep -f or pkill -f command in the tree,
    wherever the list stands (a call's argument, a keyword, a variable); the
    pattern, pgrep's last argument, is None when the command names none. An
    option's value (-P 123) does not hide an -f after it."""
    found = []
    for node in ast.walk(tree):
        if not isinstance(node, (ast.List, ast.Tuple)):
            continue
        items = node.elts
        if not items or _constant(items[0]) not in TOOLS:
            continue
        flags = [_constant(item) for item in items[1:] if (_constant(item) or "").startswith("-")]
        if any(_matches_command_lines(flag) for flag in flags):
            last = items[-1] if len(items) > 1 else None
            found.append((node, None if last is None or (_constant(last) or "").startswith("-") else last))
    return found


class _Module:
    def __init__(self, tree):
        self.tree = tree
        self.functions = {}
        self.parents = {}
        for node in ast.walk(tree):
            for child in ast.iter_child_nodes(node):
                self.parents[child] = node
            if isinstance(node, (ast.FunctionDef, ast.AsyncFunctionDef)):
                self.functions.setdefault(node.name, []).append(node)

    def enclosing_function(self, node):
        while node in self.parents:
            node = self.parents[node]
            if isinstance(node, (ast.FunctionDef, ast.AsyncFunctionDef)):
                return node
        return None

    @staticmethod
    def called_name(call):
        """The name of a call to `f(...)` or `self.f(...)`, else None."""
        if isinstance(call.func, ast.Name):
            return call.func.id
        if isinstance(call.func, ast.Attribute) and isinstance(call.func.value, ast.Name) and call.func.value.id == "self":
            return call.func.attr
        return None

    def calls_of(self, name):
        return [node for node in ast.walk(self.tree)
                if isinstance(node, ast.Call) and self.called_name(node) == name]

    def tagged(self, node, seen=frozenset()):
        """Whether the expression carries the test's tag."""
        for part in ast.walk(node):
            if isinstance(part, ast.Attribute) and part.attr == "tag" and isinstance(part.value, ast.Name) \
                    and part.value.id == "self":
                return True
            if _constant(part) is not None and "FAKE_TAG" in _constant(part):
                return True
        if isinstance(node, ast.Call):
            name = self.called_name(node)
            if name in self.functions and name not in seen:
                returns = [r.value for f in self.functions[name] for r in ast.walk(f)
                           if isinstance(r, ast.Return) and r.value is not None]
                return bool(returns) and all(self.tagged(r, seen | {name}) for r in returns)
            return False
        if isinstance(node, ast.Name):
            return self.tagged_parameter(node, seen)
        return False

    def tagged_parameter(self, name, seen):
        """A parameter of the enclosing function that every call in the
        module fills with a tagged expression (its default counts where a
        call leaves it out)."""
        function = self.enclosing_function(name)
        if function is None or function.name in seen:
            return False
        arguments = function.args
        positional = [a.arg for a in arguments.posonlyargs + arguments.args]
        if name.id not in positional + [a.arg for a in arguments.kwonlyargs]:
            return False
        default = None
        if name.id in positional:
            index = positional.index(name.id)
            first_default = len(positional) - len(arguments.defaults)
            if index >= first_default:
                default = arguments.defaults[index - first_default]
        else:
            default = arguments.kw_defaults[[a.arg for a in arguments.kwonlyargs].index(name.id)]
        calls = self.calls_of(function.name)
        if not calls:
            return False
        for call in calls:
            value = next((k.value for k in call.keywords if k.arg == name.id), None)
            if value is None and name.id in positional:
                # A call as self.f(...) does not pass self.
                index = positional.index(name.id) - (1 if positional[:1] == ["self"] else 0)
                if 0 <= index < len(call.args):
                    value = call.args[index]
            value = value if value is not None else default
            if value is None:
                return False
            if not self.tagged(value, seen | {function.name}):
                return False
        return True


def untagged_lookups(source, filename="<test>"):
    """(line, text) of each pgrep -f or pkill -f command whose pattern does not
    carry the test's tag."""
    tree = ast.parse(source, filename)
    module = _Module(tree)
    problems = []
    for command, pattern in _lookups(tree):
        if pattern is None or not module.tagged(pattern):
            problems.append((command.lineno, ast.get_source_segment(source, command) or ""))
    return problems


class UntaggedLookupTests(unittest.TestCase):
    def assert_flagged(self, source, count=1):
        self.assertEqual(len(untagged_lookups(source)), count, untagged_lookups(source))

    def test_a_fixed_pattern_is_flagged(self):
        self.assert_flagged('subprocess.run(["pgrep", "-f", "sleep 66.5"])')
        self.assert_flagged('subprocess.run(["pkill", "-f", "sleep 66.5"])')
        self.assert_flagged('subprocess.run(("pgrep", "-fl", "sleep 66.5"))')
        self.assert_flagged('subprocess.run(["pgrep", "-f"])')

    def test_a_command_list_is_found_wherever_it_stands(self):
        self.assert_flagged('command = ["pgrep", "-f", "sleep 66.5"]\nsubprocess.run(command)')
        self.assert_flagged('subprocess.run(args=["pgrep", "-f", "sleep 66.5"])')
        self.assert_flagged('subprocess.run(["pgrep", "-P", "1", "-f", "sleep 66.5"])')

    def test_lookups_by_parent_or_name_are_not_this_rule(self):
        self.assert_flagged('subprocess.run(["pgrep", "-P", str(pid)])', 0)
        self.assert_flagged('subprocess.run(["pgrep", "sleep"])', 0)

    def test_a_pattern_with_the_tag_passes(self):
        self.assert_flagged('class T:\n    def f(self):\n        subprocess.run(["pgrep", "-f", f"sleep 1{self.tag}"])', 0)
        self.assert_flagged('class T:\n    def f(self):\n        subprocess.run(["pgrep", "-f", "sleep 1" + self.env["FAKE_TAG"]])', 0)

    def test_a_helper_that_returns_the_tag_passes(self):
        source = ('class T:\n'
                  '    def sleep(self, seconds):\n'
                  '        return "sleep %s%s" % (seconds, self.env["FAKE_TAG"])\n'
                  '    def f(self):\n'
                  '        subprocess.run(["pgrep", "-f", self.sleep("66.5")])\n')
        self.assert_flagged(source, 0)

    def test_a_helper_that_returns_a_fixed_text_is_flagged(self):
        source = ('class T:\n'
                  '    def sleep(self, seconds):\n'
                  '        return "sleep %s" % seconds\n'
                  '    def f(self):\n'
                  '        subprocess.run(["pgrep", "-f", self.sleep("66.5")])\n')
        self.assert_flagged(source)

    def test_a_parameter_counts_by_what_every_caller_passes(self):
        helper = ('class T:\n'
                  '    def sleep(self, seconds):\n'
                  '        return f"sleep {seconds}{self.tag}"\n'
                  '    def running(self, pattern, wait=False):\n'
                  '        return subprocess.run(["pgrep", "-f", pattern]).returncode == 0\n')
        self.assert_flagged(helper + '    def f(self):\n        self.running(self.sleep("1"))\n'
                            '        self.running(pattern=self.sleep("2"))\n', 0)
        self.assert_flagged(helper + '    def f(self):\n        self.running(self.sleep("1"))\n'
                            '        self.running("sleep 2")\n')
        self.assert_flagged(helper)

    def test_a_parameter_passed_on_is_followed(self):
        source = ('class T:\n'
                  '    def gone(self, pattern):\n'
                  '        return subprocess.run(["pgrep", "-f", pattern]).returncode != 0\n'
                  '    def assert_gone(self, pattern):\n'
                  '        assert self.gone(pattern)\n'
                  '    def f(self):\n'
                  '        self.assert_gone(f"sleep 1{self.tag}")\n')
        self.assert_flagged(source, 0)
        self.assert_flagged(source.replace('f"sleep 1{self.tag}"', '"sleep 1"'))

    def test_the_tools_ci_tests_look_up_only_their_own_processes(self):
        problems = []
        for path in sorted(glob.glob(os.path.join(HERE, "test_*.py"))):
            with open(path, encoding="utf-8") as f:
                source = f.read()
            problems += [f"{os.path.basename(path)}:{line}: {text}"
                         for line, text in untagged_lookups(source, path)]
        self.assertEqual(problems, [], "pgrep -f / pkill -f without the test's tag (FAKE_TAG)")


if __name__ == "__main__":
    unittest.main()
