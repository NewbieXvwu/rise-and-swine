namespace SourceProof;

// Proves that a mechanical pass changed nothing but what it was allowed to.
//
//   SourceProof tokens --base DIR --head DIR [--inputs SNAPSHOT | --rsp FILE ...] [--define SYMBOLS] [--allow-prefix P ...] [--allow-delegate-assignment] [--allow-local-renames JSON] [--allow-member-renames JSON] FILE...
//   SourceProof keep-only --base DIR --head DIR [--rsp FILE ...] --allow-prefix P ... [--keep FILE:LINE ...] FILE...
//   SourceProof il --base DLL --head DLL [--search DIR ...] [--dump DIR] [--local-names] [--generated-names] [--member-renames JSON] [--namespace-map JSON] [--skip-body TYPE::NAME ...] [--drop-attribute TYPE ...] [--partial-split] [--member-moves JSON [--lookups-report FILE]]
//   SourceProof il --split-names FROM,TO,... --base DLL --head DLL [--head DLL ...] [--strings JSON [--strings-at-most]] [--keep-old-names] [--search DIR ...] [--dump DIR]
//   SourceProof paths --base DLL --head DLL --method TYPE::NAME [--head-method TYPE::NAME] [--search DIR ...] [--print]
//   SourceProof generated --root DIR FILE...
//   SourceProof symbols --root DIR FILE...
//   SourceProof self-test
//
// `tokens` compares two checkouts file by file; FILE paths are relative to
// both. Each file is parsed with the defines of the response file that lists
// it (--rsp, or the Editor ones of a compile-input snapshot: --inputs, or by
// default the one snapshot_inputs.py finds for this checkout), else with --define; --allow-prefix also accepts that qualifier dropped
// (`this.`, `base.`, ...; --allow-this-qualifier is `--allow-prefix this.`);
// --allow-delegate-assignment accepts `x = (T)Delegate.Combine(x, h);` written
// as `x += h;`; --allow-local-renames accepts the renames of a RenameLocals
// mapping, --allow-member-renames those of a RenameMembers mapping with the
// attribute lines it asks for. `keep-only` rewrites the head as the base with only the
// allowed qualifiers dropped, for a code fix that drops more than a pass
// wants. `paths` compares what one method does on every path in two builds
// (PathProof), for control-flow rewrites. `il` compares two builds of one assembly; --search
// names the folders of its references, which Cecil reads to decode enum
// attribute arguments; --local-names ignores the names of the fields the
// compiler makes for hoisted and captured locals (see IlProof);
// --generated-names ignores the compiler's ordinal in generated type, method
// and lambda cache names and the order it puts in generated types (see
// GeneratedNames); --member-renames renames the base's members as a
// RenameMembers mapping says
// and lets the head add the attributes it asks for (see IlRenames), and
// turns methods into accessors and fields into trivial properties' backing
// fields where an entry says so (see IlAccessors);
// --namespace-map compares the base under the new full names of a
// NamespacePass map, with the MonoScript tables decoded (see IlNamespaces);
// --partial-split compares a class split into partial files, members as sets
// and fields in order (see IlLayout), and --member-moves the same with the
// members of a mapping moved to other types (see IlMoves).
// --drop-attribute leaves the custom attributes of a type (full name) out of
// both builds, for a change that deletes them (H3c).
// --member-moves compares a slice that moves members of one type into helper
// types it holds (H5 3c): the base is changed in memory as the plan says,
// with generated names paired (see IlMoves).
// --split-names compares a build of the H4d assembly split: the split
// assembly with its parts (several --head), or any other assembly with the
// split assemblies' scopes merged, and --strings lists the string changes it
// makes on purpose (see IlSplit). All of these exit 0 when there is no difference, 1 when there
// is one, 2 on bad arguments. `generated` prints the files that Roslyn reads
// as `generated_code = true` from the .editorconfig files under DIR.
// `symbols` prints the preprocessor symbols that `#if` and `#elif` test.
// `self-test` runs the proofs on small cases they must accept or reject.
internal static class Program
{
	private static int Main(string[] args)
	{
		try
		{
			return Run(args);
		}
		catch (IlMoves.PlanException e)
		{
			Console.Error.WriteLine($"sourceproof: plan error: {e.Message}");
			return 2;
		}
		catch (Exception e)
		{
			Console.Error.WriteLine($"sourceproof: internal error: {e}");
			return 2;
		}
	}

