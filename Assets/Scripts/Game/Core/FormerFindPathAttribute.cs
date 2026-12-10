using System;
using System.Diagnostics;

namespace RiseAndSwine.Core
{
	/// <summary>Marks a serialized reference that replaced a <c>transform.Find</c> of this path.</summary>
	// H5 step 3a (docs/plans/phase-h5.md) turns name lookups below a script's
	// own transform into [SerializeField] references. The field keeps the path
	// the code used to look up, so the migration stays traceable and checkable:
	// the Editor tool FindMigration (Assets/Editor/FindMigration.cs) writes the
	// field on every prefab that uses the script from exactly this path, and
	// the name guard FindMigrationTests asserts on every Unity check that the
	// field is set and is still the object Transform.Find(path) returns from
	// the component's transform. FindClassifier's `rewrite` command adds both.
	// Only the Editor reads it, so players do not carry it.
	[Conditional("UNITY_EDITOR")]
	[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
	public sealed class FormerFindPathAttribute : Attribute
	{
		public FormerFindPathAttribute(string path)
		{
			Path = path;
		}

		public string Path { get; }
	}
}
