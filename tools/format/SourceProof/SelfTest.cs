using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SourceProof;

// Shows that each proof catches what it must catch and accepts what a
// whitespace pass may do. Every case is a small before/after pair.
internal static class SelfTest
{
	private const string Bom = "\uFEFF";

	private static readonly (string Name, string Before, string After, bool Allowed)[] TokenCases =
	{
		("re-indented code", "class C\n{\n    int x;\n}\n", "class C\n{\n\tint x;\n}\n", true),
		("spacing between tokens", "class C { int x = 1+2; }\n", "class C { int x = 1 + 2; }\n", true),
		("trailing whitespace after code", "class C { int x; }   \n", "class C { int x; }\n", true),
		("re-indented directive", "class C\n{\n    #region R\n    #endregion\n}\n", "class C\n{\n\t#region R\n\t#endregion\n}\n", true),
		("re-indented documentation comment", "class C\n{\n    /// <summary>x</summary>\n    int x;\n}\n", "class C\n{\n\t/// <summary>x</summary>\n\tint x;\n}\n", true),
		("space inside a string", "class C { string s = \"a  b\"; }\n", "class C { string s = \"a b\"; }\n", false),
		("space inside a verbatim string line", "class C { string s = @\"a\n    b\"; }\n", "class C { string s = @\"a\n\tb\"; }\n", false),
		("comment text", "class C { } // note\n", "class C { } //  note\n", false),
		("token in an inactive branch", "class C {\n#if NOPE\n int x = 1;\n#endif\n}\n", "class C {\n#if NOPE\n int x = 2;\n#endif\n}\n", false),
		("whitespace in an inactive branch", "class C {\n#if NOPE\n int x = 1;\n#endif\n}\n", "class C {\n#if NOPE\n\tint x  =  1;\n#endif\n}\n", false),
		("directive-like line of a verbatim string in an inactive branch",
			"class C {\n#if NOPE\n string s = @\"\n# region label\n\";\n#endif\n}\n",
			"class C {\n#if NOPE\n string s = @\"\n#region label\n\";\n#endif\n}\n", false),
		("indentation of a directive-like line of a verbatim string in an inactive branch",
			"class C {\n#if NOPE\n string s = @\"\n#region label\n#endregion\n\";\n#endif\n}\n",
			"class C {\n#if NOPE\n string s = @\"\n    #region label\n#endregion\n\";\n#endif\n}\n", false),
		("whitespace inside a directive", "class C {\n#if A || B\n#endif\n}\n", "class C {\n#if A||B\n#endif\n}\n", false),
		("whitespace inside a documentation comment", "class C\n{\n\t/// <param name = \"x\"/>\n\tvoid M(int x) { }\n}\n",
			"class C\n{\n\t/// <param name=\"x\"/>\n\tvoid M(int x) { }\n}\n", false),
		("line joined", "class C\n{\n\tint x;\n}\n", "class C {\n\tint x;\n}\n\n", false),
		("modifier added", "class C { void M() { } }\n", "class C { private void M() { } }\n", false),
		("BOM removed", Bom + "class C { }\n", "class C { }\n", false),
		("line ending changed", "class C\r\n{\r\n}\r\n", "class C\r\n{\n}\r\n", false),
	};

