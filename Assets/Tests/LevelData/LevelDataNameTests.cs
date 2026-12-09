using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.LevelDataTests
{
	/// <summary>Checks that renamed members still get their values from the shipped level data.</summary>
	// Level data (*_data.bytes) names members by their old names, and
	// [LevelDataName] keeps those names for renamed members. These tests load the
	// shipped levels with the game's own ObjectDeserializer, so unlike the name
	// guards they run game code: one deserializer call per payload on a hidden
	// object that is destroyed again. No scene is opened. tools/namecheck checks
	// every alias against the data without Unity; the last test checks what only
	// Unity's reflection can see, the members Unity's own classes declare.
	public sealed class LevelDataNameTests
	{
		private const BindingFlags MemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

		// Test asmdefs cannot reference the predefined Assembly-CSharp.
		private static readonly Type Support = Type.GetType("RiseAndSwine.TestSupport.LevelDataTestSupport, Assembly-CSharp", throwOnError: true);
		private static readonly Type AttributeType = Type.GetType("RiseAndSwine.Core.LevelDataNameAttribute, Assembly-CSharp", throwOnError: true);

		private HashSet<EntityId> m_objects;

		[SetUp]
		public void RecordObjects()
		{
			m_objects = new HashSet<EntityId>(LevelDataNameTests.NonAssetObjects().Select(item => item.GetEntityId()));
		}

		[TearDown]
		public void NothingIsLeftBehind()
		{
			List<string> created = LevelDataNameTests.NonAssetObjects()
				.Where(item => !m_objects.Contains(item.GetEntityId()))
				.Select(item => item.GetType().Name + " " + item.name + " (" + item.hideFlags + ")")
				.ToList();
			Assert.IsEmpty(created, "The test left objects behind:\n" + string.Join("\n", created));
		}

		// TimeChallenge.TargetTime was m_targetTime, the name every level stores.
		// Without [LevelDataName("m_targetTime")] the deserializer logs an error,
		// which fails the test, and the limit stays 0.
		[Test]
		public void ShippedLevelsSetTheTimeChallengeLimit()
		{
			int payloads = 0;
			List<string> problems = new List<string>();
			string bundled = Path.Combine(Application.dataPath, "BundledAssets");
			foreach (string file in Directory.EnumerateFiles(bundled, "*_data.bytes", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
			{
				foreach (byte[] payload in LevelDataNameTests.Payloads(File.ReadAllBytes(file)))
				{
					string[] lines = Encoding.UTF8.GetString(payload).TrimStart('\uFEFF').Split('\n');
					float? expected = LevelDataNameTests.TargetTime(lines);
					if (expected == null)
					{
						continue;
					}
					payloads++;
					string objectName = lines[0].Substring("GameObject ".Length);
					float actual = (float)LevelDataNameTests.Support.GetMethod("ReadTimeChallengeLimit").Invoke(null, new object[] { objectName, payload });
					if (actual != expected.Value)
					{
						problems.Add(file.Substring(bundled.Length + 1) + " " + objectName + ": the data says " + expected.Value.ToString(CultureInfo.InvariantCulture) + ", the challenge has " + actual.ToString(CultureInfo.InvariantCulture));
					}
				}
			}
			Assert.That(payloads, Is.GreaterThan(0), "No level has a TimeChallenge with m_targetTime; the test checks nothing.");
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		// The prefab still stores m_targetTime until Unity reserializes it;
		// [FormerlySerializedAs] maps it, as [LevelDataName] does for level data.
		[Test]
		public void ThePrefabKeepsItsTimeLimit()
		{
			const string path = "Assets/Prefab/TimeChallenge.prefab";
			string stored = File.ReadAllLines(path)
				.Select(line => line.Trim())
				.Where(line => line.StartsWith("m_targetTime: ", StringComparison.Ordinal) || line.StartsWith("TargetTime: ", StringComparison.Ordinal))
				.Select(line => line.Substring(line.IndexOf(": ", StringComparison.Ordinal) + 2))
				.Single();
			float actual = (float)LevelDataNameTests.Support.GetMethod("PrefabTimeChallengeLimit").Invoke(null, new object[] { path });
			Assert.That(actual, Is.EqualTo(float.Parse(stored, CultureInfo.InvariantCulture)));
		}

		// ObjectDeserializer tries an alias only when no field or property has
		// the name, so an alias that a member Unity declares (Component.name,
		// Behaviour.enabled, ...) shadows is never used. Same lookups as the game:
		// GetField/GetProperty, then the aliases of the members GetFields and
		// GetProperties return. tools/namecheck checks the game's own members.
		[Test]
		public void AliasesAreNotShadowedOrAmbiguous()
		{
			int aliases = 0;
			List<string> problems = new List<string>();
			PropertyInfo nameProperty = LevelDataNameTests.AttributeType.GetProperty("Name");
			foreach (Type type in LevelDataNameTests.AttributeType.Assembly.GetTypes().Where(type => !type.IsInterface && !type.IsEnum).OrderBy(type => type.FullName, StringComparer.Ordinal))
			{
				Dictionary<string, MemberInfo> owners = new Dictionary<string, MemberInfo>(StringComparer.Ordinal);
				IEnumerable<MemberInfo> members = type.GetFields(LevelDataNameTests.MemberFlags).Cast<MemberInfo>().Concat(type.GetProperties(LevelDataNameTests.MemberFlags));
				foreach (MemberInfo member in members)
				{
					foreach (object attribute in member.GetCustomAttributes(LevelDataNameTests.AttributeType, false))
					{
						string alias = (string)nameProperty.GetValue(attribute);
						string where = type.FullName + ": " + member.DeclaringType.FullName + "." + member.Name + " [LevelDataName(\"" + alias + "\")]";
						if (member.DeclaringType == type)
						{
							aliases++;
						}
						if (LevelDataNameTests.ResolvesDirectly(type, alias))
						{
							problems.Add(where + " is shadowed by a member with that name");
						}
						MemberInfo other;
						if (owners.TryGetValue(alias, out other) && other != member)
						{
							problems.Add(where + " is also on " + other.DeclaringType.FullName + "." + other.Name);
						}
						owners[alias] = member;
					}
				}
			}
			Assert.That(aliases, Is.GreaterThan(0), "No [LevelDataName] found; the test checks nothing.");
			Assert.IsEmpty(problems.Distinct().ToList(), string.Join("\n", problems.Distinct()));
		}

		// Every alias as written, checked on the type that declares it and on
		// every class derived from it, with the lookups ObjectDeserializer uses
		// there. A property that overrides or redeclares one with an alias hides
		// it from GetProperties, and the attribute is not inherited, so the
		// alias is lost unless the override repeats it; an override that only
		// declares get has no setter. A private member of a base class is not
		// returned by design (namecheck reports level data that relies on one).
		[Test]
		public void DeclaredAliasesReachDerivedTypes()
		{
			int aliases = 0;
			List<string> problems = new List<string>();
			PropertyInfo nameProperty = LevelDataNameTests.AttributeType.GetProperty("Name");
			Type[] types = LevelDataNameTests.AttributeType.Assembly.GetTypes().Where(type => !type.IsInterface && !type.IsEnum).OrderBy(type => type.FullName, StringComparer.Ordinal).ToArray();
			foreach (Type declaring in types)
			{
				IEnumerable<MemberInfo> declared = declaring.GetFields(LevelDataNameTests.MemberFlags | BindingFlags.DeclaredOnly).Cast<MemberInfo>()
					.Concat(declaring.GetProperties(LevelDataNameTests.MemberFlags | BindingFlags.DeclaredOnly));
				foreach (MemberInfo member in declared)
				{
					bool isPrivate = member is FieldInfo field ? field.IsPrivate : ((PropertyInfo)member).GetAccessors(true).All(accessor => accessor.IsPrivate);
					foreach (object attribute in member.GetCustomAttributes(LevelDataNameTests.AttributeType, false))
					{
						aliases++;
						string alias = (string)nameProperty.GetValue(attribute);
						foreach (Type type in types.Where(type => declaring.IsAssignableFrom(type) && (type == declaring || !isPrivate)))
						{
							string where = declaring.FullName + "." + member.Name + " [LevelDataName(\"" + alias + "\")] on " + type.FullName;
							MemberInfo found = LevelDataNameTests.FindAlias(type, alias, nameProperty);
							if (found == null)
							{
								problems.Add(where + ": GetFields/GetProperties return no member with this alias");
							}
							else if (found is PropertyInfo property && !property.CanWrite)
							{
								problems.Add(where + ": " + property.DeclaringType.FullName + "." + property.Name + " has no setter there");
							}
						}
					}
				}
			}
			Assert.That(aliases, Is.GreaterThan(0), "No [LevelDataName] found; the test checks nothing.");
			Assert.IsEmpty(problems, string.Join("\n", problems));
		}

		// The member ObjectDeserializer's alias table would hold: fields first.
		private static MemberInfo FindAlias(Type type, string alias, PropertyInfo nameProperty)
		{
			IEnumerable<MemberInfo> members = type.GetFields(LevelDataNameTests.MemberFlags).Cast<MemberInfo>().Concat(type.GetProperties(LevelDataNameTests.MemberFlags));
			return members.FirstOrDefault(member => member.GetCustomAttributes(LevelDataNameTests.AttributeType, false)
				.Any(attribute => (string)nameProperty.GetValue(attribute) == alias));
		}

		private static bool ResolvesDirectly(Type type, string name)
		{
			try
			{
				return type.GetField(name, LevelDataNameTests.MemberFlags) != null || type.GetProperty(name, LevelDataNameTests.MemberFlags) != null;
			}
			catch (AmbiguousMatchException)
			{
				return true;
			}
		}

		// The m_targetTime value under "Component TimeChallenge", or null.
		private static float? TargetTime(string[] lines)
		{
			bool inChallenge = false;
			foreach (string line in lines)
			{
				if (line.StartsWith("\t", StringComparison.Ordinal) && !line.StartsWith("\t\t", StringComparison.Ordinal))
				{
					inChallenge = line == "\tComponent TimeChallenge";
				}
				else if (inChallenge && line.StartsWith("\t\tFloat m_targetTime = ", StringComparison.Ordinal))
				{
					return float.Parse(line.Substring("\t\tFloat m_targetTime = ".Length), CultureInfo.InvariantCulture);
				}
			}
			return null;
		}

		// LevelLoader stores each object's ObjectDeserializer text as an Int32
		// length followed by UTF-8 with a BOM, starting "GameObject <name>"
		// (tools/namecheck/ObjectData.cs finds them the same way).
		private static IEnumerable<byte[]> Payloads(byte[] bytes)
		{
			byte[] marker = Encoding.UTF8.GetBytes("\uFEFFGameObject ");
			int search = 0;
			while (true)
			{
				int offset = LevelDataNameTests.IndexOf(bytes, marker, search);
				if (offset < 0)
				{
					yield break;
				}
				int length = offset >= 4 ? BitConverter.ToInt32(bytes, offset - 4) : 0;
				if (length > 0 && offset + length <= bytes.Length)
				{
					byte[] payload = new byte[length];
					Array.Copy(bytes, offset, payload, 0, length);
					yield return payload;
					search = offset + length;
				}
				else
				{
					search = offset + marker.Length;
				}
			}
		}

		private static int IndexOf(byte[] bytes, byte[] marker, int start)
		{
			for (int i = start; i <= bytes.Length - marker.Length; i++)
			{
				int j = 0;
				while (j < marker.Length && bytes[i + j] == marker[j])
				{
					j++;
				}
				if (j == marker.Length)
				{
					return i;
				}
			}
			return -1;
		}

		// Scene, hidden and DontSave objects, as the name guards count them.
		private static IEnumerable<UnityEngine.Object> NonAssetObjects()
		{
			return Resources.FindObjectsOfTypeAll<UnityEngine.Object>()
				.Where(item => !EditorUtility.IsPersistent(item) &&
							   (item is GameObject || (item.hideFlags & HideFlags.DontSave) != 0));
		}
	}
}
