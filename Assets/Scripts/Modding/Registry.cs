using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>
	/// An append-only set of content definitions keyed by <see cref="ResourceId" />.
	/// <see cref="All" /> keeps registration order; the dictionary is only a
	/// lookup. <see cref="Freeze" /> closes the registry to further registrations.
	/// </summary>
	public sealed class Registry<T> where T : ContentDefinition
	{
		private readonly List<T> m_definitions = new List<T>();
		private readonly Dictionary<ResourceId, T> m_byId = new Dictionary<ResourceId, T>();
		private readonly ReadOnlyCollection<T> m_readOnlyDefinitions;
		private bool m_frozen;

		/// <summary>Creates an empty registry.</summary>
		public Registry()
		{
			m_readOnlyDefinitions = m_definitions.AsReadOnly();
		}

		/// <summary>Every definition, in registration order.</summary>
		public IReadOnlyList<T> All => m_readOnlyDefinitions;

		/// <summary>
		/// Adds a definition. A null definition, an invalid ID, a duplicate ID or
		/// a call after <see cref="Freeze" /> logs an error and throws; the
		/// registry is unchanged in every case. The ID is interned when it is
		/// registered, so a later lookup by <see cref="ResourceId.Parse" /> can
		/// compare references.
		/// </summary>
		public void Register(T definition)
		{
			if (definition == null)
			{
				Debug.LogError($"{Describe()} cannot register a null definition.");
				throw new ArgumentNullException(nameof(definition));
			}
			if (m_frozen)
			{
				Debug.LogError($"{Describe()} is frozen and cannot register '{definition.Id}'.");
				throw new InvalidOperationException($"{Describe()} is frozen.");
			}
			ResourceId id = definition.Id;
			if (!id.IsValid)
			{
				Debug.LogError($"{Describe()} cannot register a definition with an invalid resource ID.");
				throw new ArgumentException("The definition has an invalid resource ID.", nameof(definition));
			}
			id = id.Interned();
			if (m_byId.ContainsKey(id))
			{
				Debug.LogError($"{Describe()} already contains a definition for '{id}'.");
				throw new ArgumentException($"A definition for '{id}' is already registered.", nameof(definition));
			}
			m_byId.Add(id, definition);
			m_definitions.Add(definition);
		}

		/// <summary>Closes the registry; later <see cref="Register" /> calls throw.</summary>
		public void Freeze()
		{
			m_frozen = true;
		}

		/// <summary>Looks up a definition without logging when it is absent.</summary>
		public bool TryGet(ResourceId id, out T definition)
		{
			return m_byId.TryGetValue(id, out definition);
		}

		/// <summary>
		/// Returns the definition registered for <paramref name="id" />. A missing
		/// ID logs an error and throws.
		/// </summary>
		public T Get(ResourceId id)
		{
			if (TryGet(id, out T definition))
			{
				return definition;
			}
			Debug.LogError($"{Describe()} has no definition for '{id}'.");
			throw new KeyNotFoundException($"{Describe()} has no definition for '{id}'.");
		}

		private static string Describe()
		{
			return $"{nameof(Registry<T>)}<{typeof(T).Name}>";
		}
	}
}