	// Cases for --allow-this-qualifier (the IDE0003 pass).
	private static readonly (string Name, string Before, string After, bool Allowed)[] ThisCases =
	{
		("this. dropped", "class C { int x; void M() { this.x = 1; this.M(); } }\n", "class C { int x; void M() { x = 1; M(); } }\n", true),
		("this. dropped and re-indented", "class C\n{\n    int x;\n    void M() { this.x = 1; }\n}\n", "class C\n{\n\tint x;\n\tvoid M() { x = 1; }\n}\n", true),
		("this. dropped around a comment", "class C { int x; void M() { this /* keep */ .x = 1; } }\n", "class C { int x; void M() { /* keep */ x = 1; } }\n", true),
		("this. dropped and the comment between changed", "class C { int x; void M() { this /* keep */ .x = 1; } }\n", "class C { int x; void M() { /* kept */ x = 1; } }\n", false),
		("this. dropped in an expression body", "class C { int x; int Y => this.x; }\n", "class C { int x; int Y => x; }\n", true),
		("this. dropped and another token changed", "class C { int x; void M() { this.x = 1; } }\n", "class C { int x; void M() { x = 2; } }\n", false),
		("this passed as an argument dropped", "class C { void M(C c) { M(this); } }\n", "class C { void M(C c) { M(); } }\n", false),
		("this. added", "class C { int x; void M() { x = 1; } }\n", "class C { int x; void M() { this.x = 1; } }\n", false),
		("base. dropped", "class C { public override string ToString() => base.ToString(); }\n", "class C { public override string ToString() => ToString(); }\n", false),
		("this. dropped and a line joined", "class C\n{\n\tint x;\n\tvoid M()\n\t{ this.x = 1; }\n}\n", "class C\n{\n\tint x;\n\tvoid M() { x = 1; }\n\n}\n", false),
	};

	// Cases for --allow-prefix base. --allow-prefix UnityEngine.Object. (the IDE0002 pass).
	private static readonly (string Name, string Before, string After, bool Allowed)[] QualifierCases =
	{
		("base. and UnityEngine.Object. dropped", "class C : UnityEngine.Object { int x; void M() { base.x = 1; UnityEngine.Object.Destroy(this); } }\n",
			"class C : UnityEngine.Object { int x; void M() { x = 1; Destroy(this); } }\n", true),
		("only UnityEngine. dropped", "class C { void M() { UnityEngine.Object.Destroy(null); } }\n", "class C { void M() { Object.Destroy(null); } }\n", false),
		("a namespace qualifier dropped", "class C { void M() { UnityEngine.Debug.Log(1); } }\n", "class C { void M() { Debug.Log(1); } }\n", false),
		("base. replaced by this.", "class C { int x; void M() { base.x = 1; } }\n", "class C { int x; void M() { this.x = 1; } }\n", false),
	};

	// Cases for --allow-delegate-assignment (the delegate pass).
	private static readonly (string Name, string Before, string After, bool Allowed)[] DelegateCases =
	{
		("Combine and Remove written as += and -=", "using System; class C { Action a; void M(Action h) { a = (Action)Delegate.Combine(a, h); a = (Action)Delegate.Remove(a, h); } }\n",
			"using System; class C { Action a; void M(Action h) { a += h; a -= h; } }\n", true),
		("handler spanning lines", "using System; class C { Action a; void M() { a = (Action)Delegate.Combine(a, new Action(delegate ()\n{\n})); } }\n",
			"using System; class C { Action a; void M() { a += new Action(delegate ()\n{\n}); } }\n", true),
		("a rewritten site inside a rewritten handler", "using System; class C { Action a, b; void M(Action h) { a = (Action)Delegate.Combine(a, new Action(delegate () { b = (Action)Delegate.Combine(b, h); })); } }\n",
			"using System; class C { Action a, b; void M(Action h) { a += new Action(delegate () { b += h; }); } }\n", true),
		("Combine written as -=", "using System; class C { Action a; void M(Action h) { a = (Action)Delegate.Combine(a, h); } }\n",
			"using System; class C { Action a; void M(Action h) { a -= h; } }\n", false),
		("saved delegate", "using System; class C { Action a; void M(Action h, Action b) { a = (Action)Delegate.Combine(b, h); } }\n",
			"using System; class C { Action a; void M(Action h, Action b) { a += h; } }\n", false),
		("handler changed", "using System; class C { Action a; void M(Action h, Action g) { a = (Action)Delegate.Combine(a, h); } }\n",
			"using System; class C { Action a; void M(Action h, Action g) { a += g; } }\n", false),
		("comment inside the call dropped", "using System; class C { Action a; void M(Action h) { a = (Action)Delegate.Combine(a /* x */, h); } }\n",
			"using System; class C { Action a; void M(Action h) { a += h; } }\n", false),
	};

