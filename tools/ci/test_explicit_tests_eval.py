"""Tests of tools/ci/explicit-tests.eval against Unity's own NUnit.

The eval body the local Unity check sends to the integration Editor is
compiled, as a method, with the Roslyn compiler Unity ships, and run on the
.NET runtime Unity ships, next to the nunit.framework.dll of the Unity test
framework (from a Library/PackageCache of this checkout or another worktree
of it) and a test assembly with every shape of [Explicit] test that test
list may not mark: a whole fixture, a method of a parameterised fixture, a
generic fixture, a fixture with a nested class, and a TestName. Its answer
is read as the check reads it (unity_test_plan.py --explicit-answer). The
Editor runs the eval on Mono, not .NET, but the builder and the reflection
are the same NUnit code. Skipped where Unity or that NUnit is not installed
(the GitHub runners): the local check's own run is then the first test.
"""

import glob
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
EVAL = os.path.join(HERE, "explicit-tests.eval")
PLAN = os.path.join(HERE, "unity_test_plan.py")

FIXTURES = r"""
using System;
using NUnit.Framework;

namespace Shapes
{
    public class Plain
    {
        [Test] public void A() { }
        [Test, Explicit] public void Marked() { }
    }

    [Explicit]
    public class Whole
    {
        [Test] public void A() { }
        [TestCase(1)] [TestCase(2)] public void Cases(int x) { }
        [TestCase(3, TestName = "CustomName")] public void Named(int x) { }
    }

    [TestFixture(1)]
    [TestFixture(2)]
    public class Parameterised
    {
        public Parameterised(int x) { }
        [Test] public void Normal() { }
        [Test, Explicit] public void Marked() { }
    }

    [Explicit]
    public class Outer
    {
        [Test] public void A() { }

        public class Inner
        {
            [Test] public void B() { }
        }
    }

    [Explicit]
    [TestFixture(typeof(int))]
    public class Generic<T>
    {
        [Test] public void A() { }
    }

    // Throws when read outside NUnit's builder, which handles its own
    // failures (it builds such a fixture as not runnable): here the eval's
    // own reading of a test fails, as a type it cannot load would.
    public class Boom : Attribute
    {
        public Boom()
        {
            if (!new System.Diagnostics.StackTrace().ToString().Contains("NUnit.Framework"))
                throw new InvalidOperationException("boom");
        }
    }

    [Boom]
    public class Broken
    {
        [Test] public void A() { }
    }
}
"""

PROBE = """public static class Probe
{
    public static object Run()
    {
#line 1 "explicit-tests.eval"
%s
#line default
    }

    public static int Main(string[] args)
    {
        System.Reflection.Assembly.LoadFrom(args[0]);
        System.Console.Write(Run());
        return 0;
    }
}
"""


def unity_dotnet():
    with open(os.path.join(ROOT, "ProjectSettings", "ProjectVersion.txt"), encoding="utf-8") as f:
        version = re.search(r"^m_EditorVersion:\s*(\S+)", f.read(), re.MULTILINE).group(1)
    sdk = "/Applications/Unity/Hub/Editor/%s/Unity.app/Contents/Resources/Scripting/DotNetSdk" % version
    compilers = sorted(glob.glob(os.path.join(sdk, "sdk", "*", "Roslyn", "bincore", "csc.dll")))
    refs = sorted(glob.glob(os.path.join(sdk, "packs", "Microsoft.NETCore.App.Ref", "*", "ref", "net*")))
    runtimes = sorted(glob.glob(os.path.join(sdk, "shared", "Microsoft.NETCore.App", "*")))
    if not (os.path.isfile(os.path.join(sdk, "dotnet")) and compilers and refs and runtimes):
        return None
    return os.path.join(sdk, "dotnet"), compilers[-1], refs[-1], os.path.basename(runtimes[-1])


def unity_nunit():
    worktrees = [ROOT]
    listing = subprocess.run(["git", "-C", ROOT, "worktree", "list", "--porcelain"], capture_output=True, text=True)
    worktrees += [line[len("worktree "):] for line in listing.stdout.splitlines() if line.startswith("worktree ")]
    for worktree in worktrees:
        found = sorted(glob.glob(os.path.join(worktree, "Library", "PackageCache", "com.unity.ext.nunit@*",
                                              "net*", "unity-custom", "nunit.framework.dll")))
        if found:
            return found[-1]
    return None


class ExplicitTestsEvalTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        tools, nunit = unity_dotnet(), unity_nunit()
        if tools is None or nunit is None:
            raise unittest.SkipTest("Unity's .NET SDK or the Unity test framework's NUnit is not installed here")
        dotnet, csc, refs, runtime = tools
        cls.root = tempfile.mkdtemp(prefix="rs-explicit-eval-test-")
        shutil.copy(nunit, cls.root)
        references = sorted(glob.glob(os.path.join(refs, "*.dll")))

        def compile_(name, source, target, *extra):
            path = os.path.join(cls.root, name + ".cs")
            with open(path, "w", encoding="utf-8") as f:
                f.write(source)
            rsp = os.path.join(cls.root, name + ".rsp")
            with open(rsp, "w", encoding="utf-8") as f:
                f.write("\n".join(['-r:"%s"' % r for r in references + list(extra)]))
            result = subprocess.run([dotnet, "exec", csc, "/nologo", "/nostdlib", "/noconfig", "/nowarn:1701,1702",
                                     "/target:" + target, "/out:" + os.path.join(cls.root, name + ".dll"), "@" + rsp, path],
                                    capture_output=True, text=True, timeout=300)
            if result.returncode != 0:
                raise AssertionError("%s did not compile:\n%s" % (name, result.stdout + result.stderr))

        with open(EVAL, encoding="utf-8") as f:
            body = f.read()
        compile_("Fixtures", FIXTURES, "library", os.path.join(cls.root, "nunit.framework.dll"))
        compile_("Probe", PROBE % body, "exe")
        with open(os.path.join(cls.root, "Probe.runtimeconfig.json"), "w", encoding="utf-8") as f:
            f.write('{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"%s"}}}' % runtime)
        run = subprocess.run([dotnet, os.path.join(cls.root, "Probe.dll"), os.path.join(cls.root, "Fixtures.dll")],
                             capture_output=True, text=True, timeout=300)
        if run.returncode != 0:
            raise AssertionError("the eval failed:\n%s" % (run.stdout + run.stderr))
        cls.output = run.stdout
        read = subprocess.run([sys.executable, "-I", PLAN, "--explicit-answer"], input=run.stdout,
                              capture_output=True, text=True, timeout=30)
        cls.read = read
        cls.names = set(read.stdout.splitlines())

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.root, True)

    def test_the_answer_is_complete(self):
        self.assertEqual(self.read.returncode, 0, self.read.stderr)

    def test_every_shape_of_explicit_test_is_named_exactly(self):
        # Names as NUnit builds them, the ones `test list` reports.
        for name in ("Shapes.Plain.Marked", "Shapes.Whole.A", "Shapes.Whole.Cases(1)", "Shapes.Whole.Cases(2)",
                     "Shapes.Whole.CustomName", "Shapes.Parameterised(1).Marked", "Shapes.Parameterised(2).Marked",
                     "Shapes.Outer.A", "Shapes.Generic<Int32>.A"):
            with self.subTest(name=name):
                self.assertIn(name, self.names, sorted(self.names))

    def test_tests_that_run_are_not_named(self):
        # A nested class is a fixture of its own, not part of its outer
        # class's subtree: a run leaves it in, so it is not named either.
        for name in ("Shapes.Plain.A", "Shapes.Parameterised(1).Normal", "Shapes.Parameterised(2).Normal",
                     "Shapes.Outer+Inner.B", "Shapes.Broken.A"):
            with self.subTest(name=name):
                self.assertNotIn(name, self.names)

    def test_a_test_that_cannot_be_read_is_a_warning_not_a_failure(self):
        # DeepSeek's review of #354: one unreadable type must not fail the
        # answer, and so every check.
        self.assertIn("Shapes.Broken", self.read.stderr)
        self.assertIn("boom", self.read.stderr)
        # The other tests are still named.
        self.assertIn("Shapes.Whole.A", self.names)


if __name__ == "__main__":
    unittest.main()
