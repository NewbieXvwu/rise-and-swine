using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>The base of the game's one-instance components. Instance finds the object in the scene on first use; it does not create one.</summary>
	public class Singleton<T> : MonoBehaviour where T : MonoBehaviour
	{
		// Without a domain reload the last Play session's instance would stay
		// here (destroyed, so == null, but still a different object).
		static Singleton()
		{
			StaticState.ResetOnPlay(() => instance = null);
		}

		public static T Instance
		{
			get
			{
				if (instance == null)
				{
					instance = FindAnyObjectByType<T>();
				}
				return instance;
			}
		}

		public static bool IsInstantiated()
		{
			return instance != null;
		}

		protected void SetAsPersistant()
		{
			instance = (this as T);
			DontDestroyOnLoad(this);
		}

		protected static T instance;
	}
}
