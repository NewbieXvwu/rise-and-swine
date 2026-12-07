#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Edit mode checks of the part registry (PartRegistry, resource IDs note
	/// I2-4) for PartRegistryTests, which lives in an asmdef and calls these
	/// through reflection. Each check builds its own registry from the
	/// GameData asset the test passes, and destroys what it made; it returns
	/// what went wrong, or null. The lookups are compared with copies of the
	/// scans they replaced (Reference*), so the old overloads, which now
	/// forward to the ID ones, are checked against the old behaviour.
	/// </summary>
	public static class PartRegistryTestSupport
	{
		// The only save key the lookups read: GetCustomPart hides the
		// pumpkin's skins until the secret pumpkin was found.
		private const string SecretPumpkinKey = "SecretPumpkin";

		/// <summary>
		/// The calls CheckMaxLookups makes with BasePart.PartType.MAX, each of
		/// which logs that 49 is not a part integer.
		/// </summary>
		public const int MaxLookups = 6;

		/// <summary>
		/// The registry has one definition per prefab of m_parts, in that order,
		/// each with the prefab's ID in the frozen table, and is frozen.
		/// </summary>
		public static string CheckRegistration(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			Registry<PartDefinition> parts = PartRegistry.Build(gameData);
			try
			{
				if (parts.All.Count != gameData.m_parts.Count)
				{
					errors.Add($"{parts.All.Count} definitions for {gameData.m_parts.Count} prefabs");
				}
				for (int i = 0; i < Math.Min(parts.All.Count, gameData.m_parts.Count); i++)
				{
					PartDefinition definition = parts.All[i];
					GameObject prefab = gameData.m_parts[i];
					if (definition.Prefab != prefab)
					{
						errors.Add($"definition {i} is {definition.Prefab.name}, m_parts[{i}] is {prefab.name}");
						continue;
					}
					BasePart part = prefab.GetComponent<BasePart>();
					LegacyPartIds.Row row = LegacyPartIds.InLegacyOrder.FirstOrDefault(candidate => candidate.Integer == (int)part.m_partType);
					if (!row.Id.IsValid || definition.Id != row.Id || part.Id != row.Id)
					{
						errors.Add($"{prefab.name} ({part.m_partType}): the definition is '{definition.Id}', the part '{part.Id}', the table '{row.Id}'");
					}
					if (!parts.TryGet(definition.Id, out PartDefinition found) || found != definition)
					{
						errors.Add($"'{definition.Id}' does not find {prefab.name}");
					}
				}
				PartDefinition late = PartDefinition.Create(ResourceId.Parse("rs:part_registry_test"), null);
				try
				{
					parts.Register(late);
					errors.Add("the registry is not frozen");
				}
				catch (InvalidOperationException)
				{
					// Frozen, as expected; Register logged an error, which the
					// test expects.
				}
				finally
				{
					Object.DestroyImmediate(late);
				}
			}
			finally
			{
				Destroy(parts);
			}
			return Report(errors);
		}

		/// <summary>
		/// For every BasePart.PartType but MAX, the old GetPart, GetCustomPart
		/// (both), GetCustomPartIndex and FindPartDesc and their ID versions
		/// give what the old scans gave: the same object, the same index or
		/// the same exception. With <paramref name="secretPumpkin" /> the save
		/// has the SecretPumpkin key, which GetCustomPart(Pumpkin) needs.
		/// </summary>
		public static string CheckLookups(Object asset, bool secretPumpkin)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			Run(gameData, secretPumpkin, constructionUI =>
			{
				foreach (BasePart.PartType type in Enum.GetValues(typeof(BasePart.PartType)))
				{
					if (type != BasePart.PartType.MAX)
					{
						Compare(gameData, constructionUI, type, IdOf(type), errors);
					}
				}
				// The cases the note names, so a lookup that returns null for
				// everything cannot pass.
				Expect(gameData.GetPart(PartIds.Basket) == null, "GetPart(Basket) is not null", errors);
				Expect(gameData.GetPart(PartIds.JetEngine) == null, "GetPart(JetEngine) is not null", errors);
				Expect(gameData.GetPart(PartIds.Balloon) != null, "GetPart(Balloon) is null", errors);
				Expect(constructionUI.FindPartDesc(PartIds.Pig) != null, "FindPartDesc(Pig) is null", errors);
				Expect((gameData.GetCustomPart(PartIds.Pumpkin) != null) == secretPumpkin,
					$"GetCustomPart(Pumpkin) is {(secretPumpkin ? "null" : "not null")} {(secretPumpkin ? "with" : "without")} the {SecretPumpkinKey} key", errors);
				Expect(gameData.GetCustomPart(PartIds.Balloon) != null, "GetCustomPart(Balloon) is null", errors);
			});
			return Report(errors);
		}

		/// <summary>
		/// MAX is not a part: each old lookup with it gives what the old scan
		/// gave, after the table logs that 49 has no ID (MaxLookups times).
		/// </summary>
		public static string CheckMaxLookups(Object asset)
		{
			GameData gameData = (GameData)asset;
			List<string> errors = new List<string>();
			Run(gameData, false, constructionUI =>
			{
				const BasePart.PartType type = BasePart.PartType.MAX;
				Same($"GetPart({type})", () => ReferenceGetPart(gameData, type), () => gameData.GetPart(type), errors);
				Same($"GetCustomPart({type})", () => ReferenceGetCustomPart(gameData, type), () => gameData.GetCustomPart(type), errors);
				Same($"GetCustomPart({type}, 0)", () => ReferenceGetCustomPart(gameData, type, 0), () => gameData.GetCustomPart(type, 0), errors);
				Same($"GetCustomPart({type}, 1)", () => ReferenceGetCustomPart(gameData, type, 1), () => gameData.GetCustomPart(type, 1), errors);
				Same($"GetCustomPartIndex({type})", () => ReferenceGetCustomPartIndex(gameData, type, "missing"), () => gameData.GetCustomPartIndex(type, "missing"), errors);
				Same($"FindPartDesc({type})", () => ReferenceFindPartDesc(constructionUI, type), () => constructionUI.FindPartDesc(type), errors);
			});
			return Report(errors);
		}

		// Compares every lookup of one part type: the copy of the old scan,
		// the old overload and the ID version.
		private static void Compare(GameData gameData, ConstructionUI constructionUI, BasePart.PartType type, ResourceId id, List<string> errors)
		{
			Same($"GetPart({type})", () => ReferenceGetPart(gameData, type), () => gameData.GetPart(type), errors);
			Same($"GetPart('{id}')", () => ReferenceGetPart(gameData, type), () => gameData.GetPart(id), errors);
			Same($"GetCustomPart({type})", () => ReferenceGetCustomPart(gameData, type), () => gameData.GetCustomPart(type), errors);
			Same($"GetCustomPart('{id}')", () => ReferenceGetCustomPart(gameData, type), () => gameData.GetCustomPart(id), errors);
			Same($"FindPartDesc({type})", () => ReferenceFindPartDesc(constructionUI, type), () => constructionUI.FindPartDesc(type), errors);
			Same($"FindPartDesc('{id}')", () => ReferenceFindPartDesc(constructionUI, type), () => constructionUI.FindPartDesc(id), errors);
			// Every skin index the lists have, one past them, and 0 and -1 for
			// the part's own prefab.
			int skins = gameData.m_customParts.Where(info => info.PartType == type).Select(info => info.PartList.Count).DefaultIfEmpty(0).Max();
			for (int index = -1; index <= skins + 1; index++)
			{
				int customIndex = index;
				Same($"GetCustomPart({type}, {customIndex})", () => ReferenceGetCustomPart(gameData, type, customIndex), () => gameData.GetCustomPart(type, customIndex), errors);
				Same($"GetCustomPart('{id}', {customIndex})", () => ReferenceGetCustomPart(gameData, type, customIndex), () => gameData.GetCustomPart(id, customIndex), errors);
			}
			List<string> names = new List<string> { "missing" };
			GameObject prefab = ReferenceGetPart(gameData, type);
			if (prefab != null)
			{
				names.Add(prefab.name);
			}
			names.AddRange(gameData.m_customParts.Where(info => info.PartType == type).SelectMany(info => info.PartList).Select(part => part.name));
			foreach (string name in names)
			{
				Same($"GetCustomPartIndex({type}, {name})", () => ReferenceGetCustomPartIndex(gameData, type, name), () => gameData.GetCustomPartIndex(type, name), errors);
				Same($"GetCustomPartIndex('{id}', {name})", () => ReferenceGetCustomPartIndex(gameData, type, name), () => gameData.GetCustomPartIndex(id, name), errors);
			}
		}

		// Installs a save without or with the SecretPumpkin key, a registry
		// built from gameData and a hidden build menu with one entry per
		// prefab of m_parts, in that order, as ConstructionUI fills it; runs
		// the check and puts everything back.
		private static void Run(GameData gameData, bool secretPumpkin, Action<ConstructionUI> check)
		{
			FieldInfo progressField = typeof(GameProgress).GetField("m_data", BindingFlags.Static | BindingFlags.NonPublic);
			if (progressField == null)
			{
				throw new InvalidOperationException("GameProgress.m_data was not found");
			}
			object previousProgress = progressField.GetValue(null);
			// Never loaded or saved: the path is only a name.
			SettingsData progress = new SettingsData("rs-part-registry-test.xml", false, string.Empty);
			if (secretPumpkin)
			{
				progress.SetBool(SecretPumpkinKey, true);
			}
			Registry<PartDefinition> parts = PartRegistry.Build(gameData);
			(GameData Source, Registry<PartDefinition> Parts) previousParts = PartRegistry.Swap(gameData, parts);
			GameObject host = EditorUtility.CreateGameObjectWithHideFlags("PartRegistryTest", HideFlags.HideAndDontSave, typeof(ConstructionUI));
			progressField.SetValue(null, progress);
			try
			{
				ConstructionUI constructionUI = host.GetComponent<ConstructionUI>();
				foreach (GameObject prefab in gameData.m_parts)
				{
					constructionUI.PartDescriptors.Add(new ConstructionUI.PartDesc { part = prefab.GetComponent<BasePart>() });
				}
				check(constructionUI);
			}
			finally
			{
				progressField.SetValue(null, previousProgress);
				Object.DestroyImmediate(host);
				PartRegistry.Swap(previousParts.Source, previousParts.Parts);
				Destroy(parts);
			}
		}

		// The ID of a part type as the table gives it; Unknown is None.
		private static ResourceId IdOf(BasePart.PartType type)
		{
			return LegacyPartIds.InLegacyOrder.FirstOrDefault(row => row.LegacyType == type).Id;
		}

		// GameData.GetPart before I2-4.
		private static GameObject ReferenceGetPart(GameData gameData, BasePart.PartType type)
		{
			foreach (GameObject gameObject in gameData.m_parts)
			{
				if (gameObject.GetComponent<BasePart>().m_partType == type)
				{
					return gameObject;
				}
			}
			return null;
		}

		// GameData.GetCustomPart(PartType) before I2-4.
		private static CustomPartInfo ReferenceGetCustomPart(GameData gameData, BasePart.PartType type)
		{
			foreach (CustomPartInfo customPartInfo in gameData.m_customParts)
			{
				if (type != BasePart.PartType.Pumpkin || GameProgress.HasKey(SecretPumpkinKey, GameProgress.Location.Local, null))
				{
					if (customPartInfo.PartType == type)
					{
						return customPartInfo;
					}
				}
			}
			return null;
		}

		// GameData.GetCustomPartIndex before I2-4.
		private static int ReferenceGetCustomPartIndex(GameData gameData, BasePart.PartType type, string partName)
		{
			GameObject part = ReferenceGetPart(gameData, type);
			if (part != null && part.name.Equals(partName))
			{
				return 0;
			}
			CustomPartInfo customPart = ReferenceGetCustomPart(gameData, type);
			for (int i = 0; i < customPart.PartList.Count; i++)
			{
				if (customPart.PartList[i].name.Equals(partName))
				{
					return i + 1;
				}
			}
			return -1;
		}

		// GameData.GetCustomPart(PartType, int) before I2-4.
		private static BasePart ReferenceGetCustomPart(GameData gameData, BasePart.PartType type, int customIndex)
		{
			if (customIndex <= 0)
			{
				GameObject part = ReferenceGetPart(gameData, type);
				return (!(part == null)) ? part.GetComponent<BasePart>() : null;
			}
			CustomPartInfo customPart = ReferenceGetCustomPart(gameData, type);
			if (customIndex > 0 && customIndex - 1 < customPart.PartList.Count)
			{
				return customPart.PartList[customIndex - 1];
			}
			return null;
		}

		// ConstructionUI.FindPartDesc before I2-4.
		private static ConstructionUI.PartDesc ReferenceFindPartDesc(ConstructionUI constructionUI, BasePart.PartType partType)
		{
			foreach (ConstructionUI.PartDesc partDesc in constructionUI.PartDescriptors)
			{
				if (partDesc.part.m_partType == partType)
				{
					return partDesc;
				}
			}
			return null;
		}

		// Both calls give the same object (by reference), the same value, or
		// throw the same exception type.
		private static void Same(string what, Func<object> reference, Func<object> actual, List<string> errors)
		{
			object expected = Outcome(reference);
			object found = Outcome(actual);
			bool same = expected is Type || found is Type || expected is int || found is int
				? Equals(expected, found)
				: ReferenceEquals(expected, found);
			if (!same)
			{
				errors.Add($"{what}: expected {Describe(expected)}, found {Describe(found)}");
			}
		}

		private static object Outcome(Func<object> call)
		{
			try
			{
				return call();
			}
			catch (Exception exception)
			{
				return exception.GetType();
			}
		}

		private static string Describe(object outcome)
		{
			switch (outcome)
			{
				case null:
					return "null";
				case Type exception:
					return exception.Name;
				case Object unityObject:
					return unityObject.name;
				case CustomPartInfo info:
					return $"the skins of {info.PartType}";
				case ConstructionUI.PartDesc partDesc:
					return $"the entry of {partDesc.part.name}";
				default:
					return outcome.ToString();
			}
		}

		private static void Expect(bool condition, string error, List<string> errors)
		{
			if (!condition)
			{
				errors.Add(error);
			}
		}

		private static void Destroy(Registry<PartDefinition> parts)
		{
			foreach (PartDefinition definition in parts.All)
			{
				Object.DestroyImmediate(definition);
			}
		}

		private static string Report(List<string> errors)
		{
			return errors.Count == 0 ? null : string.Join("\n", errors);
		}
	}
}
#endif
