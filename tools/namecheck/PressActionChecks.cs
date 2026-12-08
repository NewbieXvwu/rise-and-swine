using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NameCheck;

/// <summary>
/// Typed button actions, which replace MethodCaller's component and method
/// names (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md).
///
/// Code: every concrete subclass of PressAction declares a serialized
/// m_target of a game component type, returns it from Target, and its Invoke
/// calls a method of m_target directly: one call, or, when the class has a
/// nested Kind enum, a switch on the serialized m_kind with exactly one
/// `case Kind.X:` per member but None (= 0), whose call is m_target.X, and a
/// default that logs with Debug.LogError and breaks without touching a
/// serialized field or making a call in its arguments except nameof.
/// Arguments are serialized fields of the action whose types match the
/// method's parameters. Nothing in an action finds a member by name.
///
/// Data: a serialized field whose type is a PressAction (Button.m_action)
/// references a component of the same file, on the same GameObject, whose
/// script is an action the field can hold; every action is referenced by
/// exactly one such field; its m_target references a component of the same
/// file that m_target can hold; its m_kind is a defined Kind other than None.
/// An asset listed in tools/namecheck/migrated-press-actions.txt has no
/// MethodCaller call and no PullButton methodToCall or callObject left. The
/// Kind numbers, and those of every other enum an action serializes (an
/// argument), are snapshotted
/// (expected/press-actions.txt) by StringChecks.
///
/// Not checked yet: prefab instance overrides of these fields, which no
/// migrated asset has; the batch that first migrates a nested instance adds it.
/// </summary>
internal sealed class PressActionChecks
{
	public const string MigratedListPath = "tools/namecheck/migrated-press-actions.txt";

	private const string BaseName = "PressAction";
	private const string KindName = "Kind";
	private const string NoKind = "None";
	private const string TargetField = "m_target";
	private const string KindField = "m_kind";
	private const string PullButtonName = "PullButton";

	// Calls that find a component or member by a string, besides
	// ReflectionSites.NameCalls; allowed only with typeof or a type argument.
	private static readonly HashSet<string> ByNameCalls = new(StringComparer.Ordinal)
	{
		"GetComponent", "GetComponents", "GetComponentInChildren", "GetComponentsInChildren", "GetComponentInParent",
		"GetComponentsInParent", "AddComponent", "Invoke", "StartCoroutine", "StopCoroutine",
	};

	private sealed class Action
	{
		public required ModelType Type { get; init; }
		public required ModelType Target { get; init; }
		public IReadOnlyList<(ModelEnumMember Member, BigInteger Value)>? Kinds { get; init; }
	}

	private readonly CodeModel _model;
	private readonly ModelType? _base;
	private readonly Dictionary<ModelType, Action> _actions = new();
	private readonly HashSet<string> _migrated = new(StringComparer.Ordinal);
	// The serialized fields of a script type that hold a PressAction, with their declared type.
	private readonly Dictionary<ModelType, List<(ModelField Field, ModelType Declared)>> _actionFields = new();

	private PressActionChecks(CodeModel model, ModelType? baseType)
	{
		_model = model;
		_base = baseType;
	}

	/// <summary>Checks the action classes and the migrated list; the result checks assets.</summary>
	public static PressActionChecks Load(string root, CodeModel model, List<string> problems)
	{
		var bases = model.AllSimpleName(BaseName).Where(t => t.Kind == ModelTypeKind.Class).ToList();
		if (bases.Count != 1)
		{
			problems.Add($"Assets/Scripts: expected one class {BaseName}, found {bases.Count}");
			return new PressActionChecks(model, null);
		}
		var checks = new PressActionChecks(model, bases[0]);
		var trees = model.SyntaxTrees.ToDictionary(t => CodeModel.Relative(root, t.FilePath), StringComparer.Ordinal);
		foreach (var type in model.Types.Where(t => t.Kind == ModelTypeKind.Class && model.BaseChain(t).Contains(bases[0]))
					 .OrderBy(t => t.FullName, StringComparer.Ordinal))
		{
			var declaration = trees.TryGetValue(type.FilePath, out var tree) ? Declaration(tree, type) : null;
			if (declaration == null)
			{
				problems.Add($"{type.FilePath}: cannot find the declaration of {type.NameWithoutNamespace}");
				continue;
			}
			if (declaration.Modifiers.Any(SyntaxKind.AbstractKeyword))
			{
				continue;
			}
			var action = checks.CheckClass(type, declaration, problems);
			if (action != null)
			{
				checks._actions[type] = action;
			}
		}
		checks.LoadMigrated(root, problems);
		return checks;
	}

