using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Every call in Assets that finds members by a name that is not a
/// compile-time constant (`GetField(name)`, `SendMessage(name)`,
/// `Invoke(name)`, `FindProperty(path)` ...) or lists them (`GetFields()`,
/// `TypeDescriptor.GetProperties(x)`, `typeInfo.DeclaredFields`) must be listed, one line per call, in
/// tools/format/RenameMembers/reflection-sites.txt with where its names come
/// from. tools/format/RenameMembers refuses every member rename such a call
/// could reach unless it is listed, so an unlisted call would block all
/// later renames; this check fails the change that adds one instead, and a
/// listed call that is gone.
///
/// Read from syntax alone, as the checks here are, so it finds at least the
/// calls RenameMembers finds with Unity's compiler: every file is parsed for
/// every combination of the symbols its `#if` directives test, a name is
/// constant only when it is visibly so (literals, their concatenation,
/// `nameof`, a `const string` of the game), and a call that may or may not
/// take a name (`Invoke`, `StartCoroutine`) counts when its argument is
/// visibly a string. RenameMembers links this file and names its sites with
/// Key, so both agree on every line.
/// </summary>
internal static class ReflectionSites
{
	public const string ListPath = "tools/format/RenameMembers/reflection-sites.txt";

	/// <summary>Calls that always find members by name.</summary>
	public static readonly HashSet<string> NameCalls = new(StringComparer.Ordinal)
	{
		"GetField", "GetProperty", "GetMethod", "GetMember", "GetEvent", "GetNestedType", "InvokeMember", "GetRuntimeField", "GetRuntimeProperty",
		"GetRuntimeMethod", "GetRuntimeEvent", "GetDeclaredField", "GetDeclaredProperty", "GetDeclaredMethod", "GetDeclaredMethods", "GetDeclaredEvent",
		"GetDeclaredNestedType", "SendMessage", "SendMessageUpwards", "BroadcastMessage", "InvokeRepeating", "CancelInvoke", "IsInvoking",
		"FindProperty", "FindPropertyRelative",
	};

	/// <summary>Calls that list members.</summary>
	public static readonly HashSet<string> ListCalls = new(StringComparer.Ordinal)
	{
		"GetFields", "GetProperties", "GetMethods", "GetMembers", "GetEvents", "GetNestedTypes", "GetRuntimeFields", "GetRuntimeProperties",
		"GetRuntimeMethods", "GetRuntimeEvents",
	};

	/// <summary>
	/// TypeInfo's properties that list the members a type declares
	/// (`type.GetTypeInfo().DeclaredFields`): sites like the list calls.
	/// </summary>
	public static readonly HashSet<string> ListProperties = new(StringComparer.Ordinal)
	{
		"DeclaredFields", "DeclaredProperties", "DeclaredMethods", "DeclaredMembers", "DeclaredEvents", "DeclaredNestedTypes",
	};

	/// <summary>Calls that take a name only when given a string.</summary>
	public static readonly HashSet<string> MaybeNameCalls = new(StringComparer.Ordinal) { "Invoke", "StartCoroutine", "StopCoroutine" };

	// Namespace is the namespace of the member, which the key leaves out.
	public sealed record Site(string File, int Line, int Position, string Member, string Call, string Namespace = "");

