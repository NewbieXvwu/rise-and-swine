using UnityEngine;

namespace RiseAndSwine.Core
{
	public class Singleton<T> : MonoBehaviour where T : MonoBehaviour
	{
		// Without a domain reload the last Play session's instance would stay
		// here (destroyed, so == null, but still a different object).
		static Singleton()
		{
			StaticState.ResetOnPlay(() => Singleton<T>.instance = null);
		}

		public static T Instance
		{
			get
			{
				if (Singleton<T>.instance == null)
				{
					Singleton<T>.instance = FindAnyObjectByType<T>();
				}
				return Singleton<T>.instance;
			}
		}

		public static bool IsInstantiated()
		{
			return Singleton<T>.instance != null;
		}

		protected void SetAsPersistant()
		{
			Singleton<T>.instance = (this as T);
			DontDestroyOnLoad(this);
		}

		protected static T instance;
	}
}