	/// <summary>
	/// The Kind members and numbers of every action, and the members and
	/// numbers of every other enum an action serializes (an argument such as
	/// CrossPromotionOverlayAction.m_linkType, a URLManager.LinkType), for the
	/// press-actions snapshot: prefabs and scenes store both as numbers.
	/// </summary>
	public static IEnumerable<(string Name, string Path, int Line)> KindSnapshot(CodeModel model)
	{
		var bases = model.AllSimpleName(BaseName).Where(t => t.Kind == ModelTypeKind.Class).ToList();
		if (bases.Count != 1)
		{
			yield break;
		}
		foreach (var type in model.Types.Where(t => model.BaseChain(t).Contains(bases[0])))
		{
			if (type.NestedTypes.FirstOrDefault(t => t.SimpleName == KindName && t.IsEnum) is { } kind)
			{
				foreach (var (member, value) in model.EnumValues(kind, new List<string>()) ?? Array.Empty<(ModelEnumMember, BigInteger)>())
				{
					yield return ($"{type.NameWithoutNamespace}.{KindName} {member.Name} = {value}", kind.FilePath, member.Line);
				}
			}
			foreach (var field in type.Fields.Where(f => f.Name != KindField && f.IsSerializedField && !f.IsStatic))
			{
				if (model.ResolveTypeName(field.TypeName, type) is not { IsEnum: true } argument)
				{
					continue;
				}
				foreach (var (member, value) in model.EnumValues(argument, new List<string>()) ?? Array.Empty<(ModelEnumMember, BigInteger)>())
				{
					yield return ($"{type.NameWithoutNamespace}.{field.Name} {argument.NameWithoutNamespace.Replace('+', '.')} {member.Name} = {value}", argument.FilePath, member.Line);
				}
			}
		}
	}

	private static ClassDeclarationSyntax? Declaration(SyntaxTree tree, ModelType type)
	{
		return tree.GetCompilationUnitRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
			.FirstOrDefault(c => c.Identifier.ValueText == type.SimpleName &&
								 (type.Outer == null) == !c.Ancestors().OfType<TypeDeclarationSyntax>().Any());
	}

