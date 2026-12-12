using System.Collections.Generic;
using System.Reflection;
using RiseAndSwine.Cameras;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Core
{
	public class WPFMonoBehaviour : MonoBehaviour
	{
		// The highest bit of a positive int.
		private const int HighestValueBit = 30;

		public AnimationPlayback CachedPlayback
		{
			get
			{
				if (cachedPlayback == null)
				{
					cachedPlayback = GetComponent<AnimationPlayback>();
				}
				return cachedPlayback;
			}
			set
			{
				cachedPlayback = value;
			}
		}

		public Collider CachedCollider
		{
			get
			{
				if (cachedCollider == null)
				{
					cachedCollider = GetComponent<Collider>();
				}
				return cachedCollider;
			}
			set
			{
				cachedCollider = value;
			}
		}

		public Renderer CachedRenderer
		{
			get
			{
				if (cachedRenderer == null)
				{
					cachedRenderer = GetComponent<MeshRenderer>();
				}
				return cachedRenderer;
			}
			set
			{
				cachedRenderer = value;
			}
		}

		public Rigidbody CachedRigidbody
		{
			get
			{
				if (cachedRigidbody == null)
				{
					cachedRigidbody = GetComponent<Rigidbody>();
				}
				return cachedRigidbody;
			}
			set
			{
				cachedRigidbody = value;
			}
		}

		public static int GetNumberOfHighestBit(int val)
		{
			for (int bitIndex = HighestValueBit; bitIndex >= 0; bitIndex--)
			{
				bool isBitSet = (val & 1 << bitIndex) != 0;
				if (isBitSet)
				{
					return bitIndex;
				}
			}
			return -1;
		}

		public T[] GetComponentsOnlyInChildren<T>() where T : Component
		{
			List<T> components = new List<T>();
			for (int childIndex = 0; childIndex < transform.childCount; childIndex++)
			{
				components.AddRange(transform.GetChild(childIndex).GetComponentsInChildren<T>());
			}
			return components.ToArray();
		}

		public List<T> GetActiveComponents<T>() where T : Component
		{
			List<T> activeComponents = new List<T>(GetComponentsInChildren<T>(true));
			int index = 0;
			while (index < activeComponents.Count)
			{
				T component = activeComponents[index];
				PropertyInfo enabledProperty = component.GetType().GetProperty("enabled");
				bool isEnabled = true;
				if (enabledProperty != null && enabledProperty.PropertyType == typeof(bool))
				{
					isEnabled = (bool)enabledProperty.GetValue(activeComponents[index], null);
				}
				if (!isEnabled || !activeComponents[index].gameObject.activeSelf)
				{
					// Removing shifts the next element into i, so the loop stays on i.
					activeComponents.RemoveAt(index);
					continue;
				}
				index++;
			}
			return activeComponents;
		}

		private AnimationPlayback cachedPlayback;

		private Collider cachedCollider;

		private Renderer cachedRenderer;

		private Rigidbody cachedRigidbody;
	}
}
