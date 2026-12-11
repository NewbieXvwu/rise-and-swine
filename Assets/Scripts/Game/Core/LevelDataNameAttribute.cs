using System;

namespace RiseAndSwine.Core
{
	/// <summary>Gives a renamed field or property the old name the level data still uses.</summary>
	// The name a member had in Rovio's level data (*_data.bytes). The data stores
	// field and property names as text, and ObjectDeserializer assigns them by
	// name, so renaming a member in code would silently drop the level's value.
	// A renamed member keeps its old name here:
	//
	//     [LevelDataName("m_targetTime")]
	//     [FormerlySerializedAs("m_targetTime")]
	//     public float TargetTime;
	//
	// ObjectDeserializer tries the current name first and the attribute only when
	// no field or property has that name. Scalar values (Integer, Float, String,
	// Boolean, Enum, Bounds, ObjectReference) can go to a field or a property with
	// a setter; Generic, Color, Vector, Rect, Quaternion, Array and AnimationCurve
	// blocks only to a field, as before. The name is ordinal and case-sensitive.
	// [FormerlySerializedAs] is still needed for prefabs and scenes: Unity's
	// serializer does not read this attribute, and ObjectDeserializer does not
	// read that one. tools/namecheck checks every alias against the level data.
	[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = true, Inherited = false)]
	public sealed class LevelDataNameAttribute : Attribute
	{
		public LevelDataNameAttribute(string name)
		{
			Name = name;
		}

		public string Name { get; }
	}
}