	private static int LineOf(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

	private Action? CheckClass(ModelType type, ClassDeclarationSyntax declaration, List<string> problems)
	{
		var file = type.FilePath;
		var name = type.NameWithoutNamespace;

		foreach (var call in declaration.DescendantNodes().OfType<InvocationExpressionSyntax>())
		{
			var called = ReflectionSites.CalledName(call);
			var byName = ReflectionSites.NameCalls.Contains(called) ||
						 (ByNameCalls.Contains(called) && call.ArgumentList.Arguments.Any(a => a.Expression is not TypeOfExpressionSyntax));
			if (byName)
			{
				problems.Add($"{file}: {name} calls {called} by name; an action calls its target directly (line {LineOf(call)})");
			}
		}

		var targetField = type.Fields.FirstOrDefault(f => f.Name == TargetField);
		var target = targetField == null ? null : _model.ResolveTypeName(targetField.TypeName, type);
		if (targetField == null || !targetField.IsSerializedField || targetField.IsStatic)
		{
			problems.Add($"{file}: {name} has no serialized field {TargetField}");
			return null;
		}
		if (target == null || !_model.IsComponentType(target))
		{
			problems.Add($"{file}: {name}.{TargetField} is a {targetField.TypeName}, which is not a game component (line {targetField.Line})");
			return null;
		}

		var targetProperty = declaration.Members.OfType<PropertyDeclarationSyntax>().FirstOrDefault(p => p.Identifier.ValueText == "Target");
		if (targetProperty?.ExpressionBody?.Expression is not IdentifierNameSyntax { Identifier.ValueText: TargetField })
		{
			problems.Add($"{file}: {name}.Target must be `=> {TargetField}`, so Prepare checks the field Invoke calls (line {LineOf(targetProperty ?? (SyntaxNode)declaration)})");
		}

		var invoke = declaration.Members.OfType<MethodDeclarationSyntax>()
			.FirstOrDefault(m => m.Identifier.ValueText == "Invoke" && m.ParameterList.Parameters.Count == 0 && m.Modifiers.Any(SyntaxKind.OverrideKeyword));
		if (invoke == null)
		{
			problems.Add($"{file}: {name} does not override Invoke()");
		}
		var statements = invoke?.Body?.Statements.ToList()
						 ?? (invoke?.ExpressionBody != null ? new List<StatementSyntax> { SyntaxFactory.ExpressionStatement(invoke.ExpressionBody.Expression) } : new List<StatementSyntax>());
		var kindType = type.NestedTypes.FirstOrDefault(t => t.SimpleName == KindName && t.IsEnum);
		var kindField = type.Fields.FirstOrDefault(f => f.Name == KindField);
		IReadOnlyList<(ModelEnumMember Member, BigInteger Value)>? kinds = null;
		if (kindType == null)
		{
			if (kindField != null)
			{
				problems.Add($"{file}: {name} has {KindField} but no nested enum {KindName} (line {kindField.Line})");
			}
			if (invoke != null && (statements.Count != 1 || Call(statements[0]) is not { } call))
			{
				problems.Add($"{file}: {name}.Invoke must be one call of a method of {TargetField} (line {LineOf(invoke)})");
			}
			else if (invoke != null)
			{
				CheckCall(type, target, Call(statements[0])!, null, problems);
			}
		}
		else
		{
			kinds = _model.EnumValues(kindType, problems);
			if (kindField == null || !kindField.IsSerializedField || _model.ResolveTypeName(kindField.TypeName, type) != kindType)
			{
				problems.Add($"{file}: {name} has a {KindName} but no serialized field {KindField} of that type");
			}
			if (kinds != null)
			{
				if (!kinds.Any(k => k.Member.Name == NoKind && k.Value == 0))
				{
					problems.Add($"{file}: {name}.{KindName} must have {NoKind} = 0, the value of an unset field (line {kindType.EnumMembers.FirstOrDefault()?.Line ?? 0})");
				}
				foreach (var duplicate in kinds.GroupBy(k => k.Value).Where(g => g.Count() > 1))
				{
					problems.Add($"{file}: {name}.{KindName} gives {string.Join(" and ", duplicate.Select(k => k.Member.Name))} the same number {duplicate.Key}");
				}
				if (invoke != null)
				{
					CheckSwitch(type, target, invoke, statements, kinds, problems);
				}
			}
		}
		// The asset checks use the action even when its code is wrong, so a
		// code problem is reported once rather than again for every asset.
		return new Action { Type = type, Target = target, Kinds = kinds };
	}

	private static InvocationExpressionSyntax? Call(StatementSyntax statement) =>
		statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } ? call : null;

	// Debug.LogError(...) or UnityEngine.Debug.LogError(...): a call whose
	// receiver is another type only happens to share the method's name.
	private static bool IsDebugLogError(InvocationExpressionSyntax call)
	{
		if (call.Expression is not MemberAccessExpressionSyntax access || access.Name.Identifier.ValueText != "LogError")
		{
			return false;
		}
		return access.Expression is IdentifierNameSyntax { Identifier.ValueText: "Debug" }
			|| access.Expression is MemberAccessExpressionSyntax
			{
				Expression: IdentifierNameSyntax { Identifier.ValueText: "UnityEngine" },
				Name: IdentifierNameSyntax { Identifier.ValueText: "Debug" },
			};
	}

