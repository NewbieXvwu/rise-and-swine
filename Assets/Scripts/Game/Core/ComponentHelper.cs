using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Finds a component type by its short class name, for data that names components as strings (level data). The first type with a name wins, in assembly order.</summary>
	public static class ComponentHelper
	{
		public static Type GetComponentTypeByName(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return null;
			}
			if (_knownComponents == null)
			{
				_knownComponents = new Dictionary<string, Type>();
				Type typeFromHandle = typeof(Component);
				foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
				{
					foreach (Type type in assembly.GetTypes())
					{
						if (typeFromHandle.IsAssignableFrom(type) && !_knownComponents.ContainsKey(type.Name))
						{
							_knownComponents.Add(type.Name, type);
						}
					}
				}
			}
			return (!_knownComponents.ContainsKey(name)) ? null : _knownComponents[name];
		}

		public static Component AddComponent(this GameObject go, string name)
		{
			if (go == null)
			{
				throw new ArgumentNullException("go");
			}
			Type componentTypeByName = GetComponentTypeByName(name);
			return (componentTypeByName == null) ? null : go.AddComponent(componentTypeByName);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			_knownComponents = null;
		}

		private static Dictionary<string, Type> _knownComponents;
	}
}
