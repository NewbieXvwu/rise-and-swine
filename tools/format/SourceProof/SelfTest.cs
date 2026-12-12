using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SourceProof;

// Shows that each proof catches what it must catch and accepts what a
// whitespace pass may do. Every case is a small before/after pair.
internal static partial class SelfTest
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

	// Cases for --allow-member-renames with the mapping C.num → count, C.Get → Read.
	private static readonly (string Name, string Before, string After, bool Allowed)[] MemberRenameCases =
	{
		("the mapped field renamed where it is declared and used", "class C { int num; int M() { return num + this.num; } }\n",
			"class C { int count; int M() { return count + this.count; } }\n", true),
		("renamed in another file's member access", "class D { int M(C c) { return c.num; } }\n", "class D { int M(C c) { return c.count; } }\n", true),
		("another new name", "class C { int num; int M() { return num; } }\n", "class C { int total; int M() { return total; } }\n", false),
		("renamed in a comment too", "class C { int num; } // num\n", "class C { int count; } // count\n", false),
		("renamed in a string too", "class C { int num; string M() { return \"num\"; } }\n", "class C { int count; string M() { return \"count\"; } }\n", false),
		("a line added", "class C { int num; }\n", "class C { int count; }\n\n", false),
		("a cref renamed", "class C\n{\n\t/// <summary>See <see cref=\"Get\"/> and <see cref=\"C.num\"/>.</summary>\n\tint Get() => 1;\n}\n",
			"class C\n{\n\t/// <summary>See <see cref=\"Read\"/> and <see cref=\"C.count\"/>.</summary>\n\tint Read() => 1;\n}\n", true),
		("a cref renamed and its text changed", "class C\n{\n\t/// <summary>See <see cref=\"Get\"/>.</summary>\n\tint Get() => 1;\n}\n",
			"class C\n{\n\t/// <summary>Use <see cref=\"Read\"/>.</summary>\n\tint Read() => 1;\n}\n", false),
		("the name renamed in a documentation comment's text", "class C\n{\n\t/// <summary>Get it.</summary>\n\tint Get() => 1;\n}\n",
			"class C\n{\n\t/// <summary>Read it.</summary>\n\tint Read() => 1;\n}\n", false),
	};

	// Cases for --allow-member-renames with attributes: C.num → count, C.speed →
	// velocity with [FormerlySerializedAs("speed")], C.m_limit → Limit with
	// [LevelDataName("m_limit")].
	private const string Fields = "using UnityEngine;\nclass C\n{\n\t[SerializeField]\n\tprivate float speed;\n\tpublic float m_limit;\n\tint num;\n}\n";
	private const string Renamed = "using UnityEngine;\nusing UnityEngine.Serialization;\nclass C\n{\n\t[FormerlySerializedAs(\"speed\")]\n\t[SerializeField]\n\tprivate float velocity;\n"
		+ "\t[LevelDataName(\"m_limit\")]\n\tpublic float Limit;\n\tint count;\n}\n";

	private static readonly (string Name, string Before, string After, bool Allowed)[] AttributeCases =
	{
		("the requested attributes and the using inserted on lines of their own", Fields, Renamed, true),
		("the using already there", Fields.Replace("using UnityEngine;\n", "using UnityEngine;\nusing UnityEngine.Serialization;\n"), Renamed, true),
		("a qualified attribute name without the using", Fields,
			Renamed.Replace("using UnityEngine.Serialization;\n", "").Replace("[FormerlySerializedAs(", "[UnityEngine.Serialization.FormerlySerializedAsAttribute("), true),
		("an attribute added to an existing list", Fields,
			Renamed.Replace("\t[FormerlySerializedAs(\"speed\")]\n\t[SerializeField]", "\t[SerializeField, FormerlySerializedAs(\"speed\")]"), false),
		("an attribute on the declaration's line", Fields,
			Renamed.Replace("\t[LevelDataName(\"m_limit\")]\n\tpublic float Limit;", "\t[LevelDataName(\"m_limit\")] public float Limit;\n"), false),
		("a requested attribute missing", Fields, Renamed.Replace("\t[LevelDataName(\"m_limit\")]\n", ""), false),
		("a requested attribute with another name", Fields, Renamed.Replace("(\"speed\")", "(\"velocity\")"), false),
		("an attribute nobody asked for", Fields, Renamed.Replace("\tint count;", "\t[System.NonSerialized]\n\tint count;"), false),
		("the LevelDataName using inserted", Fields, "using RiseAndSwine.Core;\n" + Renamed, true),
		("the LevelDataName using already there", "using RiseAndSwine.Core;\n" + Fields, "using RiseAndSwine.Core;\n" + Renamed, true),
		("a using of another RiseAndSwine namespace inserted", Fields, "using RiseAndSwine.Levels;\n" + Renamed, false),
		("another using inserted", Fields, Renamed.Replace("using UnityEngine.Serialization;\n", "using UnityEngine.Serialization;\nusing System;\n"), false),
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
		var memberMapping = new[] { new FormatShared.MemberRename("Case", "F:C.num", "count"), new FormatShared.MemberRename("Case", "M:C.Get", "Read") };
		var attributeMapping = new[]
		{
			memberMapping[0],
			new FormatShared.MemberRename("Case", "F:C.speed", "velocity", FormerlySerializedAs: true),
			new FormatShared.MemberRename("Case", "F:C.m_limit", "Limit", LevelDataName: true),
		};
		foreach (var (label, cases, mapping) in new[] { ("tokens (member renames)", MemberRenameCases, memberMapping), ("tokens (member renames with attributes)", AttributeCases, attributeMapping) })
		{
			foreach (var (name, before, after, allowed) in cases)
			{
				var problem = TokenProof.Compare(Encoding.UTF8.GetBytes(before), Encoding.UTF8.GetBytes(after), options, new TokenProof.Stats(),
					memberRenames: mapping, inserted: mapping);
				var ok = allowed ? problem == null : problem != null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {label}: {name}: {(problem ?? "allowed")}");
				failures += ok ? 0 : 1;
			}
		}
		failures += IlCases();
		failures += GeneratedNameCase();
		failures += IlRenameCases();
		failures += IlAccessorCases();
		failures += NamespaceCases();
		failures += LayoutCases();
		failures += UnnestCases();
		failures += DropAttributeCases();
		failures += SplitCases();
		failures += MoveSelfTest.Run();
		Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test: {failures} cases failed.");
		return failures == 0 ? 0 : 1;
	}

	// --generated-names: a generated type keeps its method-name prefix and kind
	// but loses the compiler's method ordinal. Deleting a method that has no
	// generated code moves every later ordinal; this check proves the dump no
	// longer carries it, while a different method's generated type stays apart.
	private static int GeneratedNameCase()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
			var failures = 0;
			void Check(string name, bool ok)
			{
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il: {name}");
				failures += ok ? 0 : 1;
			}
			string? Difference(string name, string before, string after)
			{
				var folder = Path.Combine(directory, name);
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "Client", before, runtime);
				Compile(Path.Combine(folder, "head"), "Client", after, runtime);
				var baseDll = Path.Combine(folder, "base", "Client.dll");
				var headDll = Path.Combine(folder, "head", "Client.dll");
				var pairing = GeneratedNames.Pair(GeneratedNames.Build(baseDll, search), GeneratedNames.Build(headDll, search));
				if (pairing.Problems.Count > 0)
					return "problems: " + string.Join("; ", pairing.Problems);
				return IlProof.FirstDifference(
					IlProof.Dump(baseDll, search, generatedMap: pairing.Base),
					IlProof.Dump(headDll, search, generatedMap: pairing.Head));
			}

			// Deleting a method that has no generated code renumbers the iterator
			// after it. The pairing must map the iterator to the same name and the
			// only difference must be the removed method.
			var renumbered = Difference("renumbered",
				"using System.Collections.Generic; class L { void Dead() { } IEnumerable<int> M() { yield return 1; } }",
				"using System.Collections.Generic; class L { IEnumerable<int> M() { yield return 1; } }");
			Check("--generated-names pairs a renumbered iterator and reports only the deleted method",
				renumbered != null && renumbered.Contains("Dead") && !renumbered.Contains("d__"));

			// Accessor entries (IlRenames, without --generated-names) pair the
			// generated names of the types that gain a property, and no others.
			var onlyFolder = Path.Combine(directory, "only");
			Directory.CreateDirectory(onlyFolder);
			Compile(onlyFolder, "Client", "using System; class C { Func<int> A() { int x = 1; return () => x; } } class E { Func<int> B() { int y = 2; return () => y; } }", runtime);
			var built = GeneratedNames.Build(Path.Combine(onlyFolder, "Client.dll"), search);
			var kept = GeneratedNames.Only(built, new HashSet<string> { "C" });
			Check("accessor entries pair only the generated names of the types that gain a property",
				kept.Types.Count > 0 && kept.Types.All(e => e.Type.DeclaringType.FullName == "C") && built.Types.Any(e => e.Type.DeclaringType?.FullName == "E"));

			// A generated type's name is not text inside a string literal. The old
			// line-wide regex turned both of these into `ldstr "<M>d__#"`; the
			// literal must still be a difference.
			var literal = Difference("literal",
				"using System; class S { Func<int> F() { return () => 1; } string M() { return \"<M>d__5\"; } }",
				"using System; class S { Func<int> F() { return () => 1; } string M() { return \"<M>d__4\"; } }");
			Check("--generated-names does not hide a changed string literal", literal != null && literal.Contains("d__5"));

			// Two lambdas in one method must keep separate names; retargeting the
			// ldftn from one to the other is a change.
			var retarget = Difference("retarget",
				"using System; class R { Func<int> M(bool b) { Func<int> a = () => 1; Func<int> c = () => 2; return b ? a : c; } }",
				"using System; class R { Func<int> M(bool b) { Func<int> a = () => 1; Func<int> c = () => 2; return b ? c : a; } }");
			Check("--generated-names does not merge two lambdas in one method", retarget != null);

			// A constant added at the top of a class moves the ordinal of every
			// later member, and with it the names of the lambda caches
			// (`<>9__5_0`), lambdas (`<A>b__5_0`), closures
			// (`<>c__DisplayClass5_0`) and state machines (`<C>d__5`) the
			// compiler generates for them. With the constants left out, the
			// pairing must make the two builds the same; any change in a
			// generated body must still show.
			string? Shifted(string name, string before, string after)
			{
				var folder = Path.Combine(directory, name);
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "Client", before, runtime, optimize: true);
				Compile(Path.Combine(folder, "head"), "Client", after, runtime, optimize: true);
				var baseDll = Path.Combine(folder, "base", "Client.dll");
				var headDll = Path.Combine(folder, "head", "Client.dll");
				var pairing = GeneratedNames.Pair(GeneratedNames.Build(baseDll, search), GeneratedNames.Build(headDll, search));
				if (pairing.Problems.Count > 0)
					return "problems: " + string.Join("; ", pairing.Problems);
				static List<string> WithoutConstants(List<string> dump) =>
					dump.Where(line => !(line.StartsWith("  field ", StringComparison.Ordinal) && line.Contains("Literal, HasDefault", StringComparison.Ordinal))).ToList();
				return IlProof.FirstDifference(
					WithoutConstants(IlProof.Dump(baseDll, search, generatedMap: pairing.Base)),
					WithoutConstants(IlProof.Dump(headDll, search, generatedMap: pairing.Head)));
			}
			// Ten methods with a closure each, so that the shift takes one
			// closure's ordinal from one digit to two and the compiler lists the
			// closures in another order.
			string Generated(string constant, string lambdaOp = "+", string closureOp = "+", string yielded = "1", string swap = "", string localOp = "+")
			{
				var members = new StringBuilder("using System; using System.Collections.Generic; class S { " + constant);
				members.Append("int Get(Func<int, int> f) => f(1); ");
				members.Append($"int A() => Get(x => x {lambdaOp} ONE); ");
				members.Append("int Pick(bool b) { Func<int, int> p = x => x + 3; Func<int, int> q = x => x + 4; return b ? " + (swap == "" ? "Get(p) : Get(q)" : "Get(q) : Get(p)") + "; } ");
				for (var i = 0; i < 10; i++)
					members.Append($"int B{i}(int y) => Get(x => x {(i == 9 ? closureOp : "+")} y + {i}); ");
				// A local function that captures a local takes its closure (a struct
				// whose name carries the ordinal) by reference.
				members.Append($"int L(int y) {{ int z = y; int Inner() => z {localOp} 1; return Inner(); }} ");
				members.Append($"IEnumerable<int> C() {{ yield return {yielded}; }} }}");
				return members.ToString().Replace("ONE", constant.Length == 0 ? "1" : "K");
			}
			var shiftedSame = Shifted("shifted", Generated(""), Generated("const int K = 1; "));
			Check("--generated-names pairs lambda caches, lambdas, closures, local functions and state machines whose ordinals a constant moved", shiftedSame == null);
			if (shiftedSame != null)
				Console.WriteLine("      " + shiftedSame.Replace("\n", " "));
			Check("--generated-names still sees a changed lambda body after the shift",
				Shifted("shifted-lambda", Generated(""), Generated("const int K = 1; ", lambdaOp: "-")) != null);
			Check("--generated-names still sees a changed closure body after the shift",
				Shifted("shifted-closure", Generated(""), Generated("const int K = 1; ", closureOp: "-")) != null);
			Check("--generated-names still sees a changed state machine after the shift",
				Shifted("shifted-iterator", Generated(""), Generated("const int K = 1; ", yielded: "2")) != null);
			Check("--generated-names still sees a changed local function body after the shift",
				Shifted("shifted-local", Generated(""), Generated("const int K = 1; ", localOp: "-")) != null);
			Check("--generated-names still sees two cached lambdas swapped after the shift",
				Shifted("shifted-swap", Generated(""), Generated("const int K = 1; ", swap: "swap")) != null);

			// The same source through the pairing is still identical.
			var same = Difference("same",
				"using System; class S { Func<int> F() { return () => 1; } string M() { return \"text\"; } }",
				"using System; class S { Func<int> F() { return () => 1; } string M() { return \"text\"; } }");
			Check("--generated-names accepts the same source", same == null);
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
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
			// A property setter may read a field another named argument sets,
			// so the order of named arguments is behaviour (GPT-6.2-Astra's
			// review of #502: fields were dumped before properties).
			const string named = "using System; class A : Attribute { public int F; public int P { get; set; } public A() { } "
				+ "public A(Type t, E e, int[] a, object o, string s) { } } enum E : short { X, Y } {0} class U { }";
			const string allKinds = "typeof(int), E.Y, new[] { 1, 2 }, (object)3, null, ";
			// The same for a security attribute, kept in a declaration's own blob
			// (DeepSeek's review of #505).
			const string security = "using System; using System.Security; using System.Security.Permissions; "
				+ "class S : CodeAccessSecurityAttribute { public int F; public int P { get; set; } public S(SecurityAction a) : base(a) { } "
				+ "public override IPermission CreatePermission() => null; } class U { {0} void M() { } }";
			var cases = new (string Name, string Before, string After, MetadataReference[] BeforeRefs, MetadataReference[] AfterRefs, bool Allowed, bool LocalNames)[]
			{
				("a security attribute's named field and property swapped", security.Replace("{0}", "[S(SecurityAction.Demand, F = 1, P = 2)]"),
					security.Replace("{0}", "[S(SecurityAction.Demand, P = 2, F = 1)]"), none, none, false, false),
				("the same security attribute built twice", security.Replace("{0}", "[S(SecurityAction.Demand, P = 2, F = 1)]"),
					security.Replace("{0}", "[S(SecurityAction.Demand, P = 2, F = 1)]"), none, none, true, false),
				("an attribute's named field and property swapped", named.Replace("{0}", "[A(F = 1, P = 2)]"),
					named.Replace("{0}", "[A(P = 2, F = 1)]"), none, none, false, false),
				("named arguments swapped after every kind of fixed argument", named.Replace("{0}", "[A(" + allKinds + "F = 1, P = 2)]"),
					named.Replace("{0}", "[A(" + allKinds + "P = 2, F = 1)]"), none, none, false, false),
				("the same named arguments built twice", named.Replace("{0}", "[A(" + allKinds + "P = 2, F = 1)]"),
					named.Replace("{0}", "[A(" + allKinds + "P = 2, F = 1)]"), none, none, true, false),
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
			// The order is read from the blob, not left to the fallback that
			// dumps its bytes.
			var blobFolder = Path.Combine(directory, "named-order");
			Directory.CreateDirectory(blobFolder);
			Compile(blobFolder, "Client", named.Replace("{0}", "[A(" + allKinds + "P = 2, F = 1)]"), runtime);
			var readOrder = IlProof.Dump(Path.Combine(blobFolder, "Client.dll"), search, false)
				.Any(line => line.Contains("property P=") && line.IndexOf("property P=") < line.IndexOf("field F=") && !line.Contains("named-blob"));
			Console.WriteLine($"{(readOrder ? "ok  " : "FAIL")} il: named arguments are dumped in blob order");
			failures += readOrder ? 0 : 1;
			var securityFolder = Path.Combine(directory, "security-order");
			Directory.CreateDirectory(securityFolder);
			Compile(securityFolder, "Client", security.Replace("{0}", "[S(SecurityAction.Demand, P = 2, F = 1)]"), runtime);
			var securityOrder = IlProof.Dump(Path.Combine(securityFolder, "Client.dll"), search, false)
				.Any(line => line.Contains(" security ") && line.Contains("P=") && line.IndexOf("P=") < line.IndexOf("F=") && !line.Contains("named-blob"));
			Console.WriteLine($"{(securityOrder ? "ok  " : "FAIL")} il: a security attribute's named arguments are dumped in blob order");
			failures += securityOrder ? 0 : 1;
			failures += PathCases(directory, runtime, search);
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// Member renames (--member-renames). FormerlySerializedAs comes from another
	// assembly, as it comes from UnityEngine.CoreModule; LevelDataName is the
	// game's own.
	private static int IlRenameCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
			var unity = Compile(directory, "UnityStub", "namespace UnityEngine.Serialization { public sealed class FormerlySerializedAsAttribute : System.Attribute "
				+ "{ public FormerlySerializedAsAttribute(string oldName) { } } }", runtime);
			var references = runtime.Append(unity).ToList();
			var failures = DocCommentIds(directory, runtime);

			static FormatShared.MemberRename M(string id, string name, bool serialized = false, bool level = false) =>
				new("Client", id, name, serialized, level);
			const string members = "using System; using System.Collections.Generic; class C { int {f}; event Action {e}; int {p} { get; set; } "
				+ "int {m}(int x) { Func<int> f = () => x + {f}; return Local() + f(); int Local() => x; } "
				+ "IEnumerable<int> Items() { yield return {f}; } "
				+ "int Use() { {e} += () => { }; {e}?.Invoke(); return {m}(1) + {p} + {m}(2); } }";
			static string Fill(string f, string e, string p, string m) => members.Replace("{f}", f).Replace("{e}", e).Replace("{p}", p).Replace("{m}", m);
			var four = new[] { M("F:C.num", "count"), M("E:C.Changed", "Updated"), M("P:C.Size", "Length"), M("M:C.Compute(System.Int32)", "Calculate") };
			const string overloads = "using System; class O { int {a}(int x) { Func<int> f = () => x; return f(); } int {b}(string s) { Func<int> f = () => s.Length; return f(); } "
				+ "int Use() => {a}(1) + {b}(\"a\"); }";
			const string iterator = "using System.Collections.Generic; class I { IEnumerable<int> {0}() { yield return 1; } object Use() => {0}(); }";
			const string generic = "class G<T> { T {0}; T {1}() => {0}; static int Use() => new G<int>().{1}() + new G<int>().{0}; }";
			const string level = "namespace RiseAndSwine.Core { [System.AttributeUsage(System.AttributeTargets.Field | System.AttributeTargets.Property, AllowMultiple = true)] "
				+ "public sealed class LevelDataNameAttribute : System.Attribute { public LevelDataNameAttribute(string name) { } } }\n";
			const string wpf = "public class W { public object {0} { get { return null; } set { } } public int {1}; } "
				+ "public class D : W { int M() { {0} = this.{0}; return {1} + {2}; } }";
			static string Wpf(string property, string field, string constant) => wpf.Replace("{0}", property).Replace("{1}", field).Replace("{2}", constant);
			var cached = new[] { M("P:W.animation", "CachedAnimation") };
			var serialized = new[] { M("F:S.speed", "velocity", serialized: true) };
			// The base uses the attribute's assembly already, as Assembly-CSharp does.
			const string Serialized = "using UnityEngine.Serialization; class S { [FormerlySerializedAs(\"x\")] int y; ";
			var cases = new (string Name, string Before, string After, FormatShared.MemberRename[] Mapping, bool Allowed)[]
			{
				("a field, an event, an auto-property and a method with a lambda and a local function renamed",
					Fill("num", "Changed", "Size", "Compute"), Fill("count", "Updated", "Length", "Calculate"), four, true),
				("the same renames and a changed constant",
					Fill("num", "Changed", "Size", "Compute"), Fill("count", "Updated", "Length", "Calculate").Replace("(2)", "(3)"), four, false),
				("a field renamed to another name than the mapping's",
					Fill("num", "Changed", "Size", "Compute"), Fill("total", "Updated", "Length", "Calculate"), four, false),
				("one of two overloads renamed, both with lambdas",
					overloads.Replace("{a}", "Get").Replace("{b}", "Get"), overloads.Replace("{a}", "Fetch").Replace("{b}", "Get"),
					new[] { M("M:O.Get(System.Int32)", "Fetch") }, true),
				("the other overload renamed than the mapping says",
					overloads.Replace("{a}", "Get").Replace("{b}", "Get"), overloads.Replace("{a}", "Get").Replace("{b}", "Fetch"),
					new[] { M("M:O.Get(System.Int32)", "Fetch") }, false),
				("both overloads renamed when the mapping names one",
					overloads.Replace("{a}", "Get").Replace("{b}", "Get"), overloads.Replace("{a}", "Fetch").Replace("{b}", "Fetch"),
					new[] { M("M:O.Get(System.Int32)", "Fetch") }, false),
				("an iterator renamed", iterator.Replace("{0}", "Items"), iterator.Replace("{0}", "Values"),
					new[] { M("M:I.Items", "Values") }, true),
				("members of a generic type renamed", generic.Replace("{0}", "value").Replace("{1}", "Get"), generic.Replace("{0}", "item").Replace("{1}", "Read"),
					new[] { M("F:G`1.value", "item"), M("M:G`1.Get", "Read") }, true),
				("[FormerlySerializedAs] inserted as asked", Serialized + "int speed; }", Serialized + "[FormerlySerializedAs(\"speed\")] int velocity; }", serialized, true),
				("[FormerlySerializedAs] asked for and missing", Serialized + "int speed; }", Serialized + "int velocity; }", serialized, false),
				("[FormerlySerializedAs] with another name", Serialized + "int speed; }",
					Serialized + "[FormerlySerializedAs(\"velocity\")] int velocity; }", serialized, false),
				("[FormerlySerializedAs] nobody asked for", Serialized + "int speed; }",
					Serialized + "[FormerlySerializedAs(\"speed\")] int velocity; }", new[] { M("F:S.speed", "velocity") }, false),
				("[LevelDataName] inserted as asked", level + "class L { public float m_limit; }",
					level + "class L { [RiseAndSwine.Core.LevelDataName(\"m_limit\")] public float Limit; }", new[] { M("F:L.m_limit", "Limit", level: true) }, true),
				("a mapped member the base does not have", "class S { int speed; }", "class S { int speed; }", new[] { M("F:S.velocity", "speed") }, false),
				("a property with accessors renamed as mapped", Wpf("animation", "count", "1"), Wpf("CachedAnimation", "count", "1"), cached, true),
				("a property renamed as mapped, with another change", Wpf("animation", "count", "1"), Wpf("CachedAnimation", "count", "2"), cached, false),
				("a property renamed as mapped and a field renamed without a mapping", Wpf("animation", "count", "1"), Wpf("CachedAnimation", "Count", "1"), cached, false),
				("a property renamed differently than mapped", Wpf("animation", "count", "1"), Wpf("Animation", "count", "1"), cached, false),
				("a property renamed, compared without the mapping", Wpf("animation", "count", "1"), Wpf("CachedAnimation", "count", "1"),
					Array.Empty<FormatShared.MemberRename>(), false),
			};
			var index = 0;
			foreach (var (name, before, after, mapping, allowed) in cases)
			{
				var folder = Path.Combine(directory, (index++).ToString());
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "Client", before, references);
				Compile(Path.Combine(folder, "head"), "Client", after, references);
				var result = IlRenames.Dump(Path.Combine(folder, "base", "Client.dll"), Path.Combine(folder, "head", "Client.dll"), search, false, mapping);
				var difference = result.Problems.Count > 0 ? string.Join("; ", result.Problems) : IlProof.FirstDifference(result.Base, result.Head);
				var ok = allowed ? difference == null : difference != null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (member renames): {name}: {(difference?.Replace("\n", " ") ?? $"identical, {result.Renamed} names renamed")}");
				failures += ok ? 0 : 1;
			}
			return failures + CrossAssemblyCases(directory, runtime, search) + AttributeAssemblyCase(directory, references, search);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// Members that become properties (MemberRename.Becomes, IlAccessors),
	// built optimized as Unity builds them (/optimize+): a trivial accessor
	// is then exactly `ldarg.0; ldfld; ret`.
	private static int IlAccessorCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
			var unity = Compile(directory, "UnityAccessorStub", "namespace UnityEngine { public class Object { } public class MonoBehaviour : Object { } "
				+ "public sealed class SerializeField : System.Attribute { } }\n"
				+ "namespace UnityEngine.Serialization { public sealed class FormerlySerializedAsAttribute : System.Attribute "
				+ "{ public FormerlySerializedAsAttribute(string oldName) { } } }", runtime);
			var references = runtime.Append(unity).ToList();
			var failures = 0;

			static FormatShared.MemberRename A(string id, string name, string becomes, string? field = null, bool serialized = false) =>
				new("Client", id, name, serialized, Becomes: becomes, Field: field);

			// Methods: a getter with a lambda and its setter declared apart, a
			// getter and its override, and a lambda and an iterator after them,
			// whose generated names the property renumbers.
			const string methods = "using System; using System.Collections.Generic; "
				+ "public class C { int m_count; bool m_broken; "
				+ "public void A() { Func<int> f = () => m_count; f(); } "
				+ "{isBroken} {getCount} "
				+ "public void B() { Func<int> f = () => m_count * 2; f(); } "
				+ "public IEnumerable<int> Items() { yield return m_count; } "
				+ "{setCount} {size} } "
				+ "public class D : C { {dSize} int Use(C c) { {use} } }";
			static string Methods(bool after, string? setBody = null, string? use = null, bool keepMethod = false) => methods
				.Replace("{isBroken}", after && !keepMethod ? "public bool IsBroken => m_broken;" : "public bool IsBroken() { return m_broken; }")
				.Replace("{getCount}", after
					? "public int Count { get { Func<int> f = () => m_count + 1; return f(); } set { " + (setBody ?? "m_count = value;") + " } }"
					: "public int GetCount() { Func<int> f = () => m_count + 1; return f(); }")
				.Replace("{setCount}", after ? "" : "public void SetCount(int v) { m_count = v; }")
				.Replace("{size}", after ? "public virtual int Size => 1;" : "public virtual int Size() => 1;")
				.Replace("{dSize}", after ? "public override int Size => 2;" : "public override int Size() => 2;")
				.Replace("{use}", use ?? (after ? $"Count = Count + 1; c.Count = c.Count + 1; return IsBroken{(keepMethod ? "()" : "")} ? Size : 0;"
					: "SetCount(GetCount() + 1); c.SetCount(c.GetCount() + 1); return IsBroken() ? Size() : 0;"));
			var methodMapping = new[]
			{
				A("M:C.IsBroken", "IsBroken", FormatShared.MemberRename.Getter), A("M:C.GetCount", "Count", FormatShared.MemberRename.Getter),
				A("M:C.SetCount(System.Int32)", "Count", FormatShared.MemberRename.Setter), A("M:C.Size", "Size", FormatShared.MemberRename.Getter),
				A("M:D.Size", "Size", FormatShared.MemberRename.Getter),
			};

			// Fields: a serialized field, a struct field read through, a static
			// field, a readonly field, each wrapped by a property, used inside
			// the type and by another class.
			const string fields = "using System; using System.Collections.Generic; using UnityEngine; using UnityEngine.Serialization; "
				+ "public struct Vector { public float x; public void Normalize() { x = 1; } } "
				+ "public class P : MonoBehaviour { {decl} "
				+ "void Tick() { {tick} Func<float> f = () => 1; f(); } "
				+ "IEnumerable<int> Items() { yield return 1; } } "
				+ "public class U { float Use(P p) { {use} } }";
			const string fieldsBefore = "public float speed; public Vector v; public static int count; public readonly int fixedValue = 1;";
			const string fieldsAfter = "[SerializeField] private float speed; [SerializeField] private Vector v; private static int count; private readonly int fixedValue = 1; "
				+ "public float Speed { get => speed; set => speed = value; } public Vector V => v; public static int Count { get => count; set => count = value; } "
				+ "public int FixedValue => fixedValue;";
			const string tickBefore = "speed = speed + 1;";
			const string tickAfter = "Speed = speed + 1;";
			const string useBefore = "p.speed = 2; P.count++; return p.speed + p.v.x + P.count + p.fixedValue;";
			const string useAfter = "p.Speed = 2; P.Count++; return p.Speed + p.V.x + P.Count + p.FixedValue;";
			static string Fields(string decl, string tick, string use) => fields.Replace("{decl}", decl).Replace("{tick}", tick).Replace("{use}", use);
			var fieldMapping = new[]
			{
				A("F:P.speed", "Speed", FormatShared.MemberRename.Property), A("F:P.v", "V", FormatShared.MemberRename.Property),
				A("F:P.count", "Count", FormatShared.MemberRename.Property), A("F:P.fixedValue", "FixedValue", FormatShared.MemberRename.Property),
			};
			var before = Fields(fieldsBefore, tickBefore, useBefore);

			var cases = new (string Name, string Before, string After, FormatShared.MemberRename[] Mapping, bool Allowed)[]
			{
				("methods become getters and a setter, with an override, a moved setter and renumbered lambdas and iterators",
					Methods(false), Methods(true), methodMapping, true),
				("a setter whose body changed", Methods(false), Methods(true, setBody: "m_count = value + 1;"), methodMapping, false),
				("a call written as a compound assignment (dup instead of a second load)", Methods(false),
					Methods(true, use: "Count = Count + 1; c.Count += 1; return IsBroken ? Size : 0;"), methodMapping, false),
				("an override left out of the mapping", Methods(false), Methods(true), methodMapping.Where(m => m.Member != "M:D.Size").ToArray(), false),
				("a getter mapped but the head kept the method", Methods(false), Methods(true, keepMethod: true), methodMapping, false),
				("a mapped getter to another name", Methods(false), Methods(true),
					methodMapping.Select(m => m.Member == "M:C.IsBroken" ? m with { New = "Broken" } : m).ToArray(), false),
				("public fields become private fields with trivial properties, used inside and outside the type",
					before, Fields(fieldsAfter, tickAfter, useAfter), fieldMapping, true),
				("the same, the type itself keeping the field access", before, Fields(fieldsAfter, tickBefore, useAfter), fieldMapping, true),
				("a serialized field without [SerializeField]", before,
					Fields(fieldsAfter.Replace("[SerializeField] private float speed", "private float speed"), tickAfter, useAfter), fieldMapping, false),
				("[SerializeField] on a static field Unity never serialized", before,
					Fields(fieldsAfter.Replace("private static int count", "[SerializeField] private static int count"), tickAfter, useAfter), fieldMapping, false),
				("a field left public", before,
					Fields(fieldsAfter.Replace("[SerializeField] private float speed", "public float speed"), tickAfter, useAfter), fieldMapping, false),
				("a getter that does more than read the field", before,
					Fields(fieldsAfter.Replace("get => speed;", "get => speed * 2;"), tickAfter, useAfter), fieldMapping, false),
				("a setter that does more than write the field", before,
					Fields(fieldsAfter.Replace("set => speed = value;", "set => speed = Math.Max(value, 0);"), tickAfter, useAfter), fieldMapping, false),
				("a virtual accessor", before,
					Fields(fieldsAfter.Replace("public float Speed", "public virtual float Speed"), tickAfter, useAfter), fieldMapping, false),
				("a struct method called on the field, now on a copy", Fields(fieldsBefore, tickBefore, "p.v.Normalize(); return 0;"),
					Fields(fieldsAfter, tickAfter, "p.V.Normalize(); return 0;"), fieldMapping, false),
				("another use changed with the properties", before, Fields(fieldsAfter, tickAfter, useAfter.Replace("p.Speed = 2", "p.Speed = 3")), fieldMapping, false),
				("a field renamed with [FormerlySerializedAs] as it becomes a property's",
					Fields("public float speed;", "speed = speed + 1;", "return p.speed;"),
					Fields("[SerializeField] [FormerlySerializedAs(\"speed\")] private float m_speed; public float Speed { get => m_speed; set => m_speed = value; }",
						"Speed = m_speed + 1;", "return p.Speed;"),
					new[] { A("F:P.speed", "Speed", FormatShared.MemberRename.Property, field: "m_speed", serialized: true) }, true),
				("a field renamed without the [FormerlySerializedAs] it asks for",
					Fields("public float speed;", "speed = speed + 1;", "return p.speed;"),
					Fields("[SerializeField] private float m_speed; public float Speed { get => m_speed; set => m_speed = value; }", "Speed = m_speed + 1;", "return p.Speed;"),
					new[] { A("F:P.speed", "Speed", FormatShared.MemberRename.Property, field: "m_speed", serialized: true) }, false),
				("a constant", "public class K { public const int Max = 3; int M() => Max; }",
					"public class K { private const int Max = 3; public int MaxValue => Max; int M() => MaxValue; }",
					new[] { A("F:K.Max", "MaxValue", FormatShared.MemberRename.Property) }, false),
				// The property may not widen the API: its getter has the field's
				// old accessibility, its setter that or private.
				("an internal field behind a public property", Fields("internal float speed;", "speed = speed + 1;", "return p.speed;"),
					Fields("private float speed; public float Speed { get => speed; set => speed = value; }", "Speed = speed + 1;", "return p.Speed;"),
					new[] { A("F:P.speed", "Speed", FormatShared.MemberRename.Property) }, false),
				("an internal field behind an internal property with a private setter", Fields("internal float speed;", "speed = speed + 1;", "return p.speed;"),
					Fields("private float speed; internal float Speed { get => speed; private set => speed = value; }", "speed = speed + 1;", "return p.Speed;"),
					new[] { A("F:P.speed", "Speed", FormatShared.MemberRename.Property) }, true),
				// A PascalCase field: the property takes its name.
				("a property that takes the name of the field it renames",
					Fields("public float Speed;", "Speed = Speed + 1;", "return p.Speed;"),
					Fields("[FormerlySerializedAs(\"Speed\")] [SerializeField] private float m_speed; public float Speed => m_speed;", "m_speed = m_speed + 1;", "return p.Speed;"),
					new[] { A("F:P.Speed", "Speed", FormatShared.MemberRename.Property, field: "m_speed", serialized: true) }, true),
				// Unity serializes no delegate.
				("a delegate field behind a property, without [SerializeField]", Fields("public Action done;", "done();", "p.done(); return 0;"),
					Fields("private Action done; public Action Done => done;", "done();", "p.Done(); return 0;"),
					new[] { A("F:P.done", "Done", FormatShared.MemberRename.Property) }, true),
				("a delegate field given [SerializeField]", Fields("public Action done;", "done();", "p.done(); return 0;"),
					Fields("[SerializeField] private Action done; public Action Done => done;", "done();", "p.Done(); return 0;"),
					new[] { A("F:P.done", "Done", FormatShared.MemberRename.Property) }, false),
				// "private" (--allow-access): only the visibility changes.
				("fields used only in their type made private, one renamed", Fields("public float speed; internal static int count;", "speed = speed + count;", "return 0;"),
					Fields("[FormerlySerializedAs(\"speed\")] [SerializeField] private float m_speed; private static int count;", "m_speed = m_speed + count;", "return 0;"),
					new[] { A("F:P.speed", "m_speed", FormatShared.MemberRename.Private, serialized: true), A("F:P.count", "count", FormatShared.MemberRename.Private) }, true),
				("a serialized field made private without [SerializeField]", Fields("public float speed;", "speed = speed + 1;", "return 0;"),
					Fields("private float speed;", "speed = speed + 1;", "return 0;"), new[] { A("F:P.speed", "speed", FormatShared.MemberRename.Private) }, false),
				("a field made private whose use changed", Fields("public float speed;", "speed = speed + 1;", "return 0;"),
					Fields("[SerializeField] private float speed;", "speed = speed + 2;", "return 0;"), new[] { A("F:P.speed", "speed", FormatShared.MemberRename.Private) }, false),
				("a field made private that was private", Fields("private float speed;", "speed = speed + 1;", "return 0;"),
					Fields("private float speed;", "speed = speed + 1;", "return 0;"), new[] { A("F:P.speed", "speed", FormatShared.MemberRename.Private) }, false),
				// A struct's field may become private; it may not get a property.
				("a struct's field made private", "public struct S { public int x; int M() => x; }", "public struct S { private int x; int M() => x; }",
					new[] { A("F:S.x", "x", FormatShared.MemberRename.Private) }, true),
				("a struct's field behind a property", "public struct S { public int x; int M() => x; }",
					"public struct S { private int x; public int X => x; int M() => x; }", new[] { A("F:S.x", "X", FormatShared.MemberRename.Property) }, false),
				// The Editor's build has every mapped member.
				("a mapped member neither build has", "public class K { }", "public class K { }",
					new[] { A("F:K.gone", "Gone", FormatShared.MemberRename.Property) }, false),
			};
			var index = 0;
			foreach (var (name, beforeText, afterText, mapping, allowed) in cases)
			{
				var folder = Path.Combine(directory, (index++).ToString());
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "Client", beforeText, references, optimize: true);
				Compile(Path.Combine(folder, "head"), "Client", afterText, references, optimize: true);
				var result = IlRenames.Dump(Path.Combine(folder, "base", "Client.dll"), Path.Combine(folder, "head", "Client.dll"), search, false, mapping);
				var difference = result.Problems.Count > 0 ? string.Join("; ", result.Problems) : IlProof.FirstDifference(result.Base, result.Head);
				var ok = allowed ? difference == null : difference != null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (accessors): {name}: {(difference?.Replace("\n", " ") ?? $"identical, {result.Accessors}")}");
				failures += ok ? 0 : 1;
			}
			// A player's build may lack a member compiled only for the Editor.
			{
				var folder = Path.Combine(directory, "player");
				Compile(Directory.CreateDirectory(Path.Combine(folder, "base")).FullName, "Client", "public class K { }", references, optimize: true);
				Compile(Directory.CreateDirectory(Path.Combine(folder, "head")).FullName, "Client", "public class K { }", references, optimize: true);
				var result = IlRenames.Dump(Path.Combine(folder, "base", "Client.dll"), Path.Combine(folder, "head", "Client.dll"), search, false,
					new[] { A("F:K.gone", "Gone", FormatShared.MemberRename.Property), new FormatShared.MemberRename("Client", "F:K.old", "renamed") }, player: true);
				var difference = result.Problems.Count > 0 ? string.Join("; ", result.Problems) : IlProof.FirstDifference(result.Base, result.Head);
				var ok = difference == null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (accessors): a mapped member a player's build lacks: {difference ?? "identical"}");
				failures += ok ? 0 : 1;
			}
			return failures + AccessorAssemblyCases(directory, references, search) + AccessorMappingCases(directory);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// Another assembly's calls: a getter and setter by the method's ID, a
	// trivial property's accessors read as the field access.
	private static int AccessorAssemblyCases(string directory, List<MetadataReference> references, List<string> search)
	{
		const string library = "using UnityEngine; public class W : MonoBehaviour { {0} } public class G<T> { {1} }";
		const string libraryBefore = "public float speed; int m_count; public int GetCount() => m_count; public void SetCount(int v) { m_count = v; }";
		const string libraryAfter = "[SerializeField] private float speed; public float Speed { get => speed; set => speed = value; } int m_count; "
			+ "public int Count { get => m_count; set { m_count = value; } }";
		const string generic = "public T item;";
		const string genericAfter = "private T item; public T Item { get => item; set => item = value; }";
		const string client = "class U { float M(W w, G<string> g) { {0} } }";
		const string clientBefore = "w.SetCount(w.GetCount() + 1); w.speed = 1; g.item = \"a\"; return w.speed + g.item.Length;";
		const string clientAfter = "w.Count = w.Count + 1; w.Speed = 1; g.Item = \"a\"; return w.Speed + g.Item.Length;";
		var mapping = new List<FormatShared.MemberRename>
		{
			new("Lib", "F:W.speed", "Speed", Becomes: FormatShared.MemberRename.Property), new("Lib", "M:W.GetCount", "Count", Becomes: FormatShared.MemberRename.Getter),
			new("Lib", "M:W.SetCount(System.Int32)", "Count", Becomes: FormatShared.MemberRename.Setter),
			new("Lib", "F:G`1.item", "Item", Becomes: FormatShared.MemberRename.Property),
		};
		var cases = new (string Name, string HeadClient, List<FormatShared.MemberRename> Mapping, bool Allowed)[]
		{
			("another assembly's uses of getters, a setter and trivial properties, also on a generic type", clientAfter, mapping, true),
			("another assembly's use changed with them", clientAfter.Replace("w.Speed = 1", "w.Speed = 2"), mapping, false),
		};
		var failures = 0;
		var index = 0;
		foreach (var (name, headClient, renames, allowed) in cases)
		{
			var folder = Path.Combine(directory, "accessor-cross" + index++);
			var baseLib = Compile(Directory.CreateDirectory(Path.Combine(folder, "base")).FullName, "Lib",
				library.Replace("{0}", libraryBefore).Replace("{1}", generic), references, optimize: true);
			var headLib = Compile(Directory.CreateDirectory(Path.Combine(folder, "head")).FullName, "Lib",
				library.Replace("{0}", libraryAfter).Replace("{1}", genericAfter), references, optimize: true);
			Compile(Path.Combine(folder, "base"), "Client", client.Replace("{0}", clientBefore), references.Append(baseLib).ToList(), optimize: true);
			Compile(Path.Combine(folder, "head"), "Client", client.Replace("{0}", headClient), references.Append(headLib).ToList(), optimize: true);
			var differences = new List<string>();
			foreach (var assembly in new[] { "Lib", "Client" })
			{
				var result = IlRenames.Dump(Path.Combine(folder, "base", assembly + ".dll"), Path.Combine(folder, "head", assembly + ".dll"), search, false, renames);
				var difference = result.Problems.Count > 0 ? string.Join("; ", result.Problems) : IlProof.FirstDifference(result.Base, result.Head);
				if (difference != null)
					differences.Add($"{assembly}: {difference}");
			}
			var ok = allowed ? differences.Count == 0 : differences.Count > 0;
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (accessors): {name}: {(differences.Count == 0 ? "identical" : string.Join(" ", differences).Replace("\n", " "))}");
			failures += ok ? 0 : 1;
		}
		return failures;
	}

	// What the mapping reader refuses before any build is read.
	private static int AccessorMappingCases(string directory)
	{
		var cases = new (string Name, string Json, bool Allowed)[]
		{
			("a getter, its setter and a field's property", "[{\"assembly\":\"G\",\"member\":\"M:T.GetX\",\"new\":\"X\",\"becomes\":\"getter\"},"
				+ "{\"assembly\":\"G\",\"member\":\"M:T.SetX(System.Int32)\",\"new\":\"X\",\"becomes\":\"setter\"},"
				+ "{\"assembly\":\"G\",\"member\":\"F:T.speed\",\"new\":\"Speed\",\"becomes\":\"property\",\"field\":\"m_speed\",\"formerlySerializedAs\":true}]", true),
			("a getter that keeps its name", "[{\"assembly\":\"G\",\"member\":\"M:T.IsBroken\",\"new\":\"IsBroken\",\"becomes\":\"getter\"}]", true),
			("a getter with a parameter", "[{\"assembly\":\"G\",\"member\":\"M:T.GetX(System.Int32)\",\"new\":\"X\",\"becomes\":\"getter\"}]", false),
			("a setter with two parameters", "[{\"assembly\":\"G\",\"member\":\"M:T.GetX\",\"new\":\"X\",\"becomes\":\"getter\"},"
				+ "{\"assembly\":\"G\",\"member\":\"M:T.SetX(System.Int32,System.Int32)\",\"new\":\"X\",\"becomes\":\"setter\"}]", false),
			("a setter whose parameter is passed by reference", "[{\"assembly\":\"G\",\"member\":\"M:T.GetX\",\"new\":\"X\",\"becomes\":\"getter\"},"
				+ "{\"assembly\":\"G\",\"member\":\"M:T.SetX(System.Int32@)\",\"new\":\"X\",\"becomes\":\"setter\"}]", false),
			("a setter without a getter", "[{\"assembly\":\"G\",\"member\":\"M:T.SetX(System.Int32)\",\"new\":\"X\",\"becomes\":\"setter\"}]", false),
			("two getters of one property", "[{\"assembly\":\"G\",\"member\":\"M:T.GetX\",\"new\":\"X\",\"becomes\":\"getter\"},"
				+ "{\"assembly\":\"G\",\"member\":\"M:T.ReadX\",\"new\":\"X\",\"becomes\":\"getter\"}]", false),
			("a generic method", "[{\"assembly\":\"G\",\"member\":\"M:T.GetX``1\",\"new\":\"X\",\"becomes\":\"getter\"}]", false),
			("a field as a getter", "[{\"assembly\":\"G\",\"member\":\"F:T.x\",\"new\":\"X\",\"becomes\":\"getter\"}]", false),
			("a property named as its field", "[{\"assembly\":\"G\",\"member\":\"F:T.x\",\"new\":\"x\",\"becomes\":\"property\"}]", false),
			("[FormerlySerializedAs] on a field that keeps its name",
				"[{\"assembly\":\"G\",\"member\":\"F:T.x\",\"new\":\"X\",\"becomes\":\"property\",\"formerlySerializedAs\":true}]", false),
			("an unknown kind", "[{\"assembly\":\"G\",\"member\":\"M:T.GetX\",\"new\":\"X\",\"becomes\":\"indexer\"}]", false),
			("a plain rename with a field", "[{\"assembly\":\"G\",\"member\":\"F:T.x\",\"new\":\"y\",\"field\":\"z\"}]", false),
			("a plain rename beside an accessor entry", "[{\"assembly\":\"G\",\"member\":\"M:T.GetX\",\"new\":\"X\",\"becomes\":\"getter\"},"
				+ "{\"assembly\":\"G\",\"member\":\"F:T.y\",\"new\":\"z\"}]", false),
			("a property named as the field it renames", "[{\"assembly\":\"G\",\"member\":\"F:T.Speed\",\"new\":\"Speed\",\"becomes\":\"property\",\"field\":\"m_speed\"}]", true),
			("a property named as the field's new name", "[{\"assembly\":\"G\",\"member\":\"F:T.Speed\",\"new\":\"m_speed\",\"becomes\":\"property\",\"field\":\"m_speed\"}]", false),
			("a field made private, kept and renamed", "[{\"assembly\":\"G\",\"member\":\"F:T.x\",\"new\":\"x\",\"becomes\":\"private\"},"
				+ "{\"assembly\":\"G\",\"member\":\"F:T.y\",\"new\":\"m_y\",\"becomes\":\"private\",\"formerlySerializedAs\":true}]", true),
			("a field made private with \"field\"", "[{\"assembly\":\"G\",\"member\":\"F:T.x\",\"new\":\"x\",\"becomes\":\"private\",\"field\":\"m_x\"}]", false),
			("a field made private keeping its name, with [FormerlySerializedAs]",
				"[{\"assembly\":\"G\",\"member\":\"F:T.x\",\"new\":\"x\",\"becomes\":\"private\",\"formerlySerializedAs\":true}]", false),
			("a method made private", "[{\"assembly\":\"G\",\"member\":\"M:T.Run\",\"new\":\"Run\",\"becomes\":\"private\"}]", false),
		};
		var failures = 0;
		var path = Path.Combine(directory, "accessor-mapping.json");
		foreach (var (name, json, allowed) in cases)
		{
			File.WriteAllText(path, json);
			string? problem = null;
			try
			{
				FormatShared.MemberRenameMapping.Load(path);
			}
			catch (InvalidDataException e)
			{
				problem = e.Message;
			}
			var ok = allowed ? problem == null : problem != null;
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} mapping (accessors): {name}: {problem ?? "accepted"}");
			failures += ok ? 0 : 1;
		}
		return failures;
	}

	// A requested attribute belongs to the assembly that declares the member:
	// another assembly's member with the same ID does not need it.
	private static int AttributeAssemblyCase(string directory, List<MetadataReference> references, List<string> search)
	{
		var folder = Path.Combine(directory, "attribute-assembly");
		const string serialized = "using UnityEngine.Serialization; public class W { [FormerlySerializedAs(\"x\")] public int y; {0} }";
		Compile(Directory.CreateDirectory(Path.Combine(folder, "base")).FullName, "Lib", serialized.Replace("{0}", "public int speed;"), references);
		Compile(Directory.CreateDirectory(Path.Combine(folder, "head")).FullName, "Lib",
			serialized.Replace("{0}", "[FormerlySerializedAs(\"speed\")] public int velocity;"), references);
		const string other = "class W { public int velocity; }";
		Compile(Path.Combine(folder, "base"), "Client", other, references);
		Compile(Path.Combine(folder, "head"), "Client", other, references);
		var mapping = new[] { new FormatShared.MemberRename("Lib", "F:W.speed", "velocity", FormerlySerializedAs: true) };
		var differences = new List<string>();
		foreach (var assembly in new[] { "Lib", "Client" })
		{
			var result = IlRenames.Dump(Path.Combine(folder, "base", assembly + ".dll"), Path.Combine(folder, "head", assembly + ".dll"), search, false, mapping);
			var difference = result.Problems.Count > 0 ? string.Join("; ", result.Problems) : IlProof.FirstDifference(result.Base, result.Head);
			if (difference != null)
				differences.Add($"{assembly}: {difference}");
		}
		var ok = differences.Count == 0;
		Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (member renames): the requested attribute only on the declaring assembly's member"
			+ (ok ? "" : ": " + string.Join(" ", differences).Replace("\n", " ")));
		return ok ? 0 : 1;
	}

	// A member of one assembly renamed where another assembly uses it: the
	// user's references are renamed by the member's ID, one overload of two.
	private static int CrossAssemblyCases(string directory, List<MetadataReference> runtime, List<string> search)
	{
		const string library = "public class W { public int {0}; public int {1}() => 1; public int Get(int x) => x; public object {2} { get; set; } }";
		const string client = "class U { int M(W w) { w.{2} = null; return w.{0} + w.{1}() + w.Get(2); } }";
		static string Fill(string text, string field, string method, string property) => text.Replace("{0}", field).Replace("{1}", method).Replace("{2}", property);
		var mapping = new List<FormatShared.MemberRename>
		{
			new("Lib", "F:W.count", "total"), new("Lib", "M:W.Get", "Read"), new("Lib", "P:W.Item", "Entry"),
		};
		var cases = new (string Name, string HeadClient, List<FormatShared.MemberRename> Mapping, bool Allowed)[]
		{
			("a field, one overload and a property renamed in another assembly's uses", Fill(client, "total", "Read", "Entry"), mapping, true),
			("the other overload named in the mapping", Fill(client, "total", "Read", "Entry"),
				mapping.Select(r => r.Member == "M:W.Get" ? r with { Member = "M:W.Get(System.Int32)" } : r).ToList(), false),
		};
		var failures = 0;
		var index = 0;
		foreach (var (name, headClient, renames, allowed) in cases)
		{
			var folder = Path.Combine(directory, "cross" + index++);
			var baseLib = Compile(Directory.CreateDirectory(Path.Combine(folder, "base")).FullName, "Lib", Fill(library, "count", "Get", "Item"), runtime);
			var headLib = Compile(Directory.CreateDirectory(Path.Combine(folder, "head")).FullName, "Lib", Fill(library, "total", "Read", "Entry"), runtime);
			Compile(Path.Combine(folder, "base"), "Client", Fill(client, "count", "Get", "Item"), runtime.Append(baseLib).ToList());
			Compile(Path.Combine(folder, "head"), "Client", headClient, runtime.Append(headLib).ToList());
			var differences = new List<string>();
			foreach (var assembly in new[] { "Lib", "Client" })
			{
				var result = IlRenames.Dump(Path.Combine(folder, "base", assembly + ".dll"), Path.Combine(folder, "head", assembly + ".dll"), search, false, renames);
				var difference = result.Problems.Count > 0 ? string.Join("; ", result.Problems) : IlProof.FirstDifference(result.Base, result.Head);
				if (difference != null)
					differences.Add($"{assembly}: {difference}");
			}
			var ok = allowed ? differences.Count == 0 : differences.Count > 0;
			Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (member renames): {name}: {(differences.Count == 0 ? "identical" : string.Join(" ", differences).Replace("\n", " "))}");
			failures += ok ? 0 : 1;
		}
		return failures;
	}

	// The rename tool takes a member's ID from the compiler and the IL proof
	// from Cecil; they must agree on every kind of member and signature.
	private static int DocCommentIds(string directory, List<MetadataReference> runtime)
	{
		const string shapes = "using System.Collections.Generic; namespace N { public class Outer<T> { public class Inner { public int f; "
			+ "public void M(ref int a, out string b, int[] c, int[,] d, List<T> e, int? n, params object[] p) { b = null; } public U G<U>(U u, T t, List<U> l) => u; "
			+ "public int P { get; set; } public int this[int i] => i; public event System.Action E; public static Inner operator +(Inner a, Inner b) => a; "
			+ "public static explicit operator int(Inner i) => 0; public Inner(int x) { } static Inner() { } ~Inner() { } } } public struct S { public unsafe void Q(int* p) { } } }";
		var tree = CSharpSyntaxTree.ParseText(shapes);
		var compilation = CSharpCompilation.Create("Shapes", new[] { tree }, runtime,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
		var path = Path.Combine(directory, "Shapes.dll");
		var emitted = compilation.Emit(path);
		if (!emitted.Success)
			throw new InvalidOperationException($"self-test source Shapes does not compile: {string.Join("; ", emitted.Diagnostics)}");
		var roslyn = new List<string>();
		void Visit(INamespaceOrTypeSymbol container)
		{
			foreach (var member in container.GetMembers())
			{
				if (member is INamespaceOrTypeSymbol inner)
					Visit(inner);
				if (member is not INamespaceSymbol and not INamedTypeSymbol && !member.IsImplicitlyDeclared)
					roslyn.Add(member.GetDocumentationCommentId()!);
			}
		}
		Visit(compilation.Assembly.GlobalNamespace);
		using var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(path);
		var cecil = assembly.MainModule.GetTypes()
			.SelectMany(t => t.Fields.Cast<Mono.Cecil.IMemberDefinition>().Concat(t.Methods).Concat(t.Properties).Concat(t.Events))
			.Select(m => IlRenames.Id((Mono.Cecil.MemberReference)m)).ToHashSet();
		var missing = roslyn.Where(id => !cecil.Contains(id)).ToList();
		var ok = roslyn.Count >= 15 && missing.Count == 0;
		Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (member renames): compiler and Cecil agree on {roslyn.Count} member IDs"
			+ (missing.Count == 0 ? "" : $"; Cecil lacks {string.Join(", ", missing)} (it has {string.Join(", ", cecil.Order())})"));
		return ok ? 0 : 1;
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
			+ "class O { public int V; } class B { public int V; } struct N { public S In; } "
			+ "class G<T> { public static int F; static G() { } } static class X { public static T Id<T>(T v) => v; public static bool Same(object a, object b) => a == b; } ";
		static string W(string body) => world + "class C : B { new int V; int[] arr; O o1, o2; object o; float f1, f2; void M(int a) { " + body + " } }";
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
			// The second review round of #104: more pairs that behave
			// differently and must not be the same paths.
			("a different value in a struct field passed by ref", W("S s = default; s.V = 1; U.Bump(ref s.V);"), W("S s = default; s.V = 2; U.Bump(ref s.V);"), "C::M", false),
			("a different value in a nested struct field passed by ref", W("S s = default; s.V = 1; N n = default; n.In = s; U.Bump(ref n.In.V);"), W("S s = default; s.V = 2; N n = default; n.In = s; U.Bump(ref n.In.V);"), "C::M", false),
			("a generic method's float result compared ordered and unordered", W("if (X.Id(f1) > X.Id(f2)) U.Use(1);"), W("if (!(X.Id(f1) <= X.Id(f2))) U.Use(1);"), "C::M", false),
			("two constructions of a generic type with a static constructor", W("int p = G<int>.F; int q = G<string>.F; U.Use(p);"), W("int p = G<int>.F; int q = G<int>.F; U.Use(p);"), "C::M", false),
			("one value boxed once and compared with itself, or boxed twice", W("object b = a; U.Use(X.Same(b, b) ? 1 : 0);"), W("U.Use(X.Same(a, a) ? 1 : 0);"), "C::M", false),
			("an array element addressed with and without readonly.", "class C { static void M<T>(T[] arr) { arr[0].ToString(); } }", "class C { static void M<T>(T[] arr) { ref T r = ref arr[0]; r.ToString(); } }", "C::M", false),
			("a signed and an unsigned byte loaded through a reference", "class C { static int M(ref sbyte v) => v; }", "class C { static int M(ref byte v) => v; }", "C::M", false),
			("two different lone surrogates", W("U.Use2(\"\\uD800\", \"\");"), W("U.Use2(\"\\uD801\", \"\");"), "C::M", false),
		};
		var failures = 0;
		var index = 0;
		// Two assemblies that both declare N.T, for a type operand that moves
		// between them.
		var library = "namespace N { public class T { } }";
		var aliased = new[]
		{
			Compile(directory, "PathsA", library, runtime).WithAliases(new[] { "LA" }),
			Compile(directory, "PathsB", library, runtime).WithAliases(new[] { "LB" }),
		};
		const string typeTest = "extern alias LA; extern alias LB; class C { static bool M(object o) { return o is {0}::N.T; } }";
		var all = cases.Select(c => (c.Name, c.Before, c.After, c.Method, c.Allowed, References: Array.Empty<MetadataReference>()))
			.Append(("a type operand from another assembly with the same name", typeTest.Replace("{0}", "LA"), typeTest.Replace("{0}", "LB"), "C::M", false, aliased));
		foreach (var (name, before, after, method, allowed, references) in all)
		{
			var folder = Path.Combine(directory, "paths" + index++);
			Directory.CreateDirectory(Path.Combine(folder, "base"));
			Directory.CreateDirectory(Path.Combine(folder, "head"));
			Compile(Path.Combine(folder, "base"), "Client", before, runtime.Concat(references).ToList());
			Compile(Path.Combine(folder, "head"), "Client", after, runtime.Concat(references).ToList());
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

	// --namespace-map (the namespace pass): the base is compared under the new
	// type names, Unity's MonoScript table and factory registrations are
	// compared decoded and sorted, and caller paths and lines are not
	// compared; anything else that changes is still a difference.
	internal static string Table(string[] entries, bool paths)
	{
		var bytes = new List<byte>();
		foreach (var entry in entries)
		{
			var parts = entry.Split('|', 2);
			var types = parts[1].Split(';');
			if (paths)
			{
				var path = Encoding.UTF8.GetBytes("\\tmp\\tree\\" + parts[0].Replace('/', '\\'));
				bytes.AddRange(BitConverter.GetBytes(types.Length).Reverse());
				bytes.AddRange(BitConverter.GetBytes(path.Length).Reverse());
				bytes.AddRange(path);
			}
			else
			{
				foreach (var type in types)
				{
					var text = Encoding.UTF8.GetBytes(type);
					bytes.AddRange(new byte[4]);
					bytes.Add((byte)text.Length);
					bytes.AddRange(text);
				}
			}
		}
		return string.Join(", ", bytes);
	}

	private static int NamespaceCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
			var mapPath = Path.Combine(directory, "map.json");
			File.WriteAllText(mapPath, """
				{ "types": [ { "assembly": "Client", "old": "Widget", "new": "Game.Ui.Widget" },
				             { "assembly": "Client", "old": "Old.Helper", "new": "Game.Core.Helper" } ],
				  "files": [ { "old": "Assets/Scripts/Assembly-CSharp/Widget.cs", "new": "Assets/Scripts/Game/Ui/Widget.cs" } ] }
				""");
			var map = IlNamespaces.Load(mapPath);
			var failures = 0;
			string? Difference(string name, string before, string after)
			{
				var folder = Path.Combine(directory, name);
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "Client", before, runtime, unsafeCode: true);
				Compile(Path.Combine(folder, "head"), "Client", after, runtime, unsafeCode: true);
				var problems = new List<string>();
				var a = IlProof.Dump(Path.Combine(folder, "base", "Client.dll"), search, namespaceMap: map, problems: problems);
				var b = IlProof.Dump(Path.Combine(folder, "head", "Client.dll"), search, namespaceMap: map, mapBase: false, problems: problems);
				return problems.Count > 0 ? string.Join("; ", problems) : IlProof.FirstDifference(a, b);
			}
			void Check(string name, string? difference, bool same)
			{
				var ok = same ? difference == null : difference != null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (namespaces): {name}: {difference?.Replace("\n", " ") ?? "identical"}");
				failures += ok ? 0 : 1;
			}

			// The same program with Widget and Old.Helper in their new namespaces,
			// Widget's file moved, Unity's generated tables written for the new
			// paths and names, in another order, and the caller line moved.
			string Program(string widgetNs, string helperNs, string path, string[] tableOrder, string key, string typeString, string call, string line, string[] hashes) => $$"""
				using System;
				using System.Collections;
				using System.Collections.Generic;
				using System.Runtime.CompilerServices;
				namespace UnityEngine { public static class TypeManagerV2 { public static void RegisterFactory(RuntimeTypeHandle t, string key, IntPtr f, int b) { } public static void RegisterType(RuntimeTypeHandle t, string label, string key, int b) { } } }
				namespace {{widgetNs}} { public class Widget : IEnumerable<Widget.Item> { public class Item { }
					public IEnumerator<Item> GetEnumerator() { yield break; } IEnumerator IEnumerable.GetEnumerator() => GetEnumerator(); } }
				namespace {{helperNs}} { [AttributeUsage(AttributeTargets.All)] public class Helper : Attribute { public Helper(Type t) { }
					public static void Log(string m, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) { } } }
				[{{helperNs}}.Helper(typeof({{widgetNs}}.Widget))]
				public class Caller { public object Make() { {{helperNs}}.Helper.Log("x", "{{path}}", {{line}}); return Type.GetType("{{typeString}}"); }
					public int Count({{widgetNs}}.Widget w) { int n = 0; foreach (var i in w) n++; {{call}}; return n; } }
				internal class UnitySourceGeneratedAssemblyMonoScriptTypes_v1
				{
					private struct MonoScriptData { public byte[] FilePathsData; public byte[] TypesData; public int TotalTypes; public int TotalFiles; public bool IsEditorOnly; }
					private static MonoScriptData Get()
					{
						MonoScriptData result = default;
						result.FilePathsData = new byte[] { {{Table(tableOrder, paths: true)}} };
						result.TypesData = new byte[] { {{Table(tableOrder, paths: false)}} };
						result.TotalFiles = 2;
						result.TotalTypes = 3;
						result.IsEditorOnly = false;
						return result;
					}
				}
				internal static unsafe class Client__SFR
				{
					private static object {{hashes[0]}}() => new {{widgetNs}}.Widget();
					private static void {{hashes[1]}}() => UnityEngine.TypeManagerV2.RegisterFactory(typeof({{widgetNs}}.Widget).TypeHandle, "{{key}}", (IntPtr)(delegate*<object>)&{{hashes[0]}}, 0);
					private static object {{hashes[2]}}() => new Caller();
					private static void {{hashes[3]}}() => UnityEngine.TypeManagerV2.RegisterFactory(typeof(Caller).TypeHandle, "Client____Caller", (IntPtr)(delegate*<object>)&{{hashes[2]}}, 0);
					private static void Register_0() { {{(hashes[1].CompareTo(hashes[3]) < 0 ? hashes[1] + "(); " + hashes[3] + "();" : hashes[3] + "(); " + hashes[1] + "();")}} }
				}
				""";
			// "path|types;..." entries of a MonoScript table, encoded as the generator does.
			var oldTable = new[] { "Assets/Scripts/Assembly-CSharp/Caller.cs||Caller", "Assets/Scripts/Assembly-CSharp/Widget.cs||Widget;Widget|Item" };
			var newTable = new[] { "Assets/Scripts/Assembly-CSharp/Caller.cs||Caller", "Assets/Scripts/Game/Ui/Widget.cs|Game.Ui|Widget;Game.Ui.Widget|Item" };
			var before = Program("Glob", "Old", "/tmp/tree/Assets/Scripts/Assembly-CSharp/Widget.cs", oldTable, "Client____Widget", "Widget, Client",
				"w.GetEnumerator()", "10", new[] { "FAAAA", "FBBBB", "FCCCC", "FDDDD" }).Replace("namespace Glob { ", "").Replace("Glob.", "")
				.Replace("} }\nnamespace Old", "}\nnamespace Old");
			string After(string table = "", string key = "Client____Game__Ui__Widget", string typeString = "Game.Ui.Widget, Client", string call = "w.GetEnumerator()") =>
				Program("Game.Ui", "Game.Core", "/tmp/tree/Assets/Scripts/Game/Ui/Widget.cs", table == "" ? newTable.Reverse().ToArray() : newTable.Select(t => t.Replace("Item", table)).ToArray(),
					key, typeString, call, "12", new[] { "FZZZZ", "FYYYY", "FCCCC", "FDDDD" });
			Check("types in new namespaces, a file moved, generated tables reordered and renamed", Difference("same", before, After()), same: true);
			Check("a call that changed", Difference("call", before, After(call: "w.ToString()")), same: false);
			Check("a MonoScript table that names another nested type", Difference("table", before, After(table: "Other")), same: false);
			Check("a factory key for another type", Difference("key", before, After(key: "Client____Game__Ui__Other")), same: false);
			Check("a type name string for another namespace", Difference("string", before, After(typeString: "Game.Other.Widget, Client")), same: false);

			// A namespace long enough to take the TypesData array past 127 bytes:
			// its length was ldc.i4.s and is now ldc.i4, which moves the offsets
			// after it.
			const string longNs = "Game.Ui.Widgets.With.A.Namespace.Long.Enough.To.Grow.The.Types.Table";
			var longMapPath = Path.Combine(directory, "long-map.json");
			File.WriteAllText(longMapPath, $$"""
				{ "types": [ { "assembly": "Client", "old": "Widget", "new": "{{longNs}}.Widget" },
				             { "assembly": "Client", "old": "Old.Helper", "new": "Game.Core.Helper" } ],
				  "files": [ { "old": "Assets/Scripts/Assembly-CSharp/Widget.cs", "new": "Assets/Scripts/Game/Ui/Widget.cs" } ] }
				""");
			var longMap = IlNamespaces.Load(longMapPath);
			var longTable = new[] { "Assets/Scripts/Assembly-CSharp/Caller.cs||Caller", $"Assets/Scripts/Game/Ui/Widget.cs|{longNs}|Widget;{longNs}.Widget|Item" };
			var longAfter = Program(longNs, "Game.Core", "/tmp/tree/Assets/Scripts/Game/Ui/Widget.cs", longTable, "Client____" + longNs.Replace(".", "__") + "__Widget",
				longNs + ".Widget, Client", "w.GetEnumerator()", "12", new[] { "FZZZZ", "FYYYY", "FCCCC", "FDDDD" });
			{
				var folder = Path.Combine(directory, "long");
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "Client", before, runtime, unsafeCode: true);
				Compile(Path.Combine(folder, "head"), "Client", longAfter, runtime, unsafeCode: true);
				var problems = new List<string>();
				var a = IlProof.Dump(Path.Combine(folder, "base", "Client.dll"), search, namespaceMap: longMap, problems: problems);
				var b = IlProof.Dump(Path.Combine(folder, "head", "Client.dll"), search, namespaceMap: longMap, mapBase: false, problems: problems);
				Check("a MonoScript table that grew past 127 bytes", problems.Count > 0 ? string.Join("; ", problems) : IlProof.FirstDifference(a, b), same: true);
				// The same head with TypesData allocated shorter than its data:
				// the array gets only the first 127 bytes (GPT on #489).
				var truncated = Path.Combine(folder, "truncated");
				Directory.CreateDirectory(truncated);
				using (var module = Mono.Cecil.ModuleDefinition.ReadModule(Path.Combine(folder, "head", "Client.dll")))
				{
					var get = module.Types.Single(t => t.Name == "UnitySourceGeneratedAssemblyMonoScriptTypes_v1").Methods.Single(m => m.Name == "Get");
					var code = get.Body.Instructions;
					var store = code.First(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Stfld && ((Mono.Cecil.FieldReference)i.Operand).Name == "TypesData");
					var length = code.Take(code.IndexOf(store)).Last(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Newarr).Previous;
					length.OpCode = Mono.Cecil.Cil.OpCodes.Ldc_I4;
					length.Operand = 127;
					module.Write(Path.Combine(truncated, "Client.dll"));
				}
				var truncatedProblems = new List<string>();
				IlProof.Dump(Path.Combine(truncated, "Client.dll"), search, namespaceMap: longMap, mapBase: false, problems: truncatedProblems);
				Check("a MonoScript table allocated shorter than its data", truncatedProblems.Count > 0 ? string.Join("; ", truncatedProblems) : null, same: false);
			}

			// An assembly whose name has a dot (a test assembly): its keys write
			// the dot as "__", and with few types the generator calls each
			// registration from Register itself, in type name order, which a
			// namespace changes.
			var dottedMapPath = Path.Combine(directory, "dotted-map.json");
			File.WriteAllText(dottedMapPath, """
				{ "types": [ { "assembly": "My.Client", "old": "Probe", "new": "My.Tests.Probe" } ], "files": [] }
				""");
			var dottedMap = IlNamespaces.Load(dottedMapPath);
			string Dotted(string probeNs, string probeKey, bool probeFirst, string other = "Other", string? register = null, string? audit = null, string? rp = null) => $$"""
				using System;
				namespace UnityEngine { public static class TypeManagerV2 { public static void RegisterFactory(RuntimeTypeHandle t, string key, IntPtr f, int b) { } public static void RegisterType(RuntimeTypeHandle t, string label, string key, int b) { } } }
				namespace {{probeNs}} { public class Probe { } }
				public class {{other}} { }
				internal static unsafe class My__Client__SFR
				{
					public static bool Both;
					public static string AuditKey;
					private static object FP() => new {{probeNs}}.Probe();
					private static void RP() { {{rp ?? ((audit == null ? "" : "AuditKey = \"" + audit + "\"; ") + "UnityEngine.TypeManagerV2.RegisterFactory(typeof(" + probeNs + ".Probe).TypeHandle, \"" + probeKey + "\", (IntPtr)(delegate*<object>)&FP, 0);")}} }
					private static object FO() => new {{other}}();
					private static void RO() => UnityEngine.TypeManagerV2.RegisterFactory(typeof({{other}}).TypeHandle, "My__Client____{{other}}", (IntPtr)(delegate*<object>)&FO, 0);
					internal static void Register() { {{register ?? (probeFirst ? "RP(); RO();" : "RO(); RP();")}} }
				}
				""".Replace("namespace  { public class Probe { } }", "public class Probe { }").Replace(" .Probe", " Probe").Replace("(.Probe)", "(Probe)");
			string? DottedDifference(string name, string before, string after)
			{
				var folder = Path.Combine(directory, name);
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "My.Client", before, runtime, unsafeCode: true);
				Compile(Path.Combine(folder, "head"), "My.Client", after, runtime, unsafeCode: true);
				var problems = new List<string>();
				var a = IlProof.Dump(Path.Combine(folder, "base", "My.Client.dll"), search, namespaceMap: dottedMap, problems: problems);
				var b = IlProof.Dump(Path.Combine(folder, "head", "My.Client.dll"), search, namespaceMap: dottedMap, mapBase: false, problems: problems);
				return problems.Count > 0 ? string.Join("; ", problems) : IlProof.FirstDifference(a, b);
			}
			var dottedBefore = Dotted("", "My__Client____Probe", probeFirst: false);
			Check("a dotted assembly's keys and its registrations called from Register in another order",
				DottedDifference("dotted", dottedBefore, Dotted("My.Tests", "My__Client____My__Tests__Probe", probeFirst: true)), same: true);
			Check("a dotted assembly's key for another type",
				DottedDifference("dotted-key", dottedBefore, Dotted("My.Tests", "My__Client____My__Tests__Other", probeFirst: true)), same: false);
			// GPT's counterexamples on #489. A branch into the run of calls
			// makes their order decide which type a path registers: the calls
			// stay in order there.
			Check("registrations a branch enters in the middle, in another order",
				DottedDifference("dotted-branch", Dotted("", "My__Client____Probe", probeFirst: false, register: "if (Both) RO(); RP();"),
					Dotted("My.Tests", "My__Client____My__Tests__Probe", probeFirst: true, register: "if (Both) RP(); RO();")), same: false);
			// Only the string passed as the key is a key: one the registration
			// stores in a field must stay as it was (GPT on #489).
			var auditBefore = Dotted("", "My__Client____Probe", probeFirst: false, audit: "My__Client____Probe");
			Check("a key-shaped string stored in a field, written for the new name",
				DottedDifference("dotted-audit-moved", auditBefore,
					Dotted("My.Tests", "My__Client____My__Tests__Probe", probeFirst: true, audit: "My__Client____My__Tests__Probe")), same: false);
			Check("a key-shaped string stored in a field, kept as it was",
				DottedDifference("dotted-audit-kept", auditBefore,
					Dotted("My.Tests", "My__Client____My__Tests__Probe", probeFirst: true, audit: "My__Client____Probe")), same: true);
			// A key string that a dup also hands to a field store is compared as
			// written, and so is any string of a registration overload other
			// than Unity's two (GPT's third pass on #489).
			string Dup(string ns, string key) => $"UnityEngine.TypeManagerV2.RegisterFactory(typeof({ns}Probe).TypeHandle, AuditKey = \"{key}\", (IntPtr)(delegate*<object>)&FP, 0);";
			Check("a key that a dup also stores in a field, written for the new name",
				DottedDifference("dotted-dup", Dotted("", "My__Client____Probe", probeFirst: false, rp: Dup("", "My__Client____Probe")),
					Dotted("My.Tests", "My__Client____My__Tests__Probe", probeFirst: true, rp: Dup("My.Tests.", "My__Client____My__Tests__Probe"))), same: false);
			string TwoStrings(string ns, string label, string key) => $"UnityEngine.TypeManagerV2.RegisterType(typeof({ns}Probe).TypeHandle, \"{label}\", \"{key}\", 0);";
			Check("another overload's first string written for the new name",
				DottedDifference("dotted-overload", Dotted("", "My__Client____Probe", probeFirst: false, rp: TwoStrings("", "My__Client____Probe", "probe")),
					Dotted("My.Tests", "My__Client____My__Tests__Probe", probeFirst: true,
						rp: TwoStrings("My.Tests.", "My__Client____My__Tests__Probe", "probe"))), same: false);
			// A key is a flat string: an unmoved type whose name starts like a
			// moved type's key keeps its key.
			var childBefore = Dotted("", "My__Client____Probe", probeFirst: false, other: "Probe__Child");
			Check("an unmoved type whose key starts like a moved type's",
				DottedDifference("dotted-child", childBefore, Dotted("My.Tests", "My__Client____My__Tests__Probe", probeFirst: true, other: "Probe__Child")), same: true);
			Check("an unmoved type's key written as if it had moved",
				DottedDifference("dotted-child-moved", childBefore,
					Dotted("My.Tests", "My__Client____My__Tests__Probe", probeFirst: true, other: "Probe__Child")
						.Replace("\"My__Client____Probe__Child\"", "\"My__Client____My__Tests__Probe__Child\"")), same: false);
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// --drop-attribute (H3c): the attributes of the named type are left out
	// of both builds; any other difference still counts.
	private static int DropAttributeCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
			const string attributes = "namespace UnityEngine.Serialization { public sealed class FormerlySerializedAsAttribute : System.Attribute "
				+ "{ public FormerlySerializedAsAttribute(string o) { } } }\n"
				+ "public sealed class OtherAttribute : System.Attribute { public OtherAttribute(string o) { } }\n";
			var drop = new[] { "UnityEngine.Serialization.FormerlySerializedAsAttribute" };
			var failures = 0;
			void Check(string name, string before, string after, bool same, string[]? dropped)
			{
				var folder = Path.Combine(directory, name);
				Directory.CreateDirectory(Path.Combine(folder, "base"));
				Directory.CreateDirectory(Path.Combine(folder, "head"));
				Compile(Path.Combine(folder, "base"), "Client", attributes + before, runtime);
				Compile(Path.Combine(folder, "head"), "Client", attributes + after, runtime);
				var output = new StringWriter();
				var previous = Console.Out;
				Console.SetOut(output);
				int code;
				try
				{
					code = IlProof.Run(Path.Combine(folder, "base", "Client.dll"), Path.Combine(folder, "head", "Client.dll"), null, search, dropAttributes: dropped);
				}
				finally
				{
					Console.SetOut(previous);
				}
				var ok = same ? code == 0 : code != 0;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (drop attribute): {name}: {output.ToString().Trim().Replace("\n", " ")}");
				failures += ok ? 0 : 1;
			}
			const string withAttribute = "public class C { [UnityEngine.Serialization.FormerlySerializedAs(\"a\")] public int A; public int Get() => A; }";
			const string without = "public class C { public int A; public int Get() => A; }";
			Check("the attributes deleted", withAttribute, without, same: true, drop);
			Check("the attributes deleted, without --drop-attribute", withAttribute, without, same: false, null);
			Check("another attribute deleted", "public class C { [Other(\"a\")] public int A; public int Get() => A; }", without, same: false, drop);
			Check("a body changed as well", withAttribute, "public class C { public int A; public int Get() => -A; }", same: false, drop);
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	// --split-names (IlSplit): a base that compiles Game and Desktop code into
	// one assembly (Client) is the same as a head that compiles them into two
	// (Game, Desktop), with Unity's MonoScript tables, factory registrations
	// and the compiler's private data merged over the parts, and another
	// assembly (User) the same when only its references' scopes and the listed
	// strings change. Anything else is a difference.
	private static int SplitCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var engine = Compile(directory, "Engine",
				"namespace UnityEngine { public static class TypeManagerV2 { public static void RegisterFactory(System.RuntimeTypeHandle t, string key, System.IntPtr f, bool b) { } } }",
				runtime);
			var references = runtime.Append(engine).ToList();
			var names = new[] { "Client", "Game", "Desktop" };
			var failures = 0;

			const string game = "namespace Game { public class Widget { public static readonly byte[] Bytes = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }; public int Size() => Bytes.Length; } }\n";
			string Desktop(string body = "w.Size() + Bytes.Length") =>
				$"namespace Desk {{ public class Capture {{ public static readonly byte[] Bytes = {{ 9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 1, 2 }}; public int Run(Game.Widget w) => {body}; }} }}\n";
			// Unity's generated classes for an assembly: the MonoScript table of
			// its files ("path|namespace|Name") and a factory registration per
			// type, in chunks of one, or called from Register itself as the
			// generator does for an assembly with few types.
			string Generated(string assembly, (string Path, string Ns, string Name)[] files, string? key = null, bool chunked = true)
			{
				var prefix = assembly.Replace('.', '_') + "____";
				var paths = new List<byte>();
				var types = new List<byte>();
				foreach (var (path, ns, name) in files)
				{
					var text = Encoding.UTF8.GetBytes("\\tmp\\tree\\" + path.Replace('/', '\\'));
					paths.AddRange(BitConverter.GetBytes(1).Reverse());
					paths.AddRange(BitConverter.GetBytes(text.Length).Reverse());
					paths.AddRange(text);
					var entry = Encoding.UTF8.GetBytes(ns + "|" + name);
					types.AddRange(new byte[4]);
					types.Add((byte)entry.Length);
					types.AddRange(entry);
				}
				var registrations = files.Select((f, i) =>
					$"private static object F{i}() => new {f.Ns}.{f.Name}();\n"
					+ $"private static void R{i}() => UnityEngine.TypeManagerV2.RegisterFactory(typeof({f.Ns}.{f.Name}).TypeHandle, \"{key ?? prefix + f.Ns + "__" + f.Name}\", (System.IntPtr)(delegate*<object>)&F{i}, false);\n"
					+ (chunked ? $"private static void Register_{i}() {{ R{i}(); }}\n" : ""));
				return $$"""
					[System.Runtime.CompilerServices.CompilerGenerated]
					internal class UnitySourceGeneratedAssemblyMonoScriptTypes_v1
					{
						private struct MonoScriptData { public byte[] FilePathsData; public byte[] TypesData; public int TotalTypes; public int TotalFiles; public bool IsEditorOnly; }
						private static MonoScriptData Get()
						{
							MonoScriptData result = default;
							result.FilePathsData = new byte[] { {{string.Join(", ", paths)}} };
							result.TypesData = new byte[] { {{string.Join(", ", types)}} };
							result.TotalFiles = {{files.Length}};
							result.TotalTypes = {{files.Length}};
							result.IsEditorOnly = false;
							return result;
						}
					}
					[System.Runtime.CompilerServices.CompilerGenerated]
					internal static unsafe class {{assembly.Replace('.', '_')}}__SFR
					{
						{{string.Concat(registrations)}}
						internal static void Register() { {{string.Concat(files.Select((_, i) => chunked ? $"Register_{i}(); " : $"R{i}(); "))}} }
					}
					""";
			}
			var widgetFile = ("Assets/Scripts/Game/Widget.cs", "Game", "Widget");
			var captureFile = ("Assets/Scripts/Desktop/Capture.cs", "Desk", "Capture");
			const string user = "public class Probe { public object Find() => System.Type.GetType(\"Game.Widget, ASSEMBLY\"); public string Label() => \"LABEL\"; public int Use(Game.Widget w) => w.Size(); }\n";
			var migration = new IlSplit.StringMigration("User", "Probe::Find", "Game.Widget, Client", "Game.Widget, Game");

			string? Prove(string name, string clientExtra = "", string gameExtra = "", string desktopBody = "w.Size() + Bytes.Length", string desktopExtra = "",
				string? gameKey = null, string userAssembly = "Game", string userLabel = "x", IlSplit.StringMigration[]? strings = null, string? userBase = null,
				string? userHead = null, bool keepOldNames = false, string? clientResource = null, string? gameResource = null)
			{
				var folder = Path.Combine(directory, name);
				var before = Path.Combine(folder, "base");
				var after = Path.Combine(folder, "head");
				Directory.CreateDirectory(before);
				Directory.CreateDirectory(after);
				var client = Compile(before, "Client", game + Desktop() + clientExtra + Generated("Client", new[] { widgetFile, captureFile }), references, unsafeCode: true, optimize: true,
					resource: clientResource);
				Compile(before, "User", userBase ?? user.Replace("ASSEMBLY", "Client").Replace("LABEL", "x"), references.Append(client).ToList(), optimize: true);
				var gamePart = Compile(after, "Game", game + gameExtra + Generated("Game", new[] { widgetFile }, gameKey), references, unsafeCode: true, optimize: true,
					resource: gameResource);
				Compile(after, "Desktop", Desktop(desktopBody) + desktopExtra + Generated("Desktop", new[] { captureFile }, chunked: false), references.Append(gamePart).ToList(), unsafeCode: true, optimize: true);
				Compile(after, "User", userHead ?? user.Replace("ASSEMBLY", userAssembly).Replace("LABEL", userLabel), references.Append(gamePart).ToList(), optimize: true);
				var search = new List<string> { directory, Path.GetDirectoryName(typeof(object).Assembly.Location)! };
				var list = strings ?? new[] { migration };
				var split = IlSplit.Prove(Path.Combine(before, "Client.dll"), new[] { Path.Combine(after, "Game.dll"), Path.Combine(after, "Desktop.dll") },
					names, list, atMost: false, search.Append(before).ToList(), keepOldNames);
				var other = IlSplit.Prove(Path.Combine(before, "User.dll"), new[] { Path.Combine(after, "User.dll") }, names, list, atMost: false,
					search.Append(before).ToList(), keepOldNames);
				return IlSplit.Difference(split.Problems, split.Base, split.Head) ?? IlSplit.Difference(other.Problems, other.Base, other.Head);
			}
			void Check(string name, string? difference, bool same)
			{
				var ok = same ? difference == null : difference != null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (split): {name}: {difference?.Replace("\n", " ") ?? "identical"}");
				failures += ok ? 0 : 1;
			}

			Check("one assembly split in two, with its tables, registrations and private data merged, and a listed string", Prove("same"), same: true);
			Check("a listed string the head left as it was", Prove("unmigrated", userAssembly: "Client"), same: false);
			Check("a listed string that is not there", Prove("absent", strings: new[] { migration with { Member = "Probe::Label" } }), same: false);
			Check("another string changed", Prove("other-string", userLabel: "y"), same: false);
			Check("a body changed in a part", Prove("body", desktopBody: "w.Size() - Bytes.Length"), same: false);
			Check("a type in two parts", Prove("twice", clientExtra: "namespace Shared { public class Dup { } }\n",
				gameExtra: "namespace Shared { public class Dup { } }\n", desktopExtra: "namespace Shared { public class Dup { } }\n"), same: false);
			Check("a type left out of the parts", Prove("missing", clientExtra: "namespace Desk { public class Extra { } }\n"), same: false);
			Check("a factory key for another type", Prove("key", gameKey: "Game____Game__Other"), same: false);
			// An embedded resource is compared by its contents, not only its name.
			Check("an embedded resource moved to a part as it was", Prove("resource", clientResource: "motion 10", gameResource: "motion 10"), same: true);
			Check("an embedded resource with other contents", Prove("resource-changed", clientResource: "motion 10", gameResource: "motion 20"), same: false);
			// Strings that name the split assemblies read the same in both dumps
			// when the rewrite missed them or sent them to the wrong part.
			const string probe = "public class Probe { public object Find() => System.Type.GetType(\"NAME\"); public const string Name = \"CONST\"; }\n";
			string Probe(string name, string constant = "Client.Data") => probe.Replace("NAME", name).Replace("CONST", constant);
			var none = Array.Empty<IlSplit.StringMigration>();
			Check("a string that still names the split assembly", Prove("missed", strings: none,
				userBase: Probe("Game.Widget, Client"), userHead: Probe("Game.Widget, Client")), same: false);
			Check("a name with no space after the comma, as the CLR also reads it", Prove("missed-tight", strings: none,
				userBase: Probe("Game.Widget,Client"), userHead: Probe("Game.Widget,Client")), same: false);
			Check("a name with spaces around the assembly", Prove("missed-loose", strings: none,
				userBase: Probe("Game.Widget ,  Client , Version=0.0.0.0"), userHead: Probe("Game.Widget ,  Client , Version=0.0.0.0")), same: false);
			Check("a constant that is the split assembly's name", Prove("missed-name", strings: none,
				userBase: Probe("Game.Widget, Game", "Client"), userHead: Probe("Game.Widget, Game", "Client")), same: false);
			Check("the same, in a dry run that keeps the old names", Prove("dry-run", strings: none,
				userBase: Probe("Game.Widget, Client"), userHead: Probe("Game.Widget, Client"), keepOldNames: true), same: true);
			Check("a listed string sent to the wrong part", Prove("wrong-part",
				strings: new[] { new IlSplit.StringMigration("User", "Probe::Find", "Desk.Capture, Client", "Desk.Capture, Game") },
				userBase: Probe("Desk.Capture, Client"), userHead: Probe("Desk.Capture, Game")), same: false);
			Check("a game type marked [CompilerGenerated] in two parts", Prove("generated-attribute",
				clientExtra: "namespace Shared { [System.Runtime.CompilerServices.CompilerGenerated] public class H { public int A() => 1; public int B() => 2; } }\n",
				gameExtra: "namespace Shared { [System.Runtime.CompilerServices.CompilerGenerated] public class H { public int A() => 1; } }\n",
				desktopExtra: "namespace Shared { [System.Runtime.CompilerServices.CompilerGenerated] public class H { public int B() => 2; } }\n"), same: false);
			// An allowlist entry may only move a name from the split assembly
			// to one of its parts, for the same type and qualifiers.
			IlSplit.StringMigration[] Entry(string old, string @new, string member = "Probe::Find") => new[] { new IlSplit.StringMigration("User", member, old, @new) };
			Check("an entry that sends a name to another type", Prove("entry-type", strings: Entry("Game.Widget, Client", "Desk.Capture, Game"),
				userBase: Probe("Game.Widget, Client"), userHead: Probe("Desk.Capture, Game")), same: false);
			Check("an entry that sends a name to no part", Prove("entry-part", strings: Entry("Game.Widget, Client", "Game.Widget, Gam"),
				userBase: Probe("Game.Widget, Client"), userHead: Probe("Game.Widget, Gam")), same: false);
			Check("an entry that sends the bare name to no part", Prove("entry-bare", strings: Entry("Client", "Gam", "Probe"),
				userBase: Probe("Game.Widget, Game", "Client"), userHead: Probe("Game.Widget, Game", "Gam")), same: false);
			Check("an entry that changes the version", Prove("entry-version",
				strings: Entry("Game.Widget, Client, Version=0.0.0.0", "Game.Widget, Game, Version=1.0.0.0"),
				userBase: Probe("Game.Widget, Client, Version=0.0.0.0"), userHead: Probe("Game.Widget, Game, Version=1.0.0.0")), same: false);
			const string qualifiers = ", Version=0.0.0.0, Culture=neutral, PublicKeyToken=null";
			Check("an entry for a version-qualified name, which the split refuses", Prove("entry-qualified",
				strings: Entry("Game.Widget, Client" + qualifiers, "Game.Widget, Game" + qualifiers),
				userBase: Probe("Game.Widget, Client" + qualifiers), userHead: Probe("Game.Widget, Game" + qualifiers)), same: false);
			Check("a full identity of the split assembly left in the head", Prove("full-identity", strings: none,
				userBase: Probe("Game.Widget, Game", "Client" + qualifiers), userHead: Probe("Game.Widget, Game", "Client" + qualifiers)), same: false);
			Check("a generic name holding the split assembly left in the head", Prove("generic-name", strings: none,
				userBase: Probe("System.Collections.Generic.List`1[[Game.Widget, Client]], mscorlib"), userHead: Probe("System.Collections.Generic.List`1[[Game.Widget, Client]], mscorlib")), same: false);
			const string described = "[System.ComponentModel.Description(\"Game.Widget, Client\")]\n";
			Check("an attribute argument that still names the split assembly", Prove("attribute", strings: none,
				userBase: described + Probe("Game.Widget, Game"), userHead: described + Probe("Game.Widget, Game")), same: false);
			const string granted = "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Client\")]\n";
			Check("an assembly that still grants its internals to the split assembly", Prove("granted", strings: none,
				userBase: granted + Probe("Game.Widget, Game"), userHead: granted + Probe("Game.Widget, Game")), same: true);
			const string typeGranted = "[System.ComponentModel.Description(\"Client\")]\n";
			Check("a type attribute that is the split assembly's name", Prove("type-attribute", strings: none,
				userBase: typeGranted + Probe("Game.Widget, Game"), userHead: typeGranted + Probe("Game.Widget, Game")), same: false);
			string? extra;
			try
			{
				var folder = Path.Combine(directory, "same");
				IlSplit.Prove(Path.Combine(folder, "base", "Client.dll"), new[] { Path.Combine(folder, "head", "Game.dll"), Path.Combine(folder, "head", "Desktop.dll") },
					names.Append("Extra").ToArray(), Array.Empty<IlSplit.StringMigration>(), atMost: false, new List<string> { directory });
				extra = null;
			}
			catch (ArgumentException e)
			{
				extra = e.Message;
			}
			Check("a split name that is no part", extra, same: false);
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	internal static MetadataReference Compile(string directory, string name, string source, List<MetadataReference> references, bool unsafeCode = false,
		bool optimize = false, string? resource = null)
	{
		var compilation = CSharpCompilation.Create(name,
			new[] { CSharpSyntaxTree.ParseText(source) },
			references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, allowUnsafe: unsafeCode,
				optimizationLevel: optimize ? OptimizationLevel.Release : OptimizationLevel.Debug));
		var path = Path.Combine(directory, name + ".dll");
		// An embedded resource "data.txt" with the given text.
		var resources = resource == null ? null
			: new[] { new ResourceDescription("data.txt", () => new MemoryStream(Encoding.UTF8.GetBytes(resource)), isPublic: true) };
		var result = compilation.Emit(path, manifestResources: resources);
		if (!result.Success)
			throw new InvalidOperationException($"self-test source {name} does not compile: {string.Join("; ", result.Diagnostics)}");
		return MetadataReference.CreateFromFile(path);
	}

	private static int UnnestCases()
	{
		var directory = Path.Combine(Path.GetTempPath(), "sourceproof-selftest-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		try
		{
			var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
				.Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
			var failures = 0;
			IlNamespaces.Map Map(string newName)
			{
				var path = Path.Combine(directory, newName + ".json");
				File.WriteAllText(path, $$"""
					{ "types": [ { "assembly": "Client", "old": "Game.Outer/Kind", "new": "Game.{{newName}}" } ], "files": [] }
					""");
				return IlNamespaces.Load(path);
			}
			// The differences of Client and of User, which refers to it.
			string? Difference(string name, (string Client, string User) before, (string Client, string User) after, IlNamespaces.Map map)
			{
				var folder = Path.Combine(directory, name);
				var differences = new List<string>();
				foreach (var (side, sources) in new[] { ("base", before), ("head", after) })
				{
					var output = Path.Combine(folder, side);
					Directory.CreateDirectory(output);
					var client = Compile(output, "Client", sources.Client, runtime);
					Compile(output, "User", sources.User, runtime.Append(client).ToList());
				}
				foreach (var assembly in new[] { "Client", "User" })
				{
					var problems = new List<string>();
					var a = IlProof.Dump(Path.Combine(folder, "base", assembly + ".dll"), new List<string> { Path.Combine(folder, "base"), Path.GetDirectoryName(typeof(object).Assembly.Location)! },
						namespaceMap: map, problems: problems);
					var b = IlProof.Dump(Path.Combine(folder, "head", assembly + ".dll"), new List<string> { Path.Combine(folder, "head"), Path.GetDirectoryName(typeof(object).Assembly.Location)! },
						namespaceMap: map, mapBase: false, problems: problems);
					var difference = problems.Count > 0 ? string.Join("; ", problems) : IlProof.FirstDifference(a, b);
					if (difference != null)
						differences.Add(assembly + ": " + difference);
				}
				return differences.Count == 0 ? null : string.Join(" | ", differences);
			}
			void Check(string name, string? difference, bool same)
			{
				var ok = same ? difference == null : difference != null;
				Console.WriteLine($"{(ok ? "ok  " : "FAIL")} il (unnest): {name}: {difference?.Replace("\n", " ") ?? "identical"}");
				failures += ok ? 0 : 1;
			}

			// One program, with Kind nested in Outer (before) or at the top level
			// (after): signatures, a generic argument, typeof in code and in an
			// attribute, enum arithmetic, a type name string and Unity's MonoScript
			// table, whose file lists Kind under Outer or on its own.
			string Client(bool nested, string enumBody = "A, B = 5", string typeString = "", string table = "") => $$"""
				using System;
				using System.Collections.Generic;
				namespace Game
				{
					[AttributeUsage(AttributeTargets.All)] public class Tag : Attribute { public Tag(Type t) { } }
					public class Outer
					{
						{{(nested ? $"public enum Kind {{ {enumBody} }}" : "")}}
						public Kind Current;
						public List<Kind> All = new List<Kind>();
						public static Kind Parse(string s) => (Kind)Enum.Parse(typeof(Kind), s);
						public object Find() => Type.GetType("{{(typeString.Length > 0 ? typeString : nested ? "Game.Outer+Kind, Client" : "Game.Kind, Client")}}");
					}
					{{(nested ? "" : $"public enum Kind {{ {enumBody} }}")}}
					[Tag(typeof({{(nested ? "Outer.Kind" : "Kind")}}))] public class Holder { public {{(nested ? "Outer.Kind" : "Kind")}} K = {{(nested ? "Outer.Kind" : "Kind")}}.B; }
				}
				internal class UnitySourceGeneratedAssemblyMonoScriptTypes_v1
				{
					private struct MonoScriptData { public byte[] FilePathsData; public byte[] TypesData; public int TotalTypes; public int TotalFiles; public bool IsEditorOnly; }
					private static MonoScriptData Get()
					{
						MonoScriptData result = default;
						result.FilePathsData = new byte[] { {{Table(table.Length > 0 ? table : nested ? "Game|Outer;Game|Holder;Game|Tag;Game.Outer|Kind" : "Game|Outer;Game|Holder;Game|Tag;Game|Kind", paths: true)}} };
						result.TypesData = new byte[] { {{Table(table.Length > 0 ? table : nested ? "Game|Outer;Game|Holder;Game|Tag;Game.Outer|Kind" : "Game|Outer;Game|Holder;Game|Tag;Game|Kind", paths: false)}} };
						result.TotalFiles = 1;
						result.TotalTypes = 4;
						return result;
					}
				}
				""";
			string User(bool nested, string returns = "") => $$"""
				namespace Game
				{
					public class User
					{
						public {{(returns.Length > 0 ? returns : nested ? "Outer.Kind" : "Kind")}} Get(Outer o) => {{(returns.Length > 0 ? "(" + returns + ")" : "")}}o.Current;
						public int Sum(Outer o) => (int){{(nested ? "Outer.Kind" : "Kind")}}.B + (int)Outer.Parse("A") + o.All.Count;
					}
				}
				""";
			// The one file's MonoScript entry: its types, as the generator encodes them.
			string Table(string types, bool paths)
			{
				var bytes = new List<byte>();
				var names = types.Split(';');
				if (paths)
				{
					var path = Encoding.UTF8.GetBytes("\\tmp\\tree\\Assets\\Scripts\\Game\\Outer.cs");
					bytes.AddRange(BitConverter.GetBytes(names.Length).Reverse());
					bytes.AddRange(BitConverter.GetBytes(path.Length).Reverse());
					bytes.AddRange(path);
				}
				else
				{
					foreach (var name in names)
					{
						var text = Encoding.UTF8.GetBytes(name);
						bytes.AddRange(new byte[4]);
						bytes.Add((byte)text.Length);
						bytes.AddRange(text);
					}
				}
				return string.Join(", ", bytes);
			}

			var map = Map("Kind");
			var before = (Client(nested: true), User(nested: true));
			Check("a nested type moved to the top level, with every reference, its type string and its MonoScript entry",
				Difference("same", before, (Client(nested: false), User(nested: false)), map), same: true);
			Check("the moved type's members changed", Difference("members", before, (Client(nested: false, enumBody: "A, B = 6"), User(nested: false)), map), same: false);
			Check("a signature in another assembly that changed", Difference("signature", before, (Client(nested: false), User(nested: false, returns: "int")), map), same: false);
			Check("a type name string left for the nested type",
				Difference("string", before, (Client(nested: false, typeString: "Game.Outer+Kind, Client"), User(nested: false)), map), same: false);
			// Type.GetType finds no type by the dotted name, so the base's string
			// must not be read as the moved nested type's.
			Check("a dotted type name string in the base, which named no type",
				Difference("dotted", (Client(nested: true, typeString: "Game.Outer.Kind, Client"), User(nested: true)), (Client(nested: false), User(nested: false)), map),
				same: false);
			Check("a MonoScript table that still lists the type under Outer",
				Difference("table", before, (Client(nested: false, table: "Game|Outer;Game|Holder;Game|Tag;Game.Outer|Kind"), User(nested: false)), map), same: false);
			Check("the map names another new name", Difference("name", before, (Client(nested: false), User(nested: false)), Map("Kinds")), same: false);
			return failures;
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