	// Cases for --allow-local-renames with two mapped renames: C.M(): num → count
	// and int → number (a local written `@int`).
	private static readonly (string Name, string Before, string After, bool Allowed)[] RenameCases =
	{
		("the mapped local renamed", "class C { int M() { int num = 1; return num; } }\n", "class C { int M() { int count = 1; return count; } }\n", true),
		("the same name in another member", "class C { int M() { int num = 1; return num; } int N() { int num = 2; return num; } }\n",
			"class C { int M() { int count = 1; return count; } int N() { int count = 2; return count; } }\n", false),
		("another new name", "class C { int M() { int num = 1; return num; } }\n", "class C { int M() { int total = 1; return total; } }\n", false),
		("renamed in a comment too", "class C { int M() { int num = 1; return num; } // num\n}\n", "class C { int M() { int count = 1; return count; } // count\n}\n", false),
		("a verbatim local renamed (mapped as int)", "class C { int M() { int @int = 1; return @int; } }\n", "class C { int M() { int number = 1; return number; } }\n", true),
		("a verbatim spelling dropped outside the mapping", "class C { int M() { int @x = 1; return @x; } }\n", "class C { int M() { int x = 1; return x; } }\n", false),
		("renamed in a string too", "class C { string M() { int num = 1; return \"num\" + num; } }\n", "class C { string M() { int count = 1; return \"count\" + count; } }\n", false),
	};

