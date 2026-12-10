using System.Text;
using FormatShared;
using NamespacePass;

namespace AssemblySplit;

// H4d: how Assembly-CSharp splits into RiseAndSwine.Game, .Desktop,
// .ThirdParty.E2d and .ThirdParty.MentalTools (Groups), measured with the
// compiler instead of by reading files.
//
//   AssemblySplit graph   --root REPO [--inputs SNAPSHOT] [--player-dag 200000P] [--layout JSON] [--plan JSON] [--place FILE.cs=ASSEMBLY ...] [--define SYMBOL ...] [--detail]
//   AssemblySplit compile --root REPO [--inputs SNAPSHOT] [--player-dag 200000P] [--layout JSON] [--plan JSON] [--place FILE.cs=ASSEMBLY ...] [--define SYMBOL ...]
//   AssemblySplit runtime --root REPO [--inputs SNAPSHOT] [--layout JSON] [--plan JSON] [--place FILE.cs=ASSEMBLY ...]
//   AssemblySplit sites   --root REPO [--inputs SNAPSHOT] --out JSON [--after-split]
//   AssemblySplit self-test
//
// --place puts a file in another planned assembly than its layout entry or
// folder says, to measure a proposed move before making it. --plan reads
// another plan than plan.json, such as plan-2a.json for the moves after the
// split (an assembly planned in a folder inside Game takes that folder, as
// its asmdef will). --define adds a
// scripting define to the player configurations (DEVELOPMENT_BUILD for the
// capture build, RS_PLAYER_REPLAY for MacReplayBuild).
//
// `graph` binds every name in Assembly-CSharp in each configuration (Editor,
// and with --player-dag the macOS and iOS IL2CPP players) and prints every
// reference from one planned assembly to another: the edges the plan allows
// and, with file:line, the ones it does not, which must be cut before the
// asmdefs exist. It also lists internal members used across a planned
// boundary, partial types split across two, and the package assemblies each
// planned assembly uses (its asmdef references).
// `compile` compiles each planned assembly on its own with only the references
// the plan gives it, in every configuration, and prints the errors: it must
// print "no errors" before the asmdef PR, which compile-check.py cannot test
// until Unity has compiled the new assemblies once.
// `runtime` lists the code in every assembly Unity compiles that finds a type
// or an assembly at run time (Type.GetType, Assembly.GetType, Type.Assembly,
// GetAssemblies) and, for a constant type name, the planned assembly the type
// is in: the sites a split can break without a compile error.
// `sites` writes what the split step itself rewrites in C# (Sites): the
// literals that name Assembly-CSharp, their new text, and the string changes
// in the IL, for tools/format/assembly_split.py.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
		{
			Console.Error.WriteLine($"assemblysplit: {e.Message}");
			return 1;
		}
	}

	private static int Run(string[] args)
	{
		if (args is ["self-test"])
			return Sites.SelfTest();
		if (args.Length == 0 || args[0] is not ("graph" or "compile" or "runtime" or "sites"))
			return Usage();
		string? root = null, inputs = null, playerDag = null, layoutPath = null, planPath = null, output = null;
		var detail = false;
		var after = false;
		var overrides = new Dictionary<string, string>(StringComparer.Ordinal);
		var playerDefines = new List<string>();
		for (var i = 1; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new InvalidDataException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--root": root = Path.GetFullPath(Next()); break;
				case "--inputs": inputs = Next(); break;
				case "--player-dag": playerDag = Next(); break;
				case "--layout": layoutPath = Next(); break;
				case "--plan": planPath = Path.GetFullPath(Next()); break;
				case "--out": output = Next(); break;
				case "--after-split": after = true; break;
				case "--detail": detail = true; break;
				case "--define": playerDefines.Add(Next()); break;
				case "--place":
					var placement = Next().Split('=', 2);
					if (placement.Length != 2)
						throw new InvalidDataException("--place wants FILE.cs=ASSEMBLY");
					overrides[placement[0]] = placement[1];
					break;
				default: return Usage();
			}
		}
		if (root == null || (args[0] == "sites") != (output != null))
			return Usage();
		var snapshot = CompileInputs.Resolve(inputs)
			?? throw new InvalidDataException("no compile-input snapshot for this checkout: create one (tools/format/snapshot_inputs.py) or pass --inputs");
		var layout = Layout.Load(layoutPath ?? Path.Combine(root, "tools/format/namespaces/layout.json"));
		var plan = Plan.Load(root, planPath ?? Path.Combine(root, "tools/analysis/AssemblySplit/plan.json"));
		var groups = new Groups(layout, plan, overrides);
		var workspace = Workspace.Load(root, snapshot, args[0] is "runtime" or "sites" ? null : playerDag);
		if (playerDefines.Count > 0)
			workspace = WithPlayerDefines(workspace, playerDefines);
		var texts = workspace.AllSources.ToDictionary(f => f, f => File.ReadAllText(Path.Combine(root, f), Encoding.UTF8), StringComparer.Ordinal);
		return args[0] switch
		{
			"graph" => Graph.Run(workspace, groups, texts, detail),
			"compile" => SplitCompile.Run(workspace, groups, texts),
			"sites" => Sites.Run(workspace, groups, texts, Path.GetFullPath(output!), after),
			_ => Runtime.Run(workspace, groups, texts),
		};
	}

	// The player configurations with scripting defines a build script adds
	// (DEVELOPMENT_BUILD for the capture build, RS_PLAYER_REPLAY for
	// MacReplayBuild), as compile-check.py --define does.
	private static Workspace WithPlayerDefines(Workspace workspace, List<string> defines)
	{
		var configurations = workspace.Configurations.Select(c => c.Name == "editor" ? c
			: new Configuration(c.Name + "+" + string.Join("+", defines), c.Defines.ToDictionary(d => d.Key,
				d => (IReadOnlyList<string>)d.Value.Concat(defines.Where(x => !d.Value.Contains(x))).ToList()))).ToList();
		return new Workspace { Root = workspace.Root, Projects = workspace.Projects, Configurations = configurations };
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: AssemblySplit graph|compile|runtime --root REPO [--inputs SNAPSHOT] [--player-dag 200000P] [--layout JSON] [--plan JSON] [--place FILE.cs=ASSEMBLY ...] [--define SYMBOL ...] [--detail]\n"
			+ "       AssemblySplit sites --root REPO [--inputs SNAPSHOT] --out JSON [--after-split]\n"
			+ "       AssemblySplit self-test");
		return 2;
	}
}