	public static string CalledName(InvocationExpressionSyntax call) => call.Expression switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		SimpleNameSyntax name => name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		_ => "",
	};

	/// <summary>
	/// How reflection-sites.txt names a call: the member it is in, written as
	/// declared without the namespace (`UrpMigration.Set(SerializedObject,string,int)`,
	/// `Outer.Inner..ctor(Type)`, a property with its accessor), and the call
	/// with its receiver and its first argument for a call by name
	/// (`component.GetType().GetField(propertyData.name)`, `type.GetFields()`).
	/// </summary>
	public static (string Member, string Call) Key(InvocationExpressionSyntax call)
	{
		var name = CalledName(call);
		var receiver = call.Expression switch
		{
			MemberAccessExpressionSyntax access => Compact(access.Expression.ToString()) + ".",
			MemberBindingExpressionSyntax when call.Parent is ConditionalAccessExpressionSyntax conditional => Compact(conditional.Expression.ToString()) + "?.",
			_ => "",
		};
		var argument = ListCalls.Contains(name) || call.ArgumentList.Arguments.Count == 0 ? "" : Compact(call.ArgumentList.Arguments[0].ToString());
		return (MemberOf(call), $"{receiver}{name}({argument})");
	}

	/// <summary>How reflection-sites.txt names a list property: `type.GetTypeInfo().DeclaredFields`.</summary>
	public static (string Member, string Call) Key(ExpressionSyntax access)
	{
		var text = access switch
		{
			MemberAccessExpressionSyntax member => Compact(member.Expression.ToString()) + "." + member.Name.Identifier.ValueText,
			MemberBindingExpressionSyntax binding => (access.Parent is ConditionalAccessExpressionSyntax conditional ? Compact(conditional.Expression.ToString()) + "?." : "")
				+ binding.Name.Identifier.ValueText,
			_ => Compact(access.ToString()),
		};
		return (MemberOf(access), text);
	}

	public static string Compact(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

	// The member a node is in, as declared; lambdas and local functions
	// belong to the member around them.
	internal static string MemberOf(SyntaxNode node)
	{
		foreach (var ancestor in node.Ancestors())
		{
			var (name, parameters) = ancestor switch
			{
				MethodDeclarationSyntax method => (method.Identifier.ValueText, method.ParameterList),
				ConstructorDeclarationSyntax constructor => (constructor.Modifiers.Any(SyntaxKind.StaticKeyword) ? ".cctor" : ".ctor", constructor.ParameterList),
				DestructorDeclarationSyntax => ("Finalize", null),
				OperatorDeclarationSyntax op => ("operator" + op.OperatorToken.ValueText, op.ParameterList),
				ConversionOperatorDeclarationSyntax conversion => (conversion.ImplicitOrExplicitKeyword.ValueText + "operator", conversion.ParameterList),
				AccessorDeclarationSyntax { Parent.Parent: PropertyDeclarationSyntax property } accessor => (property.Identifier.ValueText + "." + accessor.Keyword.ValueText, null),
				AccessorDeclarationSyntax { Parent.Parent: IndexerDeclarationSyntax } accessor => ("this[]." + accessor.Keyword.ValueText, null),
				PropertyDeclarationSyntax property => (property.Identifier.ValueText, null),
				VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } field => (field.Identifier.ValueText, null),
				_ => ((string?)null, (BaseParameterListSyntax?)null),
			};
			if (name != null)
			{
				// The types around it, without the namespace, so a move into
				// another namespace keeps the listed line.
				var owner = string.Join(".", ancestor.Ancestors().Reverse().Select(a => a switch
				{
					BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
					_ => null,
				}).Where(n => n != null));
				var list = parameters == null ? "" : "(" + string.Join(",", parameters.Parameters.Select(p =>
					string.Concat(p.Modifiers.Select(m => m.Text + " ")) + Compact(p.Type?.ToString() ?? "").Replace(" ", ""))) + ")";
				return $"{owner}.{name}{list}";
			}
		}
		return "?";
	}

	/// <summary>The listed calls: member, call and reason, one line each.</summary>
	public static List<(string Member, string Call, string Reason)> Read(string root, List<string>? problems = null)
	{
		var path = Path.Combine(root, ListPath);
		var sites = new List<(string, string, string)>();
		foreach (var raw in File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>())
		{
			var line = raw.Trim();
			if (line.Length == 0 || line.StartsWith('#'))
			{
				continue;
			}
			var columns = line.Split('\t');
			if (columns.Length != 3 || columns.Any(c => c.Trim().Length == 0))
			{
				var message = $"{ListPath}: a line is a member, a tab, the call, a tab and the reason: {line}";
				if (problems == null)
				{
					throw new InvalidDataException(message);
				}
				problems.Add(message);
				continue;
			}
			sites.Add((columns[0].Trim(), columns[1].Trim(), columns[2].Trim()));
		}
		return sites;
	}

	public static void Run(string root, List<string> problems)
	{
		if (!File.Exists(Path.Combine(root, ListPath)))
		{
			// The fixtures of the self-tests have no list unless a case writes one.
			return;
		}
		var listed = Read(root, problems).GroupBy(l => (l.Member, l.Call)).ToDictionary(g => g.Key, g => g.Count());
		var found = Find(root).GroupBy(s => (s.Member, s.Call)).ToDictionary(g => g.Key, g => g.ToList());
		// The key leaves the namespace out, so calls of two namespaces' members
		// of the same name would share one line.
		foreach (var ((member, call), sites) in found.Where(f => f.Value.Select(s => s.Namespace).Distinct().Count() > 1))
		{
			problems.Add($"{sites[0].File}:{sites[0].Line}: {call} in {member} is also in {string.Join(", ", sites.Select(s => s.Namespace).Distinct().Select(n => n.Length == 0 ? "the global namespace" : n))}; "
				+ $"{ListPath} names members without their namespace, so these cannot be told apart");
		}
		foreach (var ((member, call), sites) in found.OrderBy(f => f.Value[0].File, StringComparer.Ordinal).ThenBy(f => f.Value[0].Line))
		{
			foreach (var site in sites.Skip(listed.GetValueOrDefault((member, call))))
			{
				problems.Add($"{site.File}:{site.Line}: {call} in {member} finds or lists members by a name that is not a compile-time constant, "
					+ $"which blocks every member rename (RenameMembers); use a string literal or nameof, or add a reviewed line to {ListPath} "
					+ "saying where its names come from");
			}
		}
		foreach (var ((member, call), count) in listed)
		{
			var have = found.TryGetValue((member, call), out var sites) ? sites.Count : 0;
			if (have < count)
			{
				problems.Add($"{ListPath}: {member}\t{call} is listed {count} time(s), but the code has {have}; remove the stale line");
			}
		}
	}

	/// <summary>The calls of every C# file under Assets, in all `#if` combinations.</summary>
	public static List<Site> Find(string root)
	{
		var assets = Path.Combine(root, "Assets");
		var files = Directory.Exists(assets)
			? Directory.EnumerateFiles(assets, "*.cs", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal).ToList()
			: new List<string>();
		var texts = files.ToDictionary(f => f, Sources.Read);
		// The types and string constants the game declares, by simple name.
		var declared = new HashSet<string>(StringComparer.Ordinal);
		var constants = new HashSet<(string Type, string Name)>();
		foreach (var unit in texts.Values.Select(t => CSharpSyntaxTree.ParseText(t, new CSharpParseOptions(LanguageVersion.Latest)).GetCompilationUnitRoot()))
		{
			foreach (var type in unit.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
			{
				declared.Add(type.Identifier.ValueText);
			}
			foreach (var field in unit.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => f.Modifiers.Any(SyntaxKind.ConstKeyword)))
			{
				if (field.Parent is BaseTypeDeclarationSyntax owner && field.Declaration.Type.ToString() is "string" or "String" or "System.String")
				{
					foreach (var variable in field.Declaration.Variables)
					{
						constants.Add((owner.Identifier.ValueText, variable.Identifier.ValueText));
					}
				}
			}
		}

		var found = new Dictionary<(string File, int Position), Site>();
		foreach (var file in files)
		{
			var relative = CodeModel.Relative(root, file);
			foreach (var symbols in PhysicsQueryChecks.SymbolSets(texts[file]))
			{
				var unit = Sources.Parse(texts[file], new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols), file)
					.GetCompilationUnitRoot();
				foreach (var call in unit.DescendantNodes().OfType<InvocationExpressionSyntax>())
				{
					if (IsSite(call, declared, constants) && !found.ContainsKey((relative, call.SpanStart)))
					{
						var (member, text) = Key(call);
						found[(relative, call.SpanStart)] = new Site(relative, call.GetLocation().GetLineSpan().StartLinePosition.Line + 1, call.SpanStart, member, text,
							GameCode.NamespaceOf(call));
					}
				}
				foreach (var access in unit.DescendantNodes().OfType<ExpressionSyntax>().Where(IsListProperty))
				{
					if (!found.ContainsKey((relative, access.SpanStart)))
					{
						var (member, text) = Key(access);
						found[(relative, access.SpanStart)] = new Site(relative, access.GetLocation().GetLineSpan().StartLinePosition.Line + 1, access.SpanStart, member,
							text, GameCode.NamespaceOf(access));
					}
				}
			}
		}
		return found.Values.OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Position).ToList();
	}

	private static bool IsListProperty(ExpressionSyntax node) => node switch
	{
		MemberAccessExpressionSyntax access => ListProperties.Contains(access.Name.Identifier.ValueText),
		MemberBindingExpressionSyntax binding => ListProperties.Contains(binding.Name.Identifier.ValueText),
		_ => false,
	};

	private static bool IsSite(InvocationExpressionSyntax call, HashSet<string> declared, HashSet<(string, string)> constants)
	{
		var name = CalledName(call);
		// typeof of a type the game does not declare (typeof(Physics)) reaches
		// none of its members.
		if (call.Expression is MemberAccessExpressionSyntax { Expression: TypeOfExpressionSyntax typeOf }
			&& !declared.Contains(Rightmost(typeOf.Type)))
		{
			return false;
		}
		if (ListCalls.Contains(name))
		{
			return true;
		}
		var first = call.ArgumentList.Arguments.FirstOrDefault()?.Expression;
		if (first == null)
		{
			return false;
		}
		if (NameCalls.Contains(name))
		{
			return !IsConstant(first, call, constants);
		}
		// Invoke is also a delegate's (`handler?.Invoke(text)`), and a class
		// may declare its own method of that name, which a plain call binds to.
		if (!MaybeNameCalls.Contains(name) || call.Expression is MemberBindingExpressionSyntax
			|| (call.Expression is IdentifierNameSyntax && call.Ancestors().OfType<TypeDeclarationSyntax>()
				.Any(t => t.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.ValueText == name))))
		{
			return false;
		}
		return IsString(first, call) && !IsConstant(first, call, constants);
	}

	// Visibly a compile-time constant string.
	private static bool IsConstant(ExpressionSyntax expression, SyntaxNode context, HashSet<(string, string)> constants) => expression switch
	{
		LiteralExpressionSyntax literal => literal.IsKind(SyntaxKind.StringLiteralExpression) || literal.IsKind(SyntaxKind.NullLiteralExpression),
		ParenthesizedExpressionSyntax parenthesized => IsConstant(parenthesized.Expression, context, constants),
		BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression) =>
			IsConstant(binary.Left, context, constants) && IsConstant(binary.Right, context, constants),
		InterpolatedStringExpressionSyntax interpolated => interpolated.Contents.OfType<InterpolationSyntax>().All(i => IsConstant(i.Expression, context, constants)),
		InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } => true,
		IdentifierNameSyntax identifier => context.Ancestors().OfType<BaseTypeDeclarationSyntax>()
			.Any(t => constants.Contains((t.Identifier.ValueText, identifier.Identifier.ValueText))),
		MemberAccessExpressionSyntax access => constants.Contains((Rightmost(access.Expression), access.Name.Identifier.ValueText)),
		_ => false,
	};

	// Visibly a string: a string expression, or a parameter, local or field
	// declared as one.
	private static bool IsString(ExpressionSyntax expression, SyntaxNode context)
	{
		switch (expression)
		{
			case LiteralExpressionSyntax literal:
				return literal.IsKind(SyntaxKind.StringLiteralExpression);
			case InterpolatedStringExpressionSyntax:
				return true;
			case ParenthesizedExpressionSyntax parenthesized:
				return IsString(parenthesized.Expression, context);
			case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
				return IsString(binary.Left, context) || IsString(binary.Right, context);
			case IdentifierNameSyntax identifier:
				var name = identifier.Identifier.ValueText;
				foreach (var ancestor in context.Ancestors())
				{
					var declaredType = ancestor switch
					{
						BaseMethodDeclarationSyntax method => method.ParameterList.Parameters.FirstOrDefault(p => p.Identifier.ValueText == name)?.Type,
						LocalFunctionStatementSyntax local => local.ParameterList.Parameters.FirstOrDefault(p => p.Identifier.ValueText == name)?.Type,
						BlockSyntax block => block.Statements.OfType<LocalDeclarationStatementSyntax>()
							.FirstOrDefault(d => d.Declaration.Variables.Any(v => v.Identifier.ValueText == name))?.Declaration.Type,
						TypeDeclarationSyntax type => type.Members.OfType<FieldDeclarationSyntax>()
							.FirstOrDefault(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name))?.Declaration.Type,
						_ => null,
					};
					if (declaredType != null)
					{
						return declaredType.ToString() is "string" or "String" or "System.String";
					}
				}
				return false;
			default:
				return false;
		}
	}

	private static string Rightmost(ExpressionSyntax expression) => expression switch
	{
		QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
		AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
		SimpleNameSyntax simple => simple.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		_ => expression.ToString(),
	};
}
