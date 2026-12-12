using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// A type that binds a test profile with <c>TestProfile.Use</c> must end with
/// <c>TestProfile.Leave</c>, and must not put the profile path back itself by
/// assigning <c>TestProfilePath</c>. The game keeps running after a PlayMode
/// test with the test profile's progress; Leave stops autosave before it
/// restores the path, so the game saves nothing of the test's afterwards. A
/// driver that only restored the path (GoalAreaTestSupport,
/// WheelTraceTestSupport) left autosave on.
///
/// The type must also leave the saves to the game: it calls <c>Save</c> on
/// nothing but <c>GameProgress</c>. Use binds Progress.dat and Settings.xml to
/// the profile's folder and gives the game an in-memory copy of PlayerPrefs
/// (which game code outside InstallId may not touch at all, a check of its
/// own), so what the game saves while the test runs stays in the profile. A save
/// object the driver saves itself may have been bound before Use:
/// BuildUiSampleTestSupport kept the Settings.xml it found and saved it back
/// at the end, which was the everyday one when the game had booted without a
/// test profile.
///
/// Read from syntax in every #if branch of the game code (TestProfile is
/// Editor-only test support). A type is a top-level type with its nested
/// types, and the parts of a partial type count as one. A call is
/// <c>TestProfile.Use(...)</c> or <c>TestProfile.Leave(...)</c>, the class
/// name written plainly or qualified; through a <c>using static</c> or an
/// alias it is not seen. Code that only moves the save folder for a moment
/// (SaveCompatTestSupport) does not call Use and is not checked.
/// </summary>
internal static class TestProfileChecks
{
	private const string ProfileClass = "TestProfile";
	private const string PathProperty = "TestProfilePath";
	private const string SaveMethod = "Save";
	private const string ProgressClass = "GameProgress";

	public static void Run(string root, List<string> problems)
	{
		var types = new Dictionary<string, TypeUses>(StringComparer.Ordinal);
		foreach (string file in GameCode.Files(root, problems))
		{
			string text = Sources.Read(file);
			// Another part of a partial type may hold only the save.
			if (!text.Contains(ProfileClass, StringComparison.Ordinal) && !text.Contains(SaveMethod, StringComparison.Ordinal))
			{
				continue;
			}
			string relative = CodeModel.Relative(root, file);
			foreach (string[] symbols in PhysicsQueryChecks.SymbolSets(text))
			{
				var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols);
				SyntaxNode unit = Sources.Parse(text, options, file).GetRoot();
				foreach (var (ns, type) in GameCode.DeclaredTypes(unit))
				{
					string name = ns.Length == 0 ? type.Identifier.ValueText : ns + "." + type.Identifier.ValueText;
					if (!types.TryGetValue(name, out TypeUses? uses))
					{
						uses = new TypeUses(type.Identifier.ValueText);
						types.Add(name, uses);
					}
					Collect(type, relative, uses);
				}
			}
		}

		foreach (TypeUses uses in types.Values)
		{
			if (uses.Use.Count == 0)
			{
				continue;
			}
			if (!uses.CallsLeave)
			{
				var (file, line) = uses.Use.Min;
				problems.Add($"{file}:{line}: {uses.Name} binds a test profile with TestProfile.Use but never calls TestProfile.Leave; "
					+ "end with TestProfile.Leave, which stops autosave before it puts the profile back");
			}
			foreach (var (file, line) in uses.PathAssignments)
			{
				problems.Add($"{file}:{line}: {uses.Name} calls TestProfile.Use and assigns {PathProperty} itself; "
					+ "put the profile back with TestProfile.Leave, which stops autosave first");
			}
			foreach (var (file, line) in uses.Saves)
			{
				problems.Add($"{file}:{line}: {uses.Name} calls TestProfile.Use and saves a save object itself; "
					+ "leave saving to the game, which saves into the profile Use bound (GameProgress.Save() is allowed)");
			}
		}
	}

	private static void Collect(BaseTypeDeclarationSyntax type, string relative, TypeUses uses)
	{
		foreach (SyntaxNode node in type.DescendantNodes())
		{
			if (node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call } && IsProfileClass(call.Expression))
			{
				switch (call.Name.Identifier.ValueText)
				{
					case "Use":
						uses.Use.Add((relative, Line(node)));
						break;
					case "Leave":
						uses.CallsLeave = true;
						break;
				}
			}
			if (node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax save }
				&& save.Name.Identifier.ValueText == SaveMethod && !Names(save.Expression, ProgressClass))
			{
				uses.Saves.Add((relative, Line(node)));
			}
			else if (node is InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax binding }
				&& binding.Name.Identifier.ValueText == SaveMethod)
			{
				uses.Saves.Add((relative, Line(node)));
			}
			else if (node is AssignmentExpressionSyntax assignment && Names(assignment.Left, PathProperty))
			{
				uses.PathAssignments.Add((relative, Line(node)));
			}
		}
	}

	// TestProfile, or a qualified name that ends in it (RiseAndSwine.TestSupport.TestProfile, global::...).
	private static bool IsProfileClass(ExpressionSyntax expression) => Names(expression, ProfileClass);

	private static bool Names(ExpressionSyntax expression, string name) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == name,
		MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText == name,
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText == name,
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText == name,
		_ => false,
	};

	private static int Line(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	private sealed class TypeUses
	{
		public TypeUses(string name)
		{
			Name = name;
		}

		public string Name { get; }

		public SortedSet<(string File, int Line)> Use { get; } = new();

		public bool CallsLeave { get; set; }

		public SortedSet<(string File, int Line)> PathAssignments { get; } = new();

		public SortedSet<(string File, int Line)> Saves { get; } = new();	}
}
