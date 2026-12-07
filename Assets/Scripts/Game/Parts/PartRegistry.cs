using System;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>
	/// The game's parts by resource ID: one <see cref="PartDefinition" /> per
	/// prefab of <see cref="GameData.m_parts" />, registered in that list's
	/// order and then frozen (resource IDs note, I2-4).
	/// </summary>
	/// <remarks>
	/// <see cref="GameManager" /> builds it in <c>Awake</c>, from the
	/// <see cref="GameData" /> it holds, before anything looks a part up; Edit
	/// mode tools and tests call <see cref="Build" /> themselves. A lookup
	/// before that logs an error and builds it then, so the lookup still finds
	/// what the old scan of <c>m_parts</c> found. Building reads each prefab's
	/// serialized part type only: it instantiates nothing, runs no component
	/// callback and calls no <c>UnityEngine.Random</c>. Static state does not
	/// outlive a Play session, because entering Play mode reloads the script
	/// domain. The definitions are in memory until the definition assets of I3
	/// replace them; their order stays that of <c>m_parts</c>.
	/// </remarks>
	public static class PartRegistry
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_source = null;
			s_parts = null;
		}

		private static GameData s_source;
		private static Registry<PartDefinition> s_parts;

		/// <summary>
		/// The parts, in <see cref="GameData.m_parts" /> order. Null, with an
		/// error, before <see cref="Initialize" /> has run.
		/// </summary>
		public static Registry<PartDefinition> Parts
		{
			get
			{
				if (s_parts == null)
				{
					Debug.LogError($"{nameof(PartRegistry)}: the parts were read before {nameof(GameManager)} registered them.");
				}
				return s_parts;
			}
		}

		/// <summary>
		/// Registers the parts of <paramref name="gameData" />, once; a second
		/// call with the same data does nothing. <see cref="GameManager" />
		/// calls it.
		/// </summary>
		public static void Initialize(GameData gameData)
		{
			if (gameData == null)
			{
				Debug.LogError($"{nameof(PartRegistry)}: there is no {nameof(GameData)} to register the parts from.");
				return;
			}
			if (ReferenceEquals(s_source, gameData) && s_parts != null)
			{
				return;
			}
			s_parts = Build(gameData);
			s_source = gameData;
		}

		/// <summary>
		/// A new frozen registry of the prefabs of <paramref name="gameData" />,
		/// in list order. A prefab without a part, with a part type that has no
		/// ID, or with the ID of an earlier prefab logs an error and is left
		/// out, so a lookup finds the first prefab of a type, as the scan did.
		/// Null <paramref name="gameData" /> logs an error and throws.
		/// </summary>
		public static Registry<PartDefinition> Build(GameData gameData)
		{
			if (gameData == null)
			{
				Debug.LogError($"{nameof(PartRegistry)}: there is no {nameof(GameData)} to build the parts from.");
				throw new ArgumentNullException(nameof(gameData));
			}
			Registry<PartDefinition> parts = new Registry<PartDefinition>();
			foreach (GameObject prefab in gameData.m_parts)
			{
				BasePart part = prefab != null ? prefab.GetComponent<BasePart>() : null;
				if (part == null)
				{
					Debug.LogError($"{nameof(PartRegistry)}: {nameof(GameData)}.{nameof(GameData.m_parts)} has an entry without a part.");
					continue;
				}
				ResourceId id = LegacyPartIds.ToId(part.m_partType);
				if (!id.IsValid)
				{
					Debug.LogError($"{nameof(PartRegistry)}: {prefab.name} has the part type {part.m_partType}, which has no resource ID.");
					continue;
				}
				if (parts.TryGet(id, out PartDefinition first))
				{
					Debug.LogError($"{nameof(PartRegistry)}: {prefab.name} and {first.Prefab.name} are both '{id}'; lookups find {first.Prefab.name}.");
					continue;
				}
				PartDefinition definition = PartDefinition.Create(id, prefab);
				definition.name = prefab.name;
				parts.Register(definition);
			}
			parts.Freeze();
			return parts;
		}

		/// <summary>
		/// The registry <see cref="GameData" /> looks its parts up in. Before
		/// <see cref="Initialize" />, or for other data than it was given, logs
		/// an error and registers the parts of <paramref name="gameData" />.
		/// </summary>
		internal static Registry<PartDefinition> For(GameData gameData)
		{
			if (s_parts == null)
			{
				Debug.LogError($"{nameof(PartRegistry)}: a part was looked up before {nameof(GameManager)} registered the parts.");
				Initialize(gameData);
			}
			else if (!ReferenceEquals(s_source, gameData))
			{
				Debug.LogError($"{nameof(PartRegistry)}: a part was looked up in another {nameof(GameData)} than the one the parts were registered from.");
				Initialize(gameData);
			}
			return s_parts;
		}

#if UNITY_EDITOR
		/// <summary>
		/// Edit mode tests: makes <paramref name="parts" /> the registry of
		/// <paramref name="gameData" /> and returns the previous state, which
		/// the test passes back here when it ends.
		/// </summary>
		internal static (GameData Source, Registry<PartDefinition> Parts) Swap(GameData gameData, Registry<PartDefinition> parts)
		{
			(GameData, Registry<PartDefinition>) previous = (s_source, s_parts);
			s_source = gameData;
			s_parts = parts;
			return previous;
		}
#endif
	}
}