	public static int Run()
	{
		var failures = 0;
		var options = TokenProof.Options(Array.Empty<string>());
		var groups = new (string Label, (string, string, string, bool)[] Cases, HashSet<string>? Prefixes)[]
		{
			("tokens", TokenCases, null),
			("tokens (this.)", ThisCases, new HashSet<string> { "this." }),
			("tokens (base., UnityEngine.Object.)", QualifierCases, new HashSet<string> { "base.", "UnityEngine.Object." }),
			("tokens (delegates)", DelegateCases, null),
			("tokens (local renames)", RenameCases, null),
		};
		foreach (var (label, cases, prefixes) in groups)
		{
			foreach (var (name, before, after, allowed) in cases)
			{
				var problem = TokenProof.Compare(Encoding.UTF8.GetBytes(before), Encoding.UTF8.GetBytes(after), options, new TokenProof.Stats(), prefixes,
					allowDelegates: cases == DelegateCases,
					renames: cases == RenameCases ? new[] { new FormatShared.Rename("Case.cs", "C.M()", "num", "count"), new FormatShared.Rename("Case.cs", "C.M()", "int", "number") } : null);
				var ok = allowed ? problem == null : problem != null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {label}: {name}: {(problem ?? "allowed")}");
				failures += ok ? 0 : 1;
			}
		}
		{
			// keep-only: drop UnityEngine.Object. but put back the namespace qualifier the fix also dropped.
			const string before = "class C { void M() { UnityEngine.Object.Destroy(null); UnityEngine.Debug.Log(1); } }\n";
			const string after = "class C { void M() { Object.Destroy(null); Debug.Log(1); } }\n";
			const string wanted = "class C { void M() { UnityEngine.Object.Destroy(null); UnityEngine.Debug.Log(1); } }\n";
			var removals = TokenProof.FindRemovals(before, after, options, out var problem);
			var result = removals == null ? problem : TokenProof.RemoveTokens(before, removals.Where(r => r.Prefix == "UnityEngine.Object."));
			var ok = result == wanted;
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} keep-only: unwanted qualifier drops are put back: {result?.TrimEnd()}");
			failures += ok ? 0 : 1;
		}
		failures += IlCases();
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}

	private static int IlCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
			const string library = "namespace N { public static class T { public static void M() { } } }";
			var a = Compile(directory, "A", library, runtime);
			var b = Compile(directory, "B", library, runtime);
			const string client = "class U { void X() { N.T.M(); } }";
			const string swapped = "extern alias LA; extern alias LB; class U { void W() { LA::N.T.M(); LB::N.T.M(); } void X() { {0}::N.T.M(); } void Y() { {1}::N.T.M(); } }";
			var aliased = new[] { a.WithAliases(new[] { "LA" }), b.WithAliases(new[] { "LB" }) };
			const string marshal = "using System.Runtime.InteropServices; static class P { [DllImport(\"x\")] static extern void F([MarshalAs(UnmanagedType.{0})] bool b); }";
			const string pinvoke = "using System.Runtime.InteropServices; static class P { [DllImport(\"x\", CharSet = CharSet.{0})] static extern void F(string s); }";
			var none = Array.Empty<MetadataReference>();
			const string captured = "using System; class L { Func<int> M() { int {0} = 1; return () => {0} + {1}; } }";
			const string hoisted = "using System.Collections.Generic; class L { IEnumerable<int> M() { int {0} = 1; yield return {0}; yield return {0}; } }";
			var cases = new (string Name, string Before, string After, MetadataReference[] BeforeRefs, MetadataReference[] AfterRefs, bool Allowed, bool LocalNames)[]
			{
				("same source built twice", client, client, new[] { a }, new[] { a }, true, false),
				("call moved to the same type in another assembly", client, client, new[] { a }, new[] { b }, false, false),
				("a renamed local", "class L { int M() { int num = 1; return num + 1; } }", "class L { int M() { int count = 1; return count + 1; } }", none, none, true, false),
				("a renamed captured local, names compared", captured.Replace("{0}", "num").Replace("{1}", "1"), captured.Replace("{0}", "count").Replace("{1}", "1"), none, none, false, false),
				("a renamed captured local, local names ignored", captured.Replace("{0}", "num").Replace("{1}", "1"), captured.Replace("{0}", "count").Replace("{1}", "1"), none, none, true, true),
				("a renamed captured local with another change, local names ignored", captured.Replace("{0}", "num").Replace("{1}", "1"), captured.Replace("{0}", "count").Replace("{1}", "2"), none, none, false, true),
				("a renamed iterator local, names compared", hoisted.Replace("{0}", "num"), hoisted.Replace("{0}", "count"), none, none, false, false),
				("a renamed iterator local, local names ignored", hoisted.Replace("{0}", "num"), hoisted.Replace("{0}", "count"), none, none, true, true),
				// Both assemblies are referenced in the same order (W uses A first),
				// so only the call operands in X and Y differ.
				("calls swapped between identical types in two assemblies", swapped.Replace("{0}", "LA").Replace("{1}", "LB"),
					swapped.Replace("{0}", "LB").Replace("{1}", "LA"), aliased, aliased, false, false),
				("MarshalAs I1 became Bool", marshal.Replace("{0}", "I1"), marshal.Replace("{0}", "Bool"), none, none, false, false),
				("P/Invoke CharSet changed", pinvoke.Replace("{0}", "Ansi"), pinvoke.Replace("{0}", "Unicode"), none, none, false, false),
				("string constant changed", "class S { string s = \"a b\"; }", "class S { string s = \"a  b\"; }", none, none, false, false),
			};
			var failures = 0;
			var index = 0;
			foreach (var (name, before, after, beforeRefs, afterRefs, allowed, localNames) in cases)
			{
				var folder = Path.Combine(directory, (index++).ToString());
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "Client", before, runtime.Concat(beforeRefs).ToList());
				Compile(Path.Combine(folder, "head"), "Client", after, runtime.Concat(afterRefs).ToList());
				var difference = IlProof.FirstDifference(
					IlProof.Dump(Path.Combine(folder, "base", "Client.dll"), search, localNames),
					IlProof.Dump(Path.Combine(folder, "head", "Client.dll"), search, localNames));
				var ok = allowed ? difference == null : difference != null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il: {name}: {(difference?.Replace("\n", " ") ?? "identical")}");
				failures += ok ? 0 : 1;
			}
			failures += MemberRenameCases(directory, runtime, search);
			failures += PathCases(directory, runtime, search);
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// The base side of a member rename is dumped with the mapping: the rename
	// alone is accepted, a rename the mapping does not list or any other
	// change is not.
	private static int MemberRenameCases(string directory, List<MetadataReference> runtime, List<string> search)
	{
		const string code = "public class W { public object {0} { get { return null; } set { } } public int {1}; } "
			+ "public class D : W { int M() { {0} = this.{0}; return {1} + {2}; } }";
		string Source(string property, string field, string constant) =>
			code.Replace("{0}", property).Replace("{1}", field).Replace("{2}", constant);
		var mapping = new List<FormatShared.MemberRename> { new("Client", "P:W.animation", "CachedAnimation") };
		var cases = new (string Name, string After, bool Allowed)[]
		{
			("a property renamed as mapped", Source("CachedAnimation", "count", "1"), true),
			("a property renamed as mapped, with another change", Source("CachedAnimation", "count", "2"), false),
			("a property renamed as mapped and a field renamed without a mapping", Source("CachedAnimation", "Count", "1"), false),
			("a property renamed differently than mapped", Source("Animation", "count", "1"), false),
		};
		var failures = 0;
		var index = 0;
		foreach (var (name, after, allowed) in cases)
		{
			var folder = Path.Combine(directory, "rename" + index++);
			Directory.CreateDirectory(Path.Combine(folder, "base"));
			Directory.CreateDirectory(Path.Combine(folder, "head"));
			Compile(Path.Combine(folder, "base"), "Client", Source("animation", "count", "1"), runtime);
			Compile(Path.Combine(folder, "head"), "Client", after, runtime);
			var difference = IlProof.FirstDifference(
				IlProof.Dump(Path.Combine(folder, "base", "Client.dll"), search, memberRenames: mapping),
				IlProof.Dump(Path.Combine(folder, "head", "Client.dll"), search));
			var ok = allowed ? difference == null : difference != null;
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il: {name}: {(difference?.Replace("\n", " ") ?? "identical")}");
			failures += ok ? 0 : 1;
		}
		var unmapped = IlProof.FirstDifference(
			IlProof.Dump(Path.Combine(directory, "rename0", "base", "Client.dll"), search),
			IlProof.Dump(Path.Combine(directory, "rename0", "head", "Client.dll"), search));
		var unmappedOk = unmapped != null;
		Console.WriteLine($"{(unmappedOk ? "ok  " : "FAIL")} il: a property renamed, compared without the mapping: {(unmapped?.Replace("\n", " ") ?? "identical")}");
		return failures + (unmappedOk ? 0 : 1);
	}

	// Control-flow rewrites (H4): the same effects on every path are accepted
	// whatever the jumps look like; a call moved, added or dropped on one path,
	// or a changed comparison, is not.
	private static int PathCases(string directory, List<MetadataReference> runtime, List<string> search)
	{
		const string stubs = "static class R { public static float Range(float a, float b) => a; } "
			+ "class A { public void Play(string s) { } public void Spawn(object o) { } } ";
		const string blinkGoto = stubs + "class C { A a; float t; int i; int[] times; void M() { if (t <= 0f) { switch (times[i]) { "
			+ "case 1: a.Play(\"Fast\"); t = 0.4f; goto L; case 2: a.Play(\"Slow\"); t = 0.9f; goto L; } "
			+ "a.Play(\"Normal\"); t = R.Range(3f, 6f); L: i++; if (i == times.Length) i = 0; } else { a.Play(\"Normal\"); } } }";
		const string blinkBreak = stubs + "class C { A a; float t; int i; int[] times; void M() { if (t <= 0f) { switch (times[i]) { "
			+ "case 1: a.Play(\"Fast\"); t = 0.4f; break; case 2: a.Play(\"Slow\"); t = 0.9f; break; "
			+ "default: a.Play(\"Normal\"); t = R.Range(3f, 6f); break; } i++; if (i == times.Length) i = 0; } else { a.Play(\"Normal\"); } } }";
		const string soundGoto = stubs + "class C { A a; object x, y; void M(string n) { object s = null; switch (n) { "
			+ "case \"one\": s = x; goto L; case \"two\": s = y; goto L; case \"fx\": a.Play(\"fx\"); goto L; } s = null; L: if (s != null) a.Spawn(s); } }";
		const string soundBreak = stubs + "class C { A a; object x, y; void M(string n) { object s = null; switch (n) { "
			+ "case \"one\": s = x; break; case \"two\": s = y; break; case \"fx\": a.Play(\"fx\"); break; } if (s != null) a.Spawn(s); } }";
		const string deltaGoto = "using System; using System.Collections; class C { static float dt; static IEnumerator M(float d, Action<float> f) { "
			+ "float left = d; for (;;) { yield return null; left -= dt; if (f == null) break; if (left <= 0f) f(0f); else f(left / d); "
			+ "if (left <= 0f) goto B; } yield break; B: yield break; } }";
		const string deltaBreak = "using System; using System.Collections; class C { static float dt; static IEnumerator M(float d, Action<float> f) { "
			+ "float left = d; for (;;) { yield return null; left -= dt; if (f == null) break; if (left <= 0f) { f(0f); break; } f(left / d); } } }";
		const string tailGoto = stubs + "enum S { None, Load, Wait } class C { A a; bool b; void M(S s) { switch (s) { case S.None: break; "
			+ "case S.Load: a.Play(\"load\"); goto L; case S.Wait: if (b) a.Play(\"retry\"); break; default: goto L; } a.Play(\"hide\"); L: b = s == S.Load; } }";
		const string tailIf = stubs + "enum S { None, Load, Wait } class C { A a; bool b; void M(S s) { switch (s) { case S.None: break; "
			+ "case S.Load: a.Play(\"load\"); break; case S.Wait: if (b) a.Play(\"retry\"); break; } "
			+ "if (s == S.None || s == S.Wait) a.Play(\"hide\"); b = s == S.Load; } }";
		// A method body over a small world of stubs; I wraps it in an iterator.
		const string world = "using System.Collections; static class U { public static void Bump(ref int v) { v++; } public static void Use(int v) { } "
			+ "public static void Use2(string a, string b) { } } struct S { public int V; public void Inc() { V++; } } "
			+ "class SA { public static int F; static SA() { } } class SB { public static int G; static SB() { } } "
			+ "class O { public int V; } class B { public int V; } ";
		static string W(string body) => world + "class C : B { new int V; int[] arr; O o1, o2; object o; void M(int a) { " + body + " } }";
		static string I(string body) => world + "class C { static int dt; static IEnumerator M() { " + body + " } }";
		var cases = new (string Name, string Before, string After, string Method, bool Allowed)[]
		{
			("a tail shared by two cases written as a check after the switch", tailGoto, tailIf, "C::M", true),
			("the check after the switch admitting another case", tailGoto, tailIf.Replace("s == S.None || s == S.Wait", "s != S.Load"), "C::M", false),
			("goto to the shared tail written as break and default", blinkGoto, blinkBreak, "C::M", true),
			("a dead store of the value a local already has dropped", soundGoto, soundBreak, "C::M", true),
			("an iterator's two exits merged and a repeated condition evaluated once", deltaGoto, deltaBreak, "C/<M>d__1::MoveNext", true),
			("a random draw moved before the call it followed", blinkGoto,
				blinkBreak.Replace("default: a.Play(\"Normal\"); t = R.Range(3f, 6f);", "default: t = R.Range(3f, 6f); a.Play(\"Normal\");"), "C::M", false),
			("a random draw added to one path", blinkGoto,
				blinkBreak.Replace("case 2: a.Play(\"Slow\"); t = 0.9f;", "case 2: a.Play(\"Slow\"); t = R.Range(0.9f, 0.9f);"), "C::M", false),
			("a case falling into the default", soundGoto, soundBreak.Replace("case \"fx\": a.Play(\"fx\"); break; }", "case \"fx\": a.Play(\"fx\"); s = x; break; }"), "C::M", false),
			("a comparison changed from <= to <", deltaGoto, deltaBreak.Replace("if (left <= 0f) { f(0f); break; }", "if (left < 0f) { f(0f); break; }"), "C/<M>d__1::MoveNext", false),
			("the callback no longer called on the last frame", deltaGoto, deltaBreak.Replace("{ f(0f); break; }", "{ break; }"), "C/<M>d__1::MoveNext", false),
			// The counterexamples of the GPT review of #104: each pair behaves
			// differently and must not be the same paths.
			("a different value passed by ref", W("int x = 1; U.Bump(ref x); U.Use(x);"), W("int x = 2; U.Bump(ref x); U.Use(x);"), "C::M", false),
			("a value read before a ref call used after it", W("int x = 1; U.Bump(ref x); U.Use(x);"), W("int x = 1; U.Bump(ref x); U.Use(1);"), "C::M", false),
			("an argument read after it was assigned", W("a = a + 1; U.Use(a);"), W("int b = a; a = a + 1; U.Use(b);"), "C::M", false),
			("a struct changed by its own method", W("S s = default; s.Inc(); U.Use(s.V);"), W("S s = default; s.Inc(); U.Use(0);"), "C::M", false),
			("a struct method called on a different value", W("S s = default; S t = default; t.Inc(); s = t; s.Inc();"), W("S s = default; S t = default; t.Inc(); s.Inc();"), "C::M", false),
			("an iterator local changed through ref", I("int x = 0; U.Bump(ref x); yield return x;"), I("int x = 0; U.Bump(ref x); yield return 0;"), "C/<M>d__1::MoveNext", false),
			("an array access and a division swapped", W("int p = arr[0]; int q = 10 / a; U.Use(p + q);"), W("int q = 10 / a; int p = arr[0]; U.Use(p + q);"), "C::M", false),
			("field reads through two objects swapped", W("int p = o1.V; int q = o2.V; U.Use(p + q);"), W("int q = o2.V; int p = o1.V; U.Use(p + q);"), "C::M", false),
			("static fields of two types with static constructors read in another order", W("int p = SA.F; int q = SB.G; U.Use(p + q);"), W("int q = SB.G; int p = SA.F; U.Use(p + q);"), "C::M", false),
			("a cast and a call swapped", W("var t = (string)o; U.Use(1); U.Use2(t, t);"), W("U.Use(1); var t = (string)o; U.Use2(t, t);"), "C::M", false),
			("a loop, even an unchanged one", W("for (int i = 0; i < a; i++) U.Use(i);"), W("for (int i = 0; i < a; i++) U.Use(i);"), "C::M", false),
			("a hidden base class field read instead of the derived one", W("U.Use(((B)this).V);"), W("U.Use(this.V);"), "C::M", false),
			("string arguments split differently", W("U.Use2(\"a\\\", \\\"b\", \"c\");"), W("U.Use2(\"a\", \"b\\\", \\\"c\");"), "C::M", false),
		};
		var failures = 0;
		var index = 0;
		foreach (var (name, before, after, method, allowed) in cases)
		{
			var folder = Path.Combine(directory, "paths" + index++);
			Directory.CreateDirectory(Path.Combine(folder, "base"));
			Directory.CreateDirectory(Path.Combine(folder, "head"));
			Compile(Path.Combine(folder, "base"), "Client", before, runtime);
			Compile(Path.Combine(folder, "head"), "Client", after, runtime);
			string verdict;
			bool ok;
			try
			{
				var difference = PathProof.Compare(
					PathProof.Paths(Path.Combine(folder, "base", "Client.dll"), method, search),
					PathProof.Paths(Path.Combine(folder, "head", "Client.dll"), method, search));
				ok = allowed ? difference == null : difference != null;
				verdict = difference?.Replace("\n", " ") ?? "same paths";
			}
			catch (Exception e) when (e is ArgumentException or NotSupportedException or InvalidOperationException)
			{
				ok = false;
				verdict = e.Message;
			}
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} paths: {name}: {(verdict.Length > 300 ? verdict[..300] + "..." : verdict)}");
			failures += ok ? 0 : 1;
		}
		return failures;
	}

	private static MetadataReference Compile(string directory, string name, string source, List<MetadataReference> references)
	{
		var compilation = CSharpCompilation.Create(name,
			new[] { CSharpSyntaxTree.ParseText(source) },
			references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
		var path = Path.Combine(directory, name + ".dll");
		var result = compilation.Emit(path);
		if (!result.Success)
			throw new InvalidOperationException($"self-test source {name} does not compile: {string.Join("; ", result.Diagnostics)}");
		return MetadataReference.CreateFromFile(path);
	}
}