	private static int Run(string[] args)
	{
		if (args.Length == 0)
			return Usage();
		if (args[0] == "self-test")
			return args.Length > 1 && args[1] == "member-moves" ? (MoveSelfTest.Run() == 0 ? 0 : 1) : SelfTest.Run();
		string? baseArg = null, headArg = null, dump = null, defines = null;
		var files = new List<string>();
		var search = new List<string>();
		var rsps = new List<string>();
		string? root = null;
		var prefixes = new SortedSet<string>(StringComparer.Ordinal);
		var keep = new HashSet<string>(StringComparer.Ordinal);
		var allowDelegates = false;
		List<FormatShared.Rename>? renames = null;
		List<FormatShared.MemberRename>? memberRenames = null, allowedMemberRenames = null;
		var localNames = false;
		var generatedNames = false;
		var partialSplit = false;
		IlMoves.Plan? memberMoves = null;
		IlNamespaces.Map? namespaceMap = null;
		string? method = null, headMethod = null;
		var print = false;
		var skipBodies = new List<string>();
		var dropAttributes = new HashSet<string>(StringComparer.Ordinal);
		string? inputs = null;
		string? lookupsReport = null;
		var heads = new List<string>();
		List<string>? splitNames = null;
		List<IlSplit.StringMigration>? strings = null;
		var stringsAtMost = false;
		var keepOldNames = false;
		var player = false;
		for (var i = 1; i < args.Length; i++)
		{
			string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
			switch (args[i])
			{
				case "--base": baseArg = Next(); break;
				case "--head": headArg = Next(); heads.Add(headArg); break;
				case "--split-names": splitNames = Next().Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(); break;
				case "--strings": strings = IlSplit.LoadStrings(Next()); break;
				case "--strings-at-most": stringsAtMost = true; break;
				case "--keep-old-names": keepOldNames = true; break;
				case "--dump": dump = Next(); break;
				case "--define": defines = Next(); break;
				case "--search": search.Add(Next()); break;
				case "--rsp": rsps.Add(Next()); break;
				case "--root": root = Next(); break;
				case "--allow-this-qualifier": prefixes.Add("this."); break;
				case "--allow-prefix": prefixes.Add(Next()); break;
				case "--keep": keep.Add(Next()); break;
				case "--allow-delegate-assignment": allowDelegates = true; break;
				case "--allow-local-renames": renames = FormatShared.RenameMapping.Load(Next()); break;
				case "--allow-member-renames": allowedMemberRenames = FormatShared.MemberRenameMapping.Load(Next()); break;
				case "--member-renames": memberRenames = FormatShared.MemberRenameMapping.Load(Next()); break;
				case "--local-names": localNames = true; break;
				case "--player": player = true; break;
				case "--generated-names": generatedNames = true; break;
				case "--partial-split": partialSplit = true; break;
				case "--member-moves": memberMoves = IlMoves.Load(Next()); break;
				case "--lookups-report": lookupsReport = Next(); break;
				case "--namespace-map": namespaceMap = IlNamespaces.Load(Next()); break;
				case "--method": method = Next(); break;
				case "--head-method": headMethod = Next(); break;
				case "--print": print = true; break;
				case "--skip-body": skipBodies.Add(Next()); break;
				case "--drop-attribute": dropAttributes.Add(Next()); break;
				case "--inputs": inputs = Next(); break;
				case "--files-from": files.AddRange(File.ReadAllLines(Next()).Where(l => l.Length > 0)); break;
				default: files.Add(args[i]); break;
			}
		}
		if (lookupsReport != null && (args[0] != "il" || memberMoves == null))
			throw new ArgumentException("--lookups-report goes with il --member-moves");
		if (args[0] == "generated")
			return root == null ? Usage() : Generated.Run(root, files);
		if (args[0] == "symbols")
			return root == null ? Usage() : Symbols.Run(root, files);
		if (baseArg == null || headArg == null)
			return Usage();
		switch (args[0])
		{
			case "tokens":
				var symbols = (defines ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
				if (rsps.Count == 0 && FormatShared.CompileInputs.Resolve(inputs) is { } snapshot)
					rsps.AddRange(FormatShared.CompileInputs.Rsps(snapshot));
				else if (rsps.Count == 0)
					Console.Error.WriteLine("No compile-input snapshot for this checkout and no --rsp: parsing with --define only.");
				return TokenProof.Run(baseArg, headArg, files, symbols, rsps, prefixes, allowDelegates, renames, allowedMemberRenames);
			case "keep-only":
				return prefixes.Count == 0 ? Usage() : KeepOnly.Run(baseArg, headArg, files, (defines ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries), rsps, prefixes, keep);
			case "il" when memberMoves != null:
				if (localNames || generatedNames || memberRenames != null || namespaceMap != null || skipBodies.Count > 0 || dropAttributes.Count > 0
					|| partialSplit || splitNames != null || heads.Count > 1 || strings != null || keepOldNames)
					throw new ArgumentException("--member-moves is a proof of its own (it pairs generated names itself); run it without the other mappings");
				return IlMoves.Run(baseArg, headArg, dump, search, memberMoves, lookupsReport);
			case "il" when splitNames != null:
				if (localNames || generatedNames || memberRenames != null || namespaceMap != null || skipBodies.Count > 0 || dropAttributes.Count > 0
					|| partialSplit || memberMoves != null)
					throw new ArgumentException("--split-names is a proof of its own; run it without the other mappings");
				return IlSplit.Run(baseArg, heads, splitNames, strings ?? new List<IlSplit.StringMigration>(), stringsAtMost, keepOldNames, dump, search);
			case "il" when heads.Count > 1 || strings != null || keepOldNames:
				return Usage();
			case "il":
				return IlProof.Run(baseArg, headArg, dump, search, localNames, memberRenames, skipBodies, generatedNames, namespaceMap,
					partialSplit, dropAttributes, player);
			case "paths":
				return method == null ? Usage() : PathProof.Run(baseArg, headArg, method, headMethod, search, print);
			default:
				return Usage();
		}
	}

	private static int Usage()
	{
		Console.Error.WriteLine("usage: SourceProof tokens --base DIR --head DIR [--inputs SNAPSHOT | --rsp FILE ...] [--define A;B] [--allow-prefix P ...] [--allow-delegate-assignment] [--allow-local-renames JSON] [--allow-member-renames JSON] [--files-from LIST] FILE...");
		Console.Error.WriteLine("       SourceProof keep-only --base DIR --head DIR [--rsp FILE ...] --allow-prefix P ... [--keep FILE:LINE ...] FILE...");
		Console.Error.WriteLine("       SourceProof il --base DLL --head DLL [--search DIR ...] [--dump DIR] [--local-names] [--generated-names] [--member-renames JSON] [--namespace-map JSON] [--skip-body TYPE::NAME ...] [--drop-attribute TYPE ...] [--partial-split] [--member-moves JSON [--lookups-report FILE]]");
		Console.Error.WriteLine("       SourceProof il --split-names FROM,TO,... --base DLL --head DLL [--head DLL ...] [--strings JSON [--strings-at-most]] [--keep-old-names] [--search DIR ...] [--dump DIR]");
		Console.Error.WriteLine("       SourceProof paths --base DLL --head DLL --method TYPE::NAME [--head-method TYPE::NAME] [--search DIR ...] [--print]");
		Console.Error.WriteLine("       SourceProof generated --root DIR [--files-from LIST] FILE...");
		Console.Error.WriteLine("       SourceProof symbols --root DIR [--files-from LIST] FILE...");
		Console.Error.WriteLine("       SourceProof self-test");
		return 2;
	}
}