	// The reporting arguments may name things but may not call anything except
	// nameof: a call such as Helper() can dispatch the very action the default
	// exists to refuse.
	private static bool ArgumentsCallOnlyNameof(InvocationExpressionSyntax call)
	{
		foreach (var argument in call.ArgumentList.Arguments)
		{
			foreach (var invocation in argument.Expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
			{
				if (ReflectionSites.CalledName(invocation) != "nameof")
				{
					return false;
				}
			}
		}
		return true;
	}

	private void CheckSwitch(
		ModelType type,
		ModelType target,
		MethodDeclarationSyntax invoke,
		List<StatementSyntax> statements,
		IReadOnlyList<(ModelEnumMember Member, BigInteger Value)> kinds,
		List<string> problems)
	{
		var file = type.FilePath;
		var name = type.NameWithoutNamespace;
		if (statements.Count != 1 || statements[0] is not SwitchStatementSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: KindField } } switchStatement)
		{
			problems.Add($"{file}: {name}.Invoke must be one switch on {KindField} (line {LineOf(invoke)})");
			return;
		}
		var cases = new Dictionary<string, int>(StringComparer.Ordinal);
		var hasDefault = false;
		// The default only reports an unknown kind, so it may touch none of the
		// action's serialized fields: a field is its target, its kind or an
		// argument, and using one could dispatch or change what Invoke does.
		var fields = _model.BaseChain(type).Prepend(type)
			.SelectMany(t => t.Fields)
			.Where(f => f.IsSerializedField)
			.Select(f => f.Name)
			.ToHashSet(StringComparer.Ordinal);
		foreach (var section in switchStatement.Sections)
		{
			var line = LineOf(section);
			if (section.Labels.Any(l => l is DefaultSwitchLabelSyntax))
			{
				hasDefault = true;
				if (section.Labels.Count != 1)
				{
					problems.Add($"{file}: {name}.Invoke: default shares its section with a case (line {line})");
				}
				if (section.DescendantNodes().OfType<IdentifierNameSyntax>().FirstOrDefault(i => fields.Contains(i.Identifier.ValueText)) is { } field)
				{
					problems.Add($"{file}: {name}.Invoke: default must not use the action's field {field.Identifier.ValueText}; an unknown kind only logs an error (line {line})");
				}
				if (section.Statements.Count != 2 || Call(section.Statements[0]) is not { } log ||
					!IsDebugLogError(log) || section.Statements[1] is not BreakStatementSyntax)
				{
					problems.Add($"{file}: {name}.Invoke: default must log the unknown kind with Debug.LogError and break (line {line})");
				}
				else if (!ArgumentsCallOnlyNameof(log))
				{
					problems.Add($"{file}: {name}.Invoke: default may not call anything in its LogError arguments except nameof (line {line})");
				}
				continue;
			}
			if (section.Labels.Count != 1 ||
				section.Labels[0] is not CaseSwitchLabelSyntax { Value: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: KindName } } access })
			{
				problems.Add($"{file}: {name}.Invoke: each section has one label, case {KindName}.Member (line {line})");
				continue;
			}
			var member = access.Name.Identifier.ValueText;
			cases[member] = cases.GetValueOrDefault(member) + 1;
			if (!kinds.Any(k => k.Member.Name == member))
			{
				problems.Add($"{file}: {name}.Invoke: {KindName}.{member} is not a member (line {line})");
				continue;
			}
			if (member == NoKind)
			{
				problems.Add($"{file}: {name}.Invoke: {KindName}.{NoKind} is not an action; leave it to default (line {line})");
				continue;
			}
			if (section.Statements.Count != 2 || Call(section.Statements[0]) is not { } call || section.Statements[1] is not BreakStatementSyntax)
			{
				problems.Add($"{file}: {name}.Invoke: case {KindName}.{member} must be one call of a method of {TargetField} and break (line {line})");
				continue;
			}
			CheckCall(type, target, call, member, problems);
		}
		if (!hasDefault)
		{
			problems.Add($"{file}: {name}.Invoke has no default that logs an unknown kind (line {LineOf(switchStatement)})");
		}
		foreach (var (member, _) in kinds.Where(k => k.Member.Name != NoKind))
		{
			var found = cases.GetValueOrDefault(member.Name);
			if (found != 1)
			{
				problems.Add($"{file}: {name}.Invoke has {found} case(s) for {KindName}.{member.Name}; each member has exactly one (line {member.Line})");
			}
		}
	}

	// m_target.Method(fields...): Method is a method of the target type (or a
	// base class), named like its Kind member when there is one, taking the
	// action's serialized fields in parameter order.
	private void CheckCall(ModelType type, ModelType target, InvocationExpressionSyntax call, string? kind, List<string> problems)
	{
		var file = type.FilePath;
		var name = type.NameWithoutNamespace;
		var line = LineOf(call);
		if (call.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: TargetField } } access)
		{
			problems.Add($"{file}: {name}.Invoke calls {call.Expression}, not a method of {TargetField} (line {line})");
			return;
		}
		var method = access.Name.Identifier.ValueText;
		if (kind != null && method != kind)
		{
			problems.Add($"{file}: {name}.Invoke: case {KindName}.{kind} calls {method}; a kind is named after the method it calls (line {line})");
		}
		var arguments = new List<ModelField>();
		foreach (var argument in call.ArgumentList.Arguments)
		{
			var field = argument.Expression is IdentifierNameSyntax identifier
				? type.Fields.FirstOrDefault(f => f.Name == identifier.Identifier.ValueText && f.IsSerializedField && !f.IsStatic)
				: null;
			if (field == null || argument.RefKindKeyword.RawKind != 0 || argument.NameColon != null)
			{
				problems.Add($"{file}: {name}.Invoke passes {argument} to {method}; pass a serialized field of the action (line {line})");
				return;
			}
			arguments.Add(field);
		}
		var candidates = _model.FindMethods(target, method).Where(m => m.Access is "public" or "internal").ToList();
		if (candidates.Count == 0)
		{
			problems.Add($"{file}: {name}.Invoke calls {target.NameWithoutNamespace}.{method}, which is not a public or internal method (line {line})");
			return;
		}
		var passed = arguments.Select(f => _model.ReflectionTypeName(f.TypeName, type)).ToList();
		if (!candidates.Any(m => m.ParameterTypes.Count == passed.Count &&
								 m.ParameterTypes.Select(p => _model.ReflectionTypeName(p, target)).SequenceEqual(passed, StringComparer.Ordinal)))
		{
			problems.Add($"{file}: {name}.Invoke passes ({string.Join(", ", passed)}) to {target.NameWithoutNamespace}.{method}, which takes "
						 + string.Join(" or ", candidates.Select(m => "(" + string.Join(", ", m.ParameterTypes.Select(p => _model.ReflectionTypeName(p, target))) + ")"))
						 + $" (line {line})");
		}
	}

	private void LoadMigrated(string root, List<string> problems)
	{
		var path = Path.Combine(root, MigratedListPath);
		if (!File.Exists(path))
		{
			problems.Add($"{MigratedListPath}: missing");
			return;
		}
		var number = 0;
		foreach (var raw in File.ReadLines(path))
		{
			number++;
			var line = raw.Trim();
			if (line.Length == 0 || line.StartsWith('#'))
			{
				continue;
			}
			if (!_migrated.Add(line))
			{
				problems.Add($"{MigratedListPath}: {line} is listed twice (line {number})");
			}
			if (!File.Exists(Path.Combine(root, line)))
			{
				problems.Add($"{MigratedListPath}: {line} does not exist (line {number})");
			}
		}
	}

	private bool IsPressAction(ModelType? type) =>
		type != null && _base != null && (type == _base || _model.BaseChain(type).Contains(_base));

	private bool IsAssignable(ModelType type, ModelType to) => type == to || _model.BaseChain(type).Contains(to);

	private List<(ModelField Field, ModelType Declared)> ActionFields(ModelType type)
	{
		if (!_actionFields.TryGetValue(type, out var fields))
		{
			fields = new List<(ModelField, ModelType)>();
			foreach (var field in _model.BaseChain(type).Prepend(type).SelectMany(t => t.Fields).Where(f => f.IsSerializedField && !f.IsStatic))
			{
				if (_model.ResolveTypeName(field.TypeName, field.DeclaringType) is { } declared && IsPressAction(declared))
				{
					fields.Add((field, declared));
				}
			}
			_actionFields[type] = fields;
		}
		return fields;
	}

	private ModelType? ScriptType(YamlDocument document)
	{
		if (document.TypeName != "MonoBehaviour" || document.Child("m_Script") is not { } script ||
			UnityYaml.ScriptGuid(script.Value) is not { } guid || !_model.GuidToScript.TryGetValue(guid, out var path))
		{
			return null;
		}
		return _model.TypeForScript(path);
	}

	/// <summary>Checks the actions and the references to them in one prefab, scene or asset.</summary>
	public void CheckAsset(string relative, List<YamlDocument> documents, List<string> problems)
	{
		if (_base == null)
		{
			return;
		}
		var byId = documents.GroupBy(d => d.FileId).ToDictionary(g => g.Key, g => g.First());
		var users = new Dictionary<long, int>();
		var actions = new List<(YamlDocument Document, Action Action)>();
		foreach (var document in documents)
		{
			var type = ScriptType(document);
			if (type == null)
			{
				continue;
			}
			if (_actions.TryGetValue(type, out var action))
			{
				actions.Add((document, action));
			}
			foreach (var (field, declared) in ActionFields(type))
			{
				if (document.Child(field.Name) is not { } node)
				{
					continue;
				}
				var id = UnityYaml.FileIdOf(node.Value);
				if (id is null or 0)
				{
					continue;
				}
				if (UnityYaml.ScriptGuid(node.Value) != null)
				{
					problems.Add($"{relative}: {type.NameWithoutNamespace}.{field.Name} references an action in another asset; an action is on its button (line {node.Line})");
					continue;
				}
				if (!byId.TryGetValue(id.Value, out var referenced) || ScriptType(referenced) is not { } referencedType || !_actions.ContainsKey(referencedType))
				{
					problems.Add($"{relative}: {type.NameWithoutNamespace}.{field.Name} references {id}, which is not a PressAction of this file (line {node.Line})");
					continue;
				}
				users[id.Value] = users.GetValueOrDefault(id.Value) + 1;
				if (!IsAssignable(referencedType, declared))
				{
					problems.Add($"{relative}: {type.NameWithoutNamespace}.{field.Name} references a {referencedType.NameWithoutNamespace}, which is not a {declared.NameWithoutNamespace} (line {node.Line})");
				}
				if (UnityYaml.FileIdOf(document.Child("m_GameObject")?.Value ?? "") != UnityYaml.FileIdOf(referenced.Child("m_GameObject")?.Value ?? ""))
				{
					problems.Add($"{relative}: {type.NameWithoutNamespace}.{field.Name} references an action on another GameObject; an action is on its button (line {node.Line})");
				}
			}
		}

		foreach (var (document, action) in actions)
		{
			var name = action.Type.NameWithoutNamespace;
			var used = users.GetValueOrDefault(document.FileId);
			if (used != 1)
			{
				problems.Add($"{relative}: {name} {document.FileId} is used by {used} buttons; an action belongs to exactly one (line {document.Line})");
			}
			var targetNode = document.Child(TargetField);
			var targetId = targetNode == null ? null : UnityYaml.FileIdOf(targetNode.Value);
			if (targetId is null or 0)
			{
				problems.Add($"{relative}: {name} {document.FileId} has no {TargetField} (line {document.Line})");
			}
			else if (UnityYaml.ScriptGuid(targetNode!.Value) != null)
			{
				problems.Add($"{relative}: {name}.{TargetField} references another asset (line {targetNode.Line})");
			}
			else if (!byId.TryGetValue(targetId.Value, out var targetDocument) || ScriptType(targetDocument) is not { } targetType)
			{
				problems.Add($"{relative}: {name}.{TargetField} references {targetId}, which is not a script component of this file (line {targetNode.Line})");
			}
			else if (!IsAssignable(targetType, action.Target))
			{
				problems.Add($"{relative}: {name}.{TargetField} references a {targetType.NameWithoutNamespace}, which is not a {action.Target.NameWithoutNamespace} (line {targetNode.Line})");
			}
			if (action.Kinds != null)
			{
				var kindNode = document.Child(KindField);
				var stored = kindNode?.Value.Trim() ?? "0";
				var valid = BigInteger.TryParse(stored, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) &&
							action.Kinds.Any(k => k.Value == value && k.Member.Name != NoKind);
				if (!valid)
				{
					problems.Add($"{relative}: {name}.{KindField} {stored} is {NoKind} or not a value of {name}.{KindName} (line {kindNode?.Line ?? document.Line})");
				}
			}
		}

		if (_migrated.Contains(relative))
		{
			foreach (var document in documents)
			{
				foreach (var node in document.Children.SelectMany(UnityYaml.Walk))
				{
					if (node.Child("m_targetComponent") is not { } component || node.Child("m_methodToInvoke") is not { } method)
					{
						continue;
					}
					if (component.Value.Trim().Length > 0 || method.Value.Trim().Length > 0 ||
						UnityYaml.FileIdOf(node.ChildValue("m_targetObject") ?? "") is not (null or 0))
					{
						problems.Add($"{relative}: a MethodCaller is set in an asset {MigratedListPath} lists as migrated; use a PressAction (line {component.Line})");
					}
				}
				// A PullButton sent its methodToCall to its callObject.
				if (ScriptType(document) is { } type && _model.BaseChain(type).Prepend(type).Any(t => t.NameWithoutNamespace == PullButtonName))
				{
					var pullMethod = document.Child("methodToCall");
					var callObject = document.Child("callObject");
					if ((pullMethod != null && pullMethod.Value.Trim().Length > 0) || UnityYaml.FileIdOf(callObject?.Value ?? "") is not (null or 0))
					{
						problems.Add($"{relative}: a PullButton's methodToCall or callObject is set in an asset {MigratedListPath} lists as migrated; use a PressAction (line {(pullMethod ?? callObject)!.Line})");
					}
				}
			}
		}
	}
}
